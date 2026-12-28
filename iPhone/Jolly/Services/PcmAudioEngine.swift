import AVFoundation
import Foundation

/// Full-duplex-capable PCM audio engine tuned for iPhone speakers, Bluetooth, and WAN/Cloudflare:
/// - Keeps hardware at native 48 kHz (exact 3:1 downsample to 16 kHz mic, crisp 24 kHz TTS playback)
///   with `.default` mode and `.defaultToSpeaker` so audio is loud, full-range, and free of
///   telephony earpiece muffling.
/// - All `AVAudioEngine` / `AVAudioPlayerNode` mutations are serialized on `audioQueue` to avoid
///   cross-thread races and crashes during route changes or turn transitions.
/// - Built-in adaptive client-side Voice Activity Detection (VAD) automatically detects when the
///   user starts and finishes speaking so there is no manual "Talk -> Done" workflow.
/// - Jitter-buffered 24 kHz mono Int16 playback with odd-byte carry-over, click-free micro-fades,
///   stall recovery, and race-free end-of-turn idle notifications.
final class PcmAudioEngine {
    static let inputSampleRate: Double = 16000
    static let outputSampleRate: Double = 24000
    static let outputBytesPerSecond: Int = Int(outputSampleRate) * 2 // 48,000 B/s

    var onMicChunk: ((Data) -> Void)?
    var onMicLevel: ((Double) -> Void)?
    var onSpeechStarted: (() -> Void)?
    var onSpeechSilenceProgress: ((Double) -> Void)?
    var onSpeechEnded: (() -> Void)?
    var onSpeechTimeout: (() -> Void)?
    var onPlaybackIdle: (() -> Void)?

    private let audioQueue = DispatchQueue(label: "com.jolly.audio.engine", qos: .userInteractive)
    private let engine = AVAudioEngine()
    private let playerNode = AVAudioPlayerNode()
    private let outputFormat = AVAudioFormat(
        commonFormat: .pcmFormatFloat32,
        sampleRate: PcmAudioEngine.outputSampleRate,
        channels: 1,
        interleaved: false
    )!

    private var isPlayerAttached = false
    private var isRunningMic = false
    private var isInterrupted = false

    // Mic capture, resampler & adaptive VAD state (protected by micLock)
    private let micLock = NSLock()
    private var pcmSendBuffer = Data()
    private let chunkTargetBytes = 1920 // 60ms @ 16kHz mono 16-bit PCM
    private var resamplePhase: Double = 0
    private var lastMonoSample: Float = 0
    private var prevMonoSample: Float = 0
    private var lastLevelDispatch: CFTimeInterval = 0
    private var smoothedLevel: Double = 0

    // Adaptive VAD state (protected by micLock)
    private var vadEnabled = false
    private var silenceTimeoutSeconds: TimeInterval = 1.25
    private var idleTimeoutSeconds: TimeInterval = 10.0
    private var listeningStartTime: CFTimeInterval = 0
    private var speechStartTime: CFTimeInterval = 0
    private var lastVoicedTime: CFTimeInterval = 0
    private var lastSilenceProgressDispatch: CFTimeInterval = 0
    private var consecutiveVoicedChunks = 0
    private var noiseFloorRms: Double = 0.008
    private var userHasSpoken = false
    private var serverSawSpeech = false
    private var speechEndFired = false

    // Playback jitter buffer state (protected by bufferLock)
    private let bufferLock = NSLock()
    private var playbackPendingBytes = Data()
    private var scheduledBuffers = 0
    private var isPrebuffering = true
    private var playbackStreamEnded = false
    private var hasAppliedFadeIn = false
    private var playbackGeneration: UInt64 = 0
    private var drainTimer: DispatchSourceTimer?

    private let prebufferBytes = 7200      // 150ms @ 24kHz mono Int16
    private let scheduleChunkBytes = 4800  // 100ms @ 24kHz mono Int16
    private let quickResumeBytes = 1920    // 40ms aligned minimum to avoid mid-sentence gaps
    private let stallDrainDelay: TimeInterval = 0.14
    private let fadeSamples = 64           // ~2.6ms anti-pop fade

