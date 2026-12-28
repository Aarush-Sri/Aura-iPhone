import AVFoundation
import Foundation
import Speech

/// Always-on wake-word listener using `SFSpeechRecognizer`.
/// - Strips punctuation before matching so Apple's `"Hey, Jolly!"` reliably triggers `"hey jolly"`.
/// - Auto-falls back from on-device to standard recognition if the local speech asset isn't available.
/// - Protects the recognition request with a lock to eliminate audio-tap race conditions.
/// - Uses `format: nil` on `installTap` and resets `AVAudioEngine` cleanly across route changes.
final class WakeWordEngine {
    var onWakeDetected: ((String) -> Void)?
    var onStatusChanged: ((Bool, String) -> Void)?
    var onError: ((String) -> Void)?

    private lazy var recognizer: SFSpeechRecognizer? = {
        if let us = SFSpeechRecognizer(locale: Locale(identifier: "en-US")), us.isAvailable {
            return us
        }
        return SFSpeechRecognizer(locale: Locale.current) ?? SFSpeechRecognizer(locale: Locale(identifier: "en-US"))
    }()

    private let audioEngine = AVAudioEngine()
    private let reqLock = NSLock()
    private var request: SFSpeechAudioBufferRecognitionRequest?
    private var task: SFSpeechRecognitionTask?
    private var cycleTimer: Timer?
    private var isRestarting = false
    private var cooldownUntil: Date = .distantPast
    private var wakePhrase: String = "hey jolly"
    private(set) var isListening = false
    private(set) var isStandbyDesired = false

    private var lastTranscriptSeen = ""
    private var sessionStartTime: Date = .distantPast
    private var quickOnDeviceFailures = 0
    private var allowOnDevice = true

