import AVFoundation
import Foundation

/// Full-duplex PCM audio I/O tuned for both LAN and WAN/Cloudflare Tunnel jitter:
/// - Mic capture resampled to 16 kHz mono Int16 PCM (60ms chunks, thread-safe buffer)
/// - Speaker playback from 24 kHz mono Int16 PCM with:
///   - Odd-byte remainder carry-over (prevents static/byte-swap corruption across split WS frames)
///   - Adaptive jitter buffer (200ms pre-buffer, 80ms coalesced playback buffers)
///   - Clean end-of-turn tail flush and barge-in/interrupt reset
final class PcmAudioEngine {
    static let inputSampleRate: Double = 16000
    static let outputSampleRate: Double = 24000
    static let outputBytesPerSecond: Int = Int(outputSampleRate) * 2 // 48,000 B/s (48 B/ms)

    var onMicChunk: ((Data) -> Void)?
    var onMicLevel: ((Double) -> Void)?
    var onPlaybackIdle: (() -> Void)?

    private let engine = AVAudioEngine()
    private let playerNode = AVAudioPlayerNode()
    private let outputFormat = AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: PcmAudioEngine.outputSampleRate, channels: 1, interleaved: false)!
    private var converter: AVAudioConverter?
    private var isPlayerAttached = false
    private var isRunningMic = false

    // Mic buffer state (protected by micLock because tap callback runs on an audio thread)
    private let micLock = NSLock()
    private var pcmSendBuffer = Data()
    private let chunkTargetBytes = 1920 // 60ms @ 16kHz mono 16-bit PCM

    // Playback jitter buffer state (protected by bufferLock)
    private let bufferLock = NSLock()
    private var playbackPendingBytes = Data()
    private var scheduledBuffers = 0
    private var isPrebuffering = true
    private var playbackStreamEnded = false
    private var playbackGeneration: UInt64 = 0
    private var drainTimer: DispatchSourceTimer?

    /// Buffer 200ms of audio before starting playback (or resuming after an underrun)
    /// to absorb Cloudflare Tunnel / cellular packet jitter without stuttering.
    private let prebufferBytes = 9600      // 200ms @ 24kHz mono Int16
    /// Schedule smooth 80ms chunks into AVAudioPlayerNode to minimize boundary clicks/overhead.
    private let scheduleChunkBytes = 3840  // 80ms @ 24kHz mono Int16
    /// If the stream pauses mid-turn with partial audio buffered, drain it after 260ms.
    private let stallDrainDelay: TimeInterval = 0.26

    private static let pcm16OutFormat = AVAudioFormat(
        commonFormat: .pcmFormatInt16,
        sampleRate: PcmAudioEngine.inputSampleRate,
        channels: 1,
        interleaved: true
    )!

    func configureAudioSession(forStandby: Bool = false) throws {
        let session = AVAudioSession.sharedInstance()
        var options: AVAudioSession.CategoryOptions = [
            .defaultToSpeaker,
            .allowBluetoothHFP,
            .allowBluetoothA2DP,
            .mixWithOthers
        ]
        if forStandby {
            // Keep session ducking friendly when playing audio in background
            options.remove(.duckOthers)
        }
        try session.setCategory(.playAndRecord, mode: .voiceChat, options: options)
        try session.setPreferredSampleRate(Self.inputSampleRate)
        try session.setPreferredIOBufferDuration(0.02)
        try session.setActive(true, options: [])
    }

    func startMicCapture() throws {
        guard !isRunningMic else { return }
        try configureAudioSession()
        attachPlayerIfNeeded()

        let input = engine.inputNode
        let hwFormat = input.outputFormat(forBus: 0)
        guard hwFormat.sampleRate > 0, hwFormat.channelCount > 0 else {
            throw NSError(domain: "JollyAudio", code: 1, userInfo: [NSLocalizedDescriptionKey: "Microphone format unavailable."])
        }

        let conv = AVAudioConverter(from: hwFormat, to: Self.pcm16OutFormat)
        conv?.sampleRateConverterQuality = AVAudioQuality.high.rawValue
        micLock.lock()
        converter = conv
        pcmSendBuffer.removeAll(keepingCapacity: true)
        micLock.unlock()

        input.removeTap(onBus: 0)
        input.installTap(onBus: 0, bufferSize: 1024, format: hwFormat) { [weak self] buffer, _ in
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
        guard isRunningMic else { return }
        engine.inputNode.removeTap(onBus: 0)
        isRunningMic = false
        micLock.lock()
        pcmSendBuffer.removeAll()
        converter = nil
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
    }

    // MARK: - Playback Jitter Buffer Helpers

    private func ensurePlaybackEngineRunning() {
        attachPlayerIfNeeded()
        if !engine.isRunning {
            do {
                try configureAudioSession()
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

    /// Extracts sample-aligned Int16 PCM chunks from `playbackPendingBytes`. Caller must hold `bufferLock`.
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

        // Drain full 80ms aligned chunks while keeping any odd trailing byte for the next WS frame.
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

        // Decode little-endian Int16 without assuming pointer alignment.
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

            // If we hit the end of scheduled buffers while more bytes are queued,
            // drain immediately (if enough or stream ended) or re-enter prebuffer to absorb jitter.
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

    private func handleInputBuffer(_ buffer: AVAudioPCMBuffer) {
        micLock.lock()
        let conv = converter
        micLock.unlock()
        guard let conv else { return }

        // Compute normalized RMS level matching desktop Boosted VU meter
        let frameLen = Int(buffer.frameLength)
        if frameLen > 0, let floatData = buffer.floatChannelData?[0] {
            var sumSq: Double = 0
            for i in 0..<frameLen {
                let s = Double(floatData[i])
                sumSq += s * s
            }
            let rms = sqrt(sumSq / Double(frameLen))
            let level = min(1.0, max(0.0, rms * 3.8))
            DispatchQueue.main.async { [weak self] in
                self?.onMicLevel?(level)
            }
        }

        let ratio = Self.inputSampleRate / buffer.format.sampleRate
        let outCap = AVAudioFrameCount(ceil(Double(buffer.frameLength) * ratio) + 64)
        guard let outBuf = AVAudioPCMBuffer(pcmFormat: Self.pcm16OutFormat, frameCapacity: outCap) else { return }

        var consumed = false
        var error: NSError?
        let status = conv.convert(to: outBuf, error: &error) { _, outStatus in
            if consumed {
                outStatus.pointee = .noDataNow
                return nil
            }
            consumed = true
            outStatus.pointee = .haveData
            return buffer
        }

        guard status != .error, error == nil, outBuf.frameLength > 0,
              let int16Ptr = outBuf.int16ChannelData?[0] else {
            return
        }

        var chunksToSend: [Data] = []
        micLock.lock()
        pcmSendBuffer.append(UnsafeBufferPointer(start: int16Ptr, count: Int(outBuf.frameLength)))
        while pcmSendBuffer.count >= chunkTargetBytes {
            chunksToSend.append(Data(pcmSendBuffer.prefix(chunkTargetBytes)))
            pcmSendBuffer.removeFirst(chunkTargetBytes)
        }
        micLock.unlock()

        for chunk in chunksToSend {
            onMicChunk?(chunk)
        }
    }
}