    init() {
        let nc = NotificationCenter.default
        nc.addObserver(
            self,
            selector: #selector(handleInterruption(_:)),
            name: AVAudioSession.interruptionNotification,
            object: nil
        )
        nc.addObserver(
            self,
            selector: #selector(handleRouteChange(_:)),
            name: AVAudioSession.routeChangeNotification,
            object: nil
        )
        nc.addObserver(
            self,
            selector: #selector(handleEngineConfigChange(_:)),
            name: .AVAudioEngineConfigurationChange,
            object: nil
        )
    }

    deinit {
        NotificationCenter.default.removeObserver(self)
        cancelStallDrainTimer()
    }

    static func requestMicPermission() async -> Bool {
        await withCheckedContinuation { cont in
            AVAudioApplication.requestRecordPermission { granted in
                cont.resume(returning: granted)
            }
        }
    }

    /// Configure the audio session for wideband speaker-friendly voice I/O.
    /// Uses native 48 kHz so TTS stays crisp and mic downsamples cleanly 3:1.
    func configureAudioSession(forStandby: Bool = false) throws {
        let session = AVAudioSession.sharedInstance()
        var options: AVAudioSession.CategoryOptions = [
            .defaultToSpeaker,
            .allowBluetoothHFP,
            .allowBluetoothA2DP
        ]
        if forStandby {
            options.insert(.mixWithOthers)
        }
        try session.setCategory(
            .playAndRecord,
            mode: forStandby ? .measurement : .default,
            options: options
        )
        try session.setPreferredSampleRate(48000)
        try session.setPreferredIOBufferDuration(0.02)
        try session.setActive(true, options: [])
    }

    /// Ensures TTS speech via `AVSpeechSynthesizer` plays loudly over the main speaker / headphones.
    static func activateForSpeechPlayback() {
        let session = AVAudioSession.sharedInstance()
        do {
            try session.setCategory(
                .playAndRecord,
                mode: .spokenAudio,
                options: [.defaultToSpeaker, .allowBluetoothHFP, .allowBluetoothA2DP, .duckOthers]
            )
            try session.setActive(true, options: [])
        } catch {
            // Fallback to pure playback category if playAndRecord is unavailable.
            try? session.setCategory(.playback, mode: .spokenAudio, options: [.duckOthers])
            try? session.setActive(true, options: [])
        }
    }

    func startMicCapture(silenceTimeout: Double = 1.25, enableAutoEndpointing: Bool = true) throws {
        var capturedError: Error?
        audioQueue.sync {
            do {
                try self.startMicCaptureLocked(
                    silenceTimeout: silenceTimeout,
                    enableAutoEndpointing: enableAutoEndpointing
                )
            } catch {
                capturedError = error
            }
        }
        if let capturedError {
            throw capturedError
        }
    }

    private func startMicCaptureLocked(silenceTimeout: Double, enableAutoEndpointing: Bool) throws {
        if isRunningMic {
            resetVadLocked(silenceTimeout: silenceTimeout, enabled: enableAutoEndpointing)
            return
        }

        isInterrupted = false
        try configureAudioSession(forStandby: false)
        attachPlayerIfNeededLocked()

        let input = engine.inputNode
        var hwFormat = input.outputFormat(forBus: 0)
        if hwFormat.sampleRate <= 0 || hwFormat.channelCount == 0 {
            engine.reset()
            hwFormat = input.outputFormat(forBus: 0)
            guard hwFormat.sampleRate > 0, hwFormat.channelCount > 0 else {
                throw NSError(
                    domain: "JollyAudio",
                    code: 1,
                    userInfo: [NSLocalizedDescriptionKey: "Microphone input unavailable. Check iOS Settings > Jolly > Microphone."]
                )
            }
        }

        micLock.lock()
        pcmSendBuffer.removeAll(keepingCapacity: true)
        resamplePhase = 0
        lastMonoSample = 0
        prevMonoSample = 0
        smoothedLevel = 0
        micLock.unlock()

        resetVadLocked(silenceTimeout: silenceTimeout, enabled: enableAutoEndpointing)

        input.removeTap(onBus: 0)
        // `format: nil` binds directly to the live hardware format so route switches never throw.
        input.installTap(onBus: 0, bufferSize: 1024, format: nil) { [weak self] buffer, _ in
            self?.handleInputBuffer(buffer)
        }

        if !engine.isRunning {
            engine.prepare()
            try engine.start()
        }
        if !playerNode.isPlaying {
            playerNode.play()
        }
        isRunningMic = true
    }

