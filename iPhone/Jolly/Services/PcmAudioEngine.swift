import AVFoundation
import Foundation

/// Full-duplex PCM audio I/O tuned for both LAN and WAN/Cloudflare Tunnel:
/// - Mic capture uses native tap format (`format: nil`) + a rock-solid fractional-phase
///   resampler to 16 kHz mono Int16 PCM (60ms chunks) — works at any hardware rate
///   (48kHz / 44.1kHz / 32kHz / 24kHz / 16kHz), mono or stereo, Float32 or Int16.
/// - Speaker playback from 24 kHz mono Int16 PCM with odd-byte carry-over,
///   200ms jitter pre-buffer, 80ms coalesced playback chunks, and clean turn-end flush.
final class PcmAudioEngine {
    static let inputSampleRate: Double = 16000
    static let outputSampleRate: Double = 24000
    static let outputBytesPerSecond: Int = Int(outputSampleRate) * 2 // 48,000 B/s

    var onMicChunk: ((Data) -> Void)?
    var onMicLevel: ((Double) -> Void)?
    var onPlaybackIdle: (() -> Void)?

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

    // Mic capture & resampler state (protected by micLock)
    private let micLock = NSLock()
    private var pcmSendBuffer = Data()
    private let chunkTargetBytes = 1920 // 60ms @ 16kHz mono 16-bit PCM
    private var resamplePhase: Double = 0
    private var lastMonoSample: Float = 0
    private var lastLevelDispatch: CFTimeInterval = 0

    // Playback jitter buffer state (protected by bufferLock)
    private let bufferLock = NSLock()
    private var playbackPendingBytes = Data()
    private var scheduledBuffers = 0
    private var isPrebuffering = true
    private var playbackStreamEnded = false
    private var playbackGeneration: UInt64 = 0
    private var drainTimer: DispatchSourceTimer?

    private let prebufferBytes = 9600      // 200ms @ 24kHz mono Int16
    private let scheduleChunkBytes = 3840  // 80ms @ 24kHz mono Int16
    private let stallDrainDelay: TimeInterval = 0.26

