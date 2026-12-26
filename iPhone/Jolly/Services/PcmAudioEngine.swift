import AVFoundation
import Foundation

/// Full-duplex PCM audio I/O matching desktop `PcmAudioIO.cs`:
/// - Mic capture resampled to 16 kHz mono Int16 PCM (40ms-style streaming chunks)
/// - Speaker playback from 24 kHz mono Int16 PCM chunks with clean flush/barge-in
final class PcmAudioEngine {
    static let inputSampleRate: Double = 16000
    static let outputSampleRate: Double = 24000

    var onMicChunk: ((Data) -> Void)?
    var onMicLevel: ((Double) -> Void)?
    var onPlaybackIdle: (() -> Void)?

    private let engine = AVAudioEngine()
    private let playerNode = AVAudioPlayerNode()
    private let outputFormat = AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: PcmAudioEngine.outputSampleRate, channels: 1, interleaved: false)!
    private var converter: AVAudioConverter?
    private var isPlayerAttached = false
    private var isRunningMic = false
    private var scheduledBuffers = 0
    private let bufferLock = NSLock()
    private var pcmSendBuffer = Data()
    private let chunkTargetBytes = 1280 // 40ms @ 16kHz mono 16-bit PCM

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

        converter = AVAudioConverter(from: hwFormat, to: Self.pcm16OutFormat)
        pcmSendBuffer.removeAll(keepingCapacity: true)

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
        pcmSendBuffer.removeAll()
        DispatchQueue.main.async { [weak self] in
            self?.onMicLevel?(0)
        }
    }

    func enqueuePcm24k(_ data: Data) {
        guard data.count >= 2 else { return }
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

        let sampleCount = data.count / 2
        guard let floatBuffer = AVAudioPCMBuffer(pcmFormat: outputFormat, frameCapacity: AVAudioFrameCount(sampleCount)),
              let channel = floatBuffer.floatChannelData?[0] else {
            return
        }
        floatBuffer.frameLength = AVAudioFrameCount(sampleCount)

        data.withUnsafeBytes { raw in
            guard let samples = raw.bindMemory(to: Int16.self).baseAddress else { return }
            for i in 0..<sampleCount {
                channel[i] = Float(samples[i]) / 32768.0
            }
        }

        bufferLock.lock()
        scheduledBuffers += 1
        bufferLock.unlock()

        playerNode.scheduleBuffer(floatBuffer, completionCallbackType: .dataPlayedBack) { [weak self] _ in
            guard let self else { return }
            var becameIdle = false
            self.bufferLock.lock()
            self.scheduledBuffers = max(0, self.scheduledBuffers - 1)
            if self.scheduledBuffers == 0 {
                becameIdle = true
            }
            self.bufferLock.unlock()
            if becameIdle {
                DispatchQueue.main.async {
                    self.onPlaybackIdle?()
                }
            }
        }
    }

    func flushPlayback() {
        bufferLock.lock()
        scheduledBuffers = 0
        bufferLock.unlock()
        if isPlayerAttached {
            playerNode.stop()
            playerNode.reset()
        }
    }

    var isPlaying: Bool {
        bufferLock.lock()
        defer { bufferLock.unlock() }
        return scheduledBuffers > 0
    }

    func stopAll() {
        stopMicCapture()
        flushPlayback()
        if engine.isRunning {
            engine.stop()
        }
    }

    private func attachPlayerIfNeeded() {
        guard !isPlayerAttached else { return }
        engine.attach(playerNode)
        engine.connect(playerNode, to: engine.mainMixerNode, format: outputFormat)
        isPlayerAttached = true
    }

    private func handleInputBuffer(_ buffer: AVAudioPCMBuffer) {
        guard let converter else { return }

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
        let outCap = AVAudioFrameCount(Double(buffer.frameLength) * ratio + 64)
        guard let outBuf = AVAudioPCMBuffer(pcmFormat: Self.pcm16OutFormat, frameCapacity: outCap) else { return }

        var consumed = false
        var error: NSError?
        let status = converter.convert(to: outBuf, error: &error) { _, outStatus in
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

        pcmSendBuffer.append(UnsafeBufferPointer(start: int16Ptr, count: Int(outBuf.frameLength)))

        while pcmSendBuffer.count >= chunkTargetBytes {
            let chunk = Data(pcmSendBuffer.prefix(chunkTargetBytes))
            pcmSendBuffer.removeFirst(chunkTargetBytes)
            onMicChunk?(chunk)
        }
    }
}