    /// Tells the client-side VAD that the server recognized partial speech text.
    func notifyServerSpeechActivity() {
        let now = CACurrentMediaTime()
        var fireStarted = false
        micLock.lock()
        if vadEnabled && !speechEndFired {
            serverSawSpeech = true
            lastVoicedTime = now
            if !userHasSpoken {
                userHasSpoken = true
                speechStartTime = now
                fireStarted = true
            }
        }
        micLock.unlock()

        if fireStarted {
            DispatchQueue.main.async { [weak self] in
                self?.onSpeechStarted?()
            }
        }
        DispatchQueue.main.async { [weak self] in
            self?.onSpeechSilenceProgress?(0)
        }
    }

    func updateSilenceTimeout(_ seconds: Double) {
        micLock.lock()
        silenceTimeoutSeconds = max(0.7, min(3.5, seconds))
        micLock.unlock()
    }

    func stopMicCapture() {
        audioQueue.async { [weak self] in
            self?.stopMicCaptureLocked()
        }
    }

    private func stopMicCaptureLocked() {
        if isRunningMic {
            engine.inputNode.removeTap(onBus: 0)
        }
        isRunningMic = false

        micLock.lock()
        pcmSendBuffer.removeAll(keepingCapacity: false)
        resamplePhase = 0
        lastMonoSample = 0
        prevMonoSample = 0
        smoothedLevel = 0
        vadEnabled = false
        speechEndFired = true
        micLock.unlock()

        DispatchQueue.main.async { [weak self] in
            self?.onMicLevel?(0)
            self?.onSpeechSilenceProgress?(0)
        }
    }

    func enqueuePcm24k(_ data: Data) {
        guard !data.isEmpty else { return }
        audioQueue.async { [weak self] in
            guard let self else { return }
            self.ensurePlaybackEngineRunningLocked()

            var buffersToSchedule: [Data] = []
            var generation: UInt64 = 0
            var shouldArmStallTimer = false

            self.bufferLock.lock()
            self.playbackStreamEnded = false
            self.playbackPendingBytes.append(data)
            buffersToSchedule = self.drainReadyChunksLocked(forceTail: false)
            generation = self.playbackGeneration
            shouldArmStallTimer = self.isPrebuffering && self.playbackPendingBytes.count >= 2
            self.bufferLock.unlock()

            if !buffersToSchedule.isEmpty {
                self.cancelStallDrainTimer()
                for chunk in buffersToSchedule {
                    self.schedulePcmChunkLocked(chunk, generation: generation, applyFadeOut: false)
                }
            } else if shouldArmStallTimer {
                self.armStallDrainTimer()
            }
        }
    }