    static func requestMicPermission() async -> Bool {
        await withCheckedContinuation { cont in
            AVAudioApplication.requestRecordPermission { granted in
                cont.resume(returning: granted)
            }
        }
    }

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
            mode: forStandby ? .measurement : .voiceChat,
            options: options
        )
        try session.setPreferredSampleRate(Self.inputSampleRate)
        try session.setPreferredIOBufferDuration(0.02)
        try session.setActive(true, options: [])
    }

    func startMicCapture() throws {
        guard !isRunningMic else { return }
        try configureAudioSession(forStandby: false)
        attachPlayerIfNeeded()

        let input = engine.inputNode
        let hwFormat = input.outputFormat(forBus: 0)
        guard hwFormat.sampleRate > 0, hwFormat.channelCount > 0 else {
            engine.reset()
            let retryFormat = input.outputFormat(forBus: 0)
            guard retryFormat.sampleRate > 0, retryFormat.channelCount > 0 else {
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
        micLock.unlock()

        input.removeTap(onBus: 0)
        // Passing `format: nil` binds directly to the node's live native format so route
        // changes (speaker / Bluetooth / HFP) never trigger a format-mismatch exception.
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

    func stopMicCapture() {
        engine.inputNode.removeTap(onBus: 0)
        isRunningMic = false
        micLock.lock()
        pcmSendBuffer.removeAll()
        resamplePhase = 0
        lastMonoSample = 0
        micLock.unlock()
        DispatchQueue.main.async { [weak self] in
            self?.onMicLevel?(0)
        }
    }

    func enqueuePcm24k(_ data: Data) {
        guard !data.isEmpty else { return }
        ensurePlaybackEngineRunning()

        var buffersToSchedule: [Data] = []
        var generation: UInt64 = 0
        bufferLock.lock()
        playbackStreamEnded = false
        playbackPendingBytes.append(data)
        buffersToSchedule = drainReadyChunksLocked(forceTail: false)
        generation = playbackGeneration
        let shouldArmStallTimer = isPrebuffering && playbackPendingBytes.count >= 2
        bufferLock.unlock()

        if !buffersToSchedule.isEmpty {
            cancelStallDrainTimer()
            for chunk in buffersToSchedule {
                schedulePcmChunk(chunk, generation: generation)
            }
        } else if shouldArmStallTimer {
            armStallDrainTimer()
        }
    }

    /// Signals that the server finished sending audio for this reply so any buffered tail
    /// shorter than the prebuffer/chunk threshold plays immediately instead of stalling.
    func markPlaybackStreamComplete() {
        cancelStallDrainTimer()
        var buffersToSchedule: [Data] = []
        var becameIdle = false
        var generation: UInt64 = 0

        bufferLock.lock()
        playbackStreamEnded = true
        buffersToSchedule = drainReadyChunksLocked(forceTail: true)
        generation = playbackGeneration
        if buffersToSchedule.isEmpty && scheduledBuffers == 0 && playbackPendingBytes.count < 2 {
            becameIdle = true
        }
        bufferLock.unlock()

        if !buffersToSchedule.isEmpty {
            ensurePlaybackEngineRunning()
            for chunk in buffersToSchedule {
                schedulePcmChunk(chunk, generation: generation)
            }
        } else if becameIdle {
            DispatchQueue.main.async { [weak self] in
                self?.onPlaybackIdle?()
            }
        }
    }

    func flushPlayback() {
        cancelStallDrainTimer()
        bufferLock.lock()
        playbackPendingBytes.removeAll(keepingCapacity: true)
        scheduledBuffers = 0
        isPrebuffering = true
        playbackStreamEnded = false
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
        stopMicCapture()
        flushPlayback()
        if engine.isRunning {
            engine.stop()
        }
        if isPlayerAttached {
            engine.detach(playerNode)
            isPlayerAttached = false
        }
        engine.reset()
    }

    // MARK: - Playback Jitter Buffer Helpers

    private func ensurePlaybackEngineRunning() {
        attachPlayerIfNeeded()
        if !engine.isRunning {
            do {
                try configureAudioSession(forStandby: false)
                engine.prepare()
                try engine.start()
            } catch {
                return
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

    private func schedulePcmChunk(_ data: Data, generation: UInt64) {
        let sampleCount = data.count / 2
        guard sampleCount > 0,
              let floatBuffer = AVAudioPCMBuffer(pcmFormat: outputFormat, frameCapacity: AVAudioFrameCount(sampleCount)),
              let channel = floatBuffer.floatChannelData?[0] else {
            return
        }
        floatBuffer.frameLength = AVAudioFrameCount(sampleCount)

        data.withUnsafeBytes { raw in
            for i in 0..<sampleCount {
                let offset = i * 2
                let lo = UInt16(raw[offset])
                let hi = UInt16(raw[offset + 1])
                let sample = Int16(bitPattern: lo | (hi << 8))
                channel[i] = Float(sample) / 32768.0
            }
        }

        bufferLock.lock()
        guard playbackGeneration == generation else {
            bufferLock.unlock()
            return
        }
        scheduledBuffers += 1
        bufferLock.unlock()

        playerNode.scheduleBuffer(floatBuffer, completionCallbackType: .dataPlayedBack) { [weak self] _ in
            guard let self else { return }
            var becameIdle = false
            var followUpChunks: [Data] = []
            var armStall = false

            self.bufferLock.lock()
            guard self.playbackGeneration == generation else {
                self.bufferLock.unlock()
                return
            }
            self.scheduledBuffers = max(0, self.scheduledBuffers - 1)

            if self.scheduledBuffers == 0 {
                if self.playbackStreamEnded {
                    followUpChunks = self.drainReadyChunksLocked(forceTail: true)
                    if followUpChunks.isEmpty && self.playbackPendingBytes.count < 2 {
                        self.isPrebuffering = true
                        becameIdle = true
                    }
                } else if self.playbackPendingBytes.count >= self.prebufferBytes {
                    followUpChunks = self.drainReadyChunksLocked(forceTail: false)
                } else {
                    self.isPrebuffering = true
                    armStall = self.playbackPendingBytes.count >= 2
                }
            }
            self.bufferLock.unlock()

            if !followUpChunks.isEmpty {
                for chunk in followUpChunks {
                    self.schedulePcmChunk(chunk, generation: generation)
                }
            } else if armStall {
                self.armStallDrainTimer()
            } else if becameIdle {
                DispatchQueue.main.async {
                    self.onPlaybackIdle?()
                }
            }
        }
    }

    private func armStallDrainTimer() {
        cancelStallDrainTimer()
        let timer = DispatchSource.makeTimerSource(queue: DispatchQueue.global(qos: .userInteractive))
        timer.schedule(deadline: .now() + stallDrainDelay)
        timer.setEventHandler { [weak self] in
            guard let self else { return }
            self.cancelStallDrainTimer()
            var chunks: [Data] = []
            var generation: UInt64 = 0
            self.bufferLock.lock()
            if self.isPrebuffering && self.playbackPendingBytes.count >= 2 {
                self.isPrebuffering = false
                chunks = self.drainReadyChunksLocked(forceTail: true)
                generation = self.playbackGeneration
            }
            self.bufferLock.unlock()
            for chunk in chunks {
                self.schedulePcmChunk(chunk, generation: generation)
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

    private func attachPlayerIfNeeded() {
        guard !isPlayerAttached else { return }
        engine.attach(playerNode)
        engine.connect(playerNode, to: engine.mainMixerNode, format: outputFormat)
        isPlayerAttached = true
    }

    // MARK: - Mic Capture & Direct Resampling (Any Format -> 16 kHz Mono Int16 PCM)

    private func handleInputBuffer(_ buffer: AVAudioPCMBuffer) {
        let frameLen = Int(buffer.frameLength)
        let inRate = buffer.format.sampleRate
        let channels = max(1, Int(buffer.format.channelCount))
        guard frameLen > 0, inRate > 0 else { return }

        // Extract mono Float32 samples regardless of whether hardware delivers Float32 or Int16.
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

        // Throttle UI mic level updates to ~30 Hz.
        let now = CACurrentMediaTime()
        if now - lastLevelDispatch >= 0.032 {
            lastLevelDispatch = now
            let rms = sqrt(sumSq / Double(frameLen))
            let level = min(1.0, max(0.0, rms * 4.5))
            DispatchQueue.main.async { [weak self] in
                self?.onMicLevel?(level)
            }
        }

        // Resample to 16 kHz mono Int16 LE with continuous phase across callbacks.
        let step = inRate / Self.inputSampleRate
        var pcmBytes = Data()
        var chunksToSend: [Data] = []

        micLock.lock()
        var phase = resamplePhase
        let prev = lastMonoSample

        if step <= 1.001 && step >= 0.999 {
            pcmBytes.reserveCapacity(frameLen * 2)
            for s in mono {
                appendInt16LE(s, to: &pcmBytes)
            }
            phase = 0
        } else {
            let estimated = Int(Double(frameLen) / step) + 4
            pcmBytes.reserveCapacity(estimated * 2)
            while phase < Double(frameLen) {
                let idx = Int(phase)
                let frac = Float(phase - Double(idx))
                let s0 = idx == 0 ? prev : mono[idx - 1]
                let s1 = mono[min(idx, frameLen - 1)]
                let sample = s0 + (s1 - s0) * frac
                appendInt16LE(sample, to: &pcmBytes)
                phase += step
            }
            phase -= Double(frameLen)
            if phase < 0 { phase = 0 }
        }

        lastMonoSample = mono[frameLen - 1]
        resamplePhase = phase
        pcmSendBuffer.append(pcmBytes)

        while pcmSendBuffer.count >= chunkTargetBytes {
            chunksToSend.append(Data(pcmSendBuffer.prefix(chunkTargetBytes)))
            pcmSendBuffer.removeFirst(chunkTargetBytes)
        }
        micLock.unlock()

        for chunk in chunksToSend {
            onMicChunk?(chunk)
        }
    }

    private func appendInt16LE(_ sample: Float, to data: inout Data) {
        let clamped = max(-1.0, min(1.0, sample))
        let scaled = Int16(clamped * 32767.0)
        let bits = UInt16(bitPattern: scaled)
        data.append(UInt8(bits & 0xFF))
        data.append(UInt8((bits >> 8) & 0xFF))
    }
}