    init() {
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(handleInterruption(_:)),
            name: AVAudioSession.interruptionNotification,
            object: nil
        )
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(handleRouteChange(_:)),
            name: AVAudioSession.routeChangeNotification,
            object: nil
        )
    }

    deinit {
        NotificationCenter.default.removeObserver(self)
        stop()
    }

    static func requestPermissions() async -> (mic: Bool, speech: Bool) {
        let micGranted = await withCheckedContinuation { cont in
            AVAudioApplication.requestRecordPermission { granted in
                cont.resume(returning: granted)
            }
        }
        let speechStatus = await withCheckedContinuation { cont in
            SFSpeechRecognizer.requestAuthorization { status in
                cont.resume(returning: status)
            }
        }
        return (micGranted, speechStatus == .authorized)
    }

    func updateWakeWord(_ phrase: String) {
        let normalized = Self.normalize(phrase)
        wakePhrase = normalized.isEmpty ? "hey jolly" : normalized
    }

    func start(wakeWord: String) {
        updateWakeWord(wakeWord)
        isStandbyDesired = true
        quickOnDeviceFailures = 0
        allowOnDevice = true
        DispatchQueue.main.async { [weak self] in
            self?.startSession()
        }
    }

    func pauseForActiveTurn() {
        teardownRecognition(keepDesired: true)
        DispatchQueue.main.async { [weak self] in
            self?.onStatusChanged?(false, "Active turn")
        }
    }

    func resumeIfDesired(afterDelay delay: TimeInterval = 0.55) {
        guard isStandbyDesired, !isListening else { return }
        cooldownUntil = Date().addingTimeInterval(max(1.2, delay + 1.0))
        DispatchQueue.main.asyncAfter(deadline: .now() + delay) { [weak self] in
            guard let self, self.isStandbyDesired, !self.isListening else { return }
            self.startSession()
        }
    }

    func stop() {
        isStandbyDesired = false
        teardownRecognition(keepDesired: false)
        DispatchQueue.main.async { [weak self] in
            self?.onStatusChanged?(false, "Standby off")
        }
    }

    private func startSession() {
        guard isStandbyDesired else { return }
        guard let recognizer, recognizer.isAvailable else {
            DispatchQueue.main.async { [weak self] in
                self?.onError?("Speech recognizer is currently unavailable.")
                self?.onStatusChanged?(false, "Speech unavailable")
            }
            return
        }

        teardownRecognition(keepDesired: true)
        lastTranscriptSeen = ""
        sessionStartTime = Date()

        do {
            let session = AVAudioSession.sharedInstance()
            try session.setCategory(
                .playAndRecord,
                mode: .measurement,
                options: [.defaultToSpeaker, .allowBluetoothHFP, .allowBluetoothA2DP, .mixWithOthers]
            )
            try session.setActive(true, options: [])

            let req = SFSpeechAudioBufferRecognitionRequest()
            req.shouldReportPartialResults = true
            req.taskHint = .dictation
            if allowOnDevice && recognizer.supportsOnDeviceRecognition {
                req.requiresOnDeviceRecognition = true
            }
            req.contextualStrings = [wakePhrase, "hey jolly", "jolly", "ok jolly"]

            reqLock.lock()
            request = req
            reqLock.unlock()

            let input = audioEngine.inputNode
            let format = input.outputFormat(forBus: 0)
            if format.sampleRate <= 0 || format.channelCount == 0 {
                audioEngine.reset()
                let retryFormat = input.outputFormat(forBus: 0)
                guard retryFormat.sampleRate > 0, retryFormat.channelCount > 0 else {
                    throw NSError(
                        domain: "JollyWake",
                        code: 2,
                        userInfo: [NSLocalizedDescriptionKey: "No microphone input available."]
                    )
                }
            }

            input.removeTap(onBus: 0)
            input.installTap(onBus: 0, bufferSize: 1024, format: nil) { [weak self] buffer, _ in
                guard let self else { return }
                self.reqLock.lock()
                let activeReq = self.request
                self.reqLock.unlock()
                activeReq?.append(buffer)
            }

            audioEngine.prepare()
            try audioEngine.start()

            isListening = true
            let modeLabel = (allowOnDevice && recognizer.supportsOnDeviceRecognition) ? "on-device" : "live"
            DispatchQueue.main.async { [weak self] in
                guard let self else { return }
                self.onStatusChanged?(true, "Listening · \"\(self.wakePhrase)\" (\(modeLabel))")
            }

            task = recognizer.recognitionTask(with: req) { [weak self] result, error in
                guard let self else { return }
                if let result {
                    let raw = result.bestTranscription.formattedString
                    let normalized = Self.normalize(raw)
                    if normalized != self.lastTranscriptSeen {
                        self.lastTranscriptSeen = normalized
                        self.evaluateTranscript(normalized)
                    }
                }

                if let error {
                    let elapsed = Date().timeIntervalSince(self.sessionStartTime)
                    let nsErr = error as NSError
                    // If on-device recognition fails quickly (e.g. missing offline asset), fall back immediately.
                    if self.allowOnDevice && elapsed < 2.5 && nsErr.code != 216 && nsErr.code != 301 {
                        self.quickOnDeviceFailures += 1
                        if self.quickOnDeviceFailures >= 1 {
                            self.allowOnDevice = false
                        }
                    }
                    if self.isStandbyDesired && !self.isRestarting {
                        self.scheduleRestart(delay: 0.45)
                    }
                } else if result?.isFinal ?? false {
                    if self.isStandbyDesired && !self.isRestarting {
                        self.scheduleRestart(delay: 0.35)
                    }
                }
            }

            DispatchQueue.main.async { [weak self] in
                self?.cycleTimer?.invalidate()
                self?.cycleTimer = Timer.scheduledTimer(withTimeInterval: 45.0, repeats: false) { [weak self] _ in
                    guard let self, self.isStandbyDesired else { return }
                    self.scheduleRestart(delay: 0.15)
                }
            }
        } catch {
            isListening = false
            DispatchQueue.main.async { [weak self] in
                self?.onError?("Wake word mic error: \(error.localizedDescription)")
                self?.onStatusChanged?(false, "Mic error")
            }
        }
    }

    private func evaluateTranscript(_ normalizedTranscript: String) {
        guard Date() >= cooldownUntil, !normalizedTranscript.isEmpty else { return }

        var candidates = [wakePhrase]
        if wakePhrase == "hey jolly" {
            candidates.append(contentsOf: [
                "hey joly", "hey jollie", "hey jollys", "hey dolly", "hey golly",
                "hey holly", "hey molly", "hey charlie", "hey joey", "a jolly",
                "ok jolly", "okay jolly", "yo jolly", "hi jolly"
            ])
        }

        for phrase in candidates {
            if let range = normalizedTranscript.range(of: phrase) {
                let trailing = String(normalizedTranscript[range.upperBound...])
                    .trimmingCharacters(in: .whitespacesAndNewlines)
                cooldownUntil = Date().addingTimeInterval(2.2)
                teardownRecognition(keepDesired: true)
                DispatchQueue.main.async { [weak self] in
                    self?.onWakeDetected?(trailing)
                }
                return
            }
        }
    }

    private static func normalize(_ text: String) -> String {
        let lower = text.lowercased()
        let stripped = lower.unicodeScalars.map { scalar -> Character in
            if CharacterSet.alphanumerics.contains(scalar) || CharacterSet.whitespacesAndNewlines.contains(scalar) {
                return Character(scalar)
            }
            return " "
        }
        return String(stripped)
            .components(separatedBy: .whitespacesAndNewlines)
            .filter { !$0.isEmpty }
            .joined(separator: " ")
    }

    private func scheduleRestart(delay: TimeInterval) {
        guard !isRestarting, isStandbyDesired else { return }
        isRestarting = true
        teardownRecognition(keepDesired: true)
        DispatchQueue.main.asyncAfter(deadline: .now() + delay) { [weak self] in
            guard let self else { return }
            self.isRestarting = false
            if self.isStandbyDesired {
                self.startSession()
            }
        }
    }

    private func teardownRecognition(keepDesired: Bool) {
        cycleTimer?.invalidate()
        cycleTimer = nil

        task?.cancel()
        task = nil

        reqLock.lock()
        let oldReq = request
        request = nil
        reqLock.unlock()
        oldReq?.endAudio()

        audioEngine.inputNode.removeTap(onBus: 0)
        if audioEngine.isRunning {
            audioEngine.stop()
        }
        audioEngine.reset()
        isListening = false

        if !keepDesired {
            isStandbyDesired = false
        }
    }

    @objc private func handleInterruption(_ notification: Notification) {
        guard let info = notification.userInfo,
              let typeRaw = info[AVAudioSessionInterruptionTypeKey] as? UInt,
              let type = AVAudioSession.InterruptionType(rawValue: typeRaw) else {
            return
        }
        switch type {
        case .began:
            teardownRecognition(keepDesired: true)
            DispatchQueue.main.async { [weak self] in
                self?.onStatusChanged?(false, "Interrupted")
            }
        case .ended:
            let optsRaw = info[AVAudioSessionInterruptionOptionKey] as? UInt ?? 0
            let opts = AVAudioSession.InterruptionOptions(rawValue: optsRaw)
            if opts.contains(.shouldResume) && isStandbyDesired {
                scheduleRestart(delay: 0.55)
            }
        @unknown default:
            break
        }
    }

    @objc private func handleRouteChange(_ notification: Notification) {
        guard isStandbyDesired, isListening else { return }
        scheduleRestart(delay: 0.65)
    }
}