    /// Signals that the server finished sending audio for this reply.
    /// Any remaining aligned tail is flushed immediately, and `onAlreadyIdle` runs on the main
    /// queue if no audio is queued or playing — eliminating the finish-turn race condition.
    func markPlaybackStreamComplete(onAlreadyIdle: @escaping () -> Void) {
        audioQueue.async { [weak self] in
            guard let self else {
                DispatchQueue.main.async { onAlreadyIdle() }
                return
            }
            self.cancelStallDrainTimer()

            var buffersToSchedule: [Data] = []
            var becameIdle = false
            var generation: UInt64 = 0

            self.bufferLock.lock()
            self.playbackStreamEnded = true
            buffersToSchedule = self.drainReadyChunksLocked(forceTail: true)
            generation = self.playbackGeneration
            if buffersToSchedule.isEmpty && self.scheduledBuffers == 0 {
                self.isPrebuffering = true
                self.hasAppliedFadeIn = false
                becameIdle = true
            }
            self.bufferLock.unlock()

            if !buffersToSchedule.isEmpty {
                self.ensurePlaybackEngineRunningLocked()
                for (index, chunk) in buffersToSchedule.enumerated() {
                    let isLast = (index == buffersToSchedule.count - 1)
                    self.schedulePcmChunkLocked(chunk, generation: generation, applyFadeOut: isLast)
                }
            } else if becameIdle {
                DispatchQueue.main.async {
                    onAlreadyIdle()
                }
            }
        }
    }

    func flushPlayback() {
        cancelStallDrainTimer()
        audioQueue.async { [weak self] in
            self?.flushPlaybackLocked()
        }
    }

    private func flushPlaybackLocked() {
        bufferLock.lock()
        playbackPendingBytes.removeAll(keepingCapacity: true)
        scheduledBuffers = 0
        isPrebuffering = true
        playbackStreamEnded = false
        hasAppliedFadeIn = false
        playbackGeneration &+= 1
        bufferLock.unlock()

        if isPlayerAttached {
            playerNode.stop()
            playerNode.reset()
        }
    }

    var isPlaying: Bool {
        bufferLock.lock()
        defer { bufferLock.unlock() }
        return scheduledBuffers > 0 || playbackPendingBytes.count >= 2
    }

    func stopAll() {
        cancelStallDrainTimer()
        audioQueue.async { [weak self] in
            guard let self else { return }
            self.stopMicCaptureLocked()
            self.flushPlaybackLocked()
            if self.engine.isRunning {
                self.engine.stop()
            }
            if self.isPlayerAttached {
                self.engine.detach(self.playerNode)
                self.isPlayerAttached = false
            }
            self.engine.reset()
        }
    }

    // MARK: - VAD Helper

    private func resetVadLocked(silenceTimeout: Double, enabled: Bool) {
        micLock.lock()
        vadEnabled = enabled
        silenceTimeoutSeconds = max(0.7, min(3.5, silenceTimeout))
        listeningStartTime = CACurrentMediaTime()
        speechStartTime = 0
        lastVoicedTime = 0
        lastSilenceProgressDispatch = 0
        consecutiveVoicedChunks = 0
        noiseFloorRms = 0.008
        userHasSpoken = false
        serverSawSpeech = false
        speechEndFired = false
        micLock.unlock()
    }

    // MARK: - Playback Jitter Buffer Helpers

    private func ensurePlaybackEngineRunningLocked() {
        attachPlayerIfNeededLocked()
        if !engine.isRunning {
            do {
                try configureAudioSession(forStandby: false)
                engine.prepare()
                try engine.start()
            } catch {
                // Retry once after engine reset if a route switch left the graph stale.
                engine.reset()
                isPlayerAttached = false
                attachPlayerIfNeededLocked()
                try? configureAudioSession(forStandby: false)
                engine.prepare()
                try? engine.start()
            }
        }
        if !playerNode.isPlaying {
            playerNode.play()
        }
    }

    private func drainReadyChunksLocked(forceTail: Bool) -> [Data] {
        var chunks: [Data] = []

        if isPrebuffering {
            if !forceTail && playbackPendingBytes.count < prebufferBytes {
                return chunks
            }
            if playbackPendingBytes.count >= 2 {
                isPrebuffering = false
            }
        }

        while playbackPendingBytes.count >= scheduleChunkBytes {
            let chunk = Data(playbackPendingBytes.prefix(scheduleChunkBytes))
            playbackPendingBytes.removeFirst(scheduleChunkBytes)
            chunks.append(chunk)
        }

        if forceTail {
            // Preserve any odd trailing byte when the stream is still open; discard only on end-of-stream.
            let alignedCount = (playbackPendingBytes.count / 2) * 2
            if alignedCount >= 2 {
                let tail = Data(playbackPendingBytes.prefix(alignedCount))
                playbackPendingBytes.removeFirst(alignedCount)
                chunks.append(tail)
            }
            if playbackStreamEnded {
                playbackPendingBytes.removeAll(keepingCapacity: true)
            }
        }

        return chunks
    }

    private func schedulePcmChunkLocked(_ data: Data, generation: UInt64, applyFadeOut: Bool) {
        let sampleCount = data.count / 2
        guard sampleCount > 0,
              let floatBuffer = AVAudioPCMBuffer(pcmFormat: outputFormat, frameCapacity: AVAudioFrameCount(sampleCount)),
              let channel = floatBuffer.floatChannelData?[0] else {
            return
        }
        floatBuffer.frameLength = AVAudioFrameCount(sampleCount)

        var shouldFadeIn = false
        bufferLock.lock()
        guard playbackGeneration == generation else {
            bufferLock.unlock()
            return
        }
        if !hasAppliedFadeIn {
            hasAppliedFadeIn = true
            shouldFadeIn = true
        }
        scheduledBuffers += 1
        bufferLock.unlock()

        data.withUnsafeBytes { raw in
            guard let base = raw.baseAddress?.assumingMemoryBound(to: UInt8.self) else { return }
            for i in 0..<sampleCount {
                let offset = i * 2
                let lo = UInt16(base[offset])
                let hi = UInt16(base[offset + 1])
                let sample = Int16(bitPattern: lo | (hi << 8))
                channel[i] = Float(sample) / 32768.0
            }
        }

        let nFade = min(fadeSamples, sampleCount / 2)
        if shouldFadeIn && nFade > 0 {
            for i in 0..<nFade {
                channel[i] *= Float(i) / Float(nFade)
            }
        }
        if applyFadeOut && nFade > 0 {
            let start = sampleCount - nFade
            for i in 0..<nFade {
                channel[start + i] *= Float(nFade - i) / Float(nFade)
            }
        }

        playerNode.scheduleBuffer(floatBuffer, completionCallbackType: .dataPlayedBack) { [weak self] _ in
            guard let self else { return }
            self.audioQueue.async {
                self.handleBufferCompletedLocked(generation: generation)
            }
        }
    }

    private func handleBufferCompletedLocked(generation: UInt64) {
        var becameIdle = false
        var followUpChunks: [Data] = []
        var isFinalBatch = false
        var armStall = false

        bufferLock.lock()
        guard playbackGeneration == generation else {
            bufferLock.unlock()
            return
        }
        scheduledBuffers = max(0, scheduledBuffers - 1)

        if scheduledBuffers == 0 {
            if playbackStreamEnded {
                followUpChunks = drainReadyChunksLocked(forceTail: true)
                isFinalBatch = true
                if followUpChunks.isEmpty {
                    isPrebuffering = true
                    hasAppliedFadeIn = false
                    becameIdle = true
                }
            } else if playbackPendingBytes.count >= quickResumeBytes {
                // Keep playback flowing smoothly during slight WAN jitter instead of stalling!
                isPrebuffering = false
                followUpChunks = drainReadyChunksLocked(forceTail: true)
            } else {
                isPrebuffering = true
                armStall = playbackPendingBytes.count >= 2
            }
        }
        bufferLock.unlock()

        if !followUpChunks.isEmpty {
            ensurePlaybackEngineRunningLocked()
            for (idx, chunk) in followUpChunks.enumerated() {
                let fadeOut = isFinalBatch && (idx == followUpChunks.count - 1)
                schedulePcmChunkLocked(chunk, generation: generation, applyFadeOut: fadeOut)
            }
        } else if armStall {
            armStallDrainTimer()
        } else if becameIdle {
            DispatchQueue.main.async { [weak self] in
                self?.onPlaybackIdle?()
            }
        }
    }

    private func armStallDrainTimer() {
        cancelStallDrainTimer()
        let timer = DispatchSource.makeTimerSource(queue: audioQueue)
        timer.schedule(deadline: .now() + stallDrainDelay)
        timer.setEventHandler { [weak self] in
            guard let self else { return }
            self.cancelStallDrainTimer()

            var chunks: [Data] = []
            var generation: UInt64 = 0
            var ended = false

            self.bufferLock.lock()
            if self.isPrebuffering && self.playbackPendingBytes.count >= 2 {
                self.isPrebuffering = false
                chunks = self.drainReadyChunksLocked(forceTail: true)
                generation = self.playbackGeneration
                ended = self.playbackStreamEnded
            }
            self.bufferLock.unlock()

            if !chunks.isEmpty {
                self.ensurePlaybackEngineRunningLocked()
                for (idx, chunk) in chunks.enumerated() {
                    self.schedulePcmChunkLocked(
                        chunk,
                        generation: generation,
                        applyFadeOut: ended && idx == chunks.count - 1
                    )
                }
            }
        }
        bufferLock.lock()
        drainTimer = timer
        bufferLock.unlock()
        timer.resume()
    }

    private func cancelStallDrainTimer() {
        bufferLock.lock()
        let timer = drainTimer
        drainTimer = nil
        bufferLock.unlock()
        timer?.cancel()
    }

    private func attachPlayerIfNeededLocked() {
        guard !isPlayerAttached else { return }
        engine.attach(playerNode)
        engine.connect(playerNode, to: engine.mainMixerNode, format: outputFormat)
        isPlayerAttached = true
    }

    // MARK: - Mic Capture, Resampling & Adaptive VAD

    private func handleInputBuffer(_ buffer: AVAudioPCMBuffer) {
        let frameLen = Int(buffer.frameLength)
        let inRate = buffer.format.sampleRate
        let channels = max(1, Int(buffer.format.channelCount))
        guard frameLen > 0, inRate > 0 else { return }

        var mono = [Float](repeating: 0, count: frameLen)
        var sumSq: Double = 0

        if let floatChannels = buffer.floatChannelData {
            let stride = buffer.format.isInterleaved ? channels : 1
            for i in 0..<frameLen {
                var acc: Float = 0
                if buffer.format.isInterleaved {
                    let base = i * stride
                    for c in 0..<channels {
                        acc += floatChannels[0][base + c]
                    }
                } else {
                    for c in 0..<channels {
                        acc += floatChannels[c][i]
                    }
                }
                let s = acc / Float(channels)
                mono[i] = s
                sumSq += Double(s) * Double(s)
            }
        } else if let int16Channels = buffer.int16ChannelData {
            let stride = buffer.format.isInterleaved ? channels : 1
            for i in 0..<frameLen {
                var acc: Float = 0
                if buffer.format.isInterleaved {
                    let base = i * stride
                    for c in 0..<channels {
                        acc += Float(int16Channels[0][base + c]) / 32768.0
                    }
                } else {
                    for c in 0..<channels {
                        acc += Float(int16Channels[c][i]) / 32768.0
                    }
                }
                let s = acc / Float(channels)
                mono[i] = s
                sumSq += Double(s) * Double(s)
            }
        } else {
            return
        }

        let rms = sqrt(sumSq / Double(frameLen))
        let now = CACurrentMediaTime()

        // Resample to 16 kHz mono Int16 LE with gentle 3-tap smoothing when downsampling.
        let step = inRate / Self.inputSampleRate
        var pcmBytes = Data()
        var chunksToSend: [Data] = []
        var vadEvent: VadEvent = .none
        var levelToSend: Double?
        var progressToSend: Double?

        micLock.lock()
        var phase = resamplePhase
        let prev1 = lastMonoSample
        let prev2 = prevMonoSample

        if step <= 1.001 && step >= 0.999 {
            pcmBytes.reserveCapacity(frameLen * 2)
            for s in mono {
                appendInt16LE(s, to: &pcmBytes)
            }
            phase = 0
        } else {
            let applySmoothing = step > 1.35
            let estimated = Int(Double(frameLen) / step) + 4
            pcmBytes.reserveCapacity(estimated * 2)
            while phase < Double(frameLen) {
                let idx = Int(phase)
                let frac = Float(phase - Double(idx))
                let s0 = idx == 0 ? prev1 : mono[idx - 1]
                let s1 = mono[min(idx, frameLen - 1)]
                let interpolated = s0 + (s1 - s0) * frac

                let finalSample: Float
                if applySmoothing {
                    let sm1 = idx == 0 ? prev2 : (idx == 1 ? prev1 : mono[idx - 2])
                    let sp1 = mono[min(idx + 1, frameLen - 1)]
                    finalSample = sm1 * 0.25 + interpolated * 0.5 + sp1 * 0.25
                } else {
                    finalSample = interpolated
                }
                appendInt16LE(finalSample, to: &pcmBytes)
                phase += step
            }
            phase -= Double(frameLen)
            if phase < 0 { phase = 0 }
        }

        prevMonoSample = frameLen >= 2 ? mono[frameLen - 2] : mono[frameLen - 1]
        lastMonoSample = mono[frameLen - 1]
        resamplePhase = phase
        pcmSendBuffer.append(pcmBytes)

        while pcmSendBuffer.count >= chunkTargetBytes {
            chunksToSend.append(Data(pcmSendBuffer.prefix(chunkTargetBytes)))
            pcmSendBuffer.removeFirst(chunkTargetBytes)
        }

        // Smooth UI meter (~30 Hz)
        if now - lastLevelDispatch >= 0.032 {
            lastLevelDispatch = now
            let rawLevel = min(1.0, max(0.0, rms * 5.2))
            smoothedLevel = smoothedLevel * 0.45 + rawLevel * 0.55
            levelToSend = smoothedLevel
        }

        // Adaptive client-side VAD evaluation
        if vadEnabled && !speechEndFired {
            let startThreshold = max(0.017, noiseFloorRms * 2.8)
            let holdThreshold = max(0.012, noiseFloorRms * 2.0)

            if !userHasSpoken {
                if rms >= startThreshold {
                    consecutiveVoicedChunks += 1
                    // ~120ms of sustained speech prevents coughs/taps from firing false turns.
                    if consecutiveVoicedChunks >= 2 {
                        userHasSpoken = true
                        speechStartTime = now
                        lastVoicedTime = now
                        vadEvent = .started
                    }
                } else {
                    consecutiveVoicedChunks = 0
                    // Adapt noise floor smoothly while user isn't speaking.
                    noiseFloorRms = min(0.035, max(0.004, noiseFloorRms * 0.94 + rms * 0.06))
                    if now - listeningStartTime >= idleTimeoutSeconds {
                        speechEndFired = true
                        vadEnabled = false
                        vadEvent = .timeout
                    }
                }
            } else {
                if rms >= holdThreshold {
                    lastVoicedTime = now
                    if now - lastSilenceProgressDispatch >= 0.08 {
                        lastSilenceProgressDispatch = now
                        progressToSend = 0.0
                    }
                } else {
                    let silentFor = now - lastVoicedTime
                    let spokeFor = lastVoicedTime - speechStartTime
                    let progress = min(1.0, max(0.0, silentFor / silenceTimeoutSeconds))

                    if now - lastSilenceProgressDispatch >= 0.06 {
                        lastSilenceProgressDispatch = now
                        progressToSend = progress
                    }

                    // Auto-commit when silent long enough AND either speech was real (>= 0.25s)
                    // or server already transcribed partial words.
                    if silentFor >= silenceTimeoutSeconds && (spokeFor >= 0.22 || serverSawSpeech) {
                        speechEndFired = true
                        vadEnabled = false
                        progressToSend = 1.0
                        vadEvent = .ended
                    } else if silentFor >= silenceTimeoutSeconds && !serverSawSpeech && spokeFor < 0.22 {
                        // Brief transient noise burst — return to waiting cleanly.
                        userHasSpoken = false
                        consecutiveVoicedChunks = 0
                        progressToSend = 0.0
                    }
                }
            }
        }
        micLock.unlock()

        for chunk in chunksToSend {
            onMicChunk?(chunk)
        }

        if levelToSend != nil || progressToSend != nil || vadEvent != .none {
            DispatchQueue.main.async { [weak self] in
                guard let self else { return }
                if let levelToSend {
                    self.onMicLevel?(levelToSend)
                }
                if let progressToSend {
                    self.onSpeechSilenceProgress?(progressToSend)
                }
                switch vadEvent {
                case .started:
                    self.onSpeechStarted?()
                case .ended:
                    self.onSpeechEnded?()
                case .timeout:
                    self.onSpeechTimeout?()
                case .none:
                    break
                }
            }
        }
    }

    private enum VadEvent {
        case none
        case started
        case ended
        case timeout
    }

    private func appendInt16LE(_ sample: Float, to data: inout Data) {
        let safe = sample.isFinite ? sample : 0
        let clamped = max(-1.0, min(1.0, safe))
        let scaled = Int16(clamped * 32767.0)
        let bits = UInt16(bitPattern: scaled)
        data.append(UInt8(bits & 0xFF))
        data.append(UInt8((bits >> 8) & 0xFF))
    }

    // MARK: - System Audio Resilience

    @objc private func handleInterruption(_ notification: Notification) {
        guard let info = notification.userInfo,
              let typeRaw = info[AVAudioSessionInterruptionTypeKey] as? UInt,
              let type = AVAudioSession.InterruptionType(rawValue: typeRaw) else {
            return
        }
        audioQueue.async { [weak self] in
            guard let self else { return }
            switch type {
            case .began:
                self.isInterrupted = true
            case .ended:
                self.isInterrupted = false
                let optsRaw = info[AVAudioSessionInterruptionOptionKey] as? UInt ?? 0
                let opts = AVAudioSession.InterruptionOptions(rawValue: optsRaw)
                if opts.contains(.shouldResume) && (self.isRunningMic || self.isPlaying) {
                    try? self.configureAudioSession(forStandby: false)
                    if !self.engine.isRunning {
                        self.engine.prepare()
                        try? self.engine.start()
                    }
                    if self.isPlayerAttached && !self.playerNode.isPlaying {
                        self.playerNode.play()
                    }
                }
            @unknown default:
                break
            }
        }
    }

    @objc private func handleRouteChange(_ notification: Notification) {
        guard let info = notification.userInfo,
              let reasonRaw = info[AVAudioSessionRouteChangeReasonKey] as? UInt,
              let reason = AVAudioSession.RouteChangeReason(rawValue: reasonRaw) else {
            return
        }
        guard reason == .newDeviceAvailable || reason == .oldDeviceUnavailable || reason == .categoryChange else {
            return
        }
        audioQueue.async { [weak self] in
            guard let self, !self.isInterrupted else { return }
            guard self.isRunningMic || self.isPlaying else { return }
            if !self.engine.isRunning {
                self.engine.prepare()
                try? self.engine.start()
            }
            if self.isPlayerAttached && !self.playerNode.isPlaying {
                self.playerNode.play()
            }
        }
    }

    @objc private func handleEngineConfigChange(_ notification: Notification) {
        audioQueue.async { [weak self] in
            guard let self, !self.isInterrupted else { return }
            let wasMicRunning = self.isRunningMic
            let wasPlaying = self.isPlaying
            guard wasMicRunning || wasPlaying else { return }

            if wasMicRunning {
                self.micLock.lock()
                let timeout = self.silenceTimeoutSeconds
                let vadOn = self.vadEnabled
                self.micLock.unlock()
                self.engine.inputNode.removeTap(onBus: 0)
                self.isRunningMic = false
                try? self.startMicCaptureLocked(silenceTimeout: timeout, enableAutoEndpointing: vadOn)
            } else {
                self.ensurePlaybackEngineRunningLocked()
            }
        }
    }
}
