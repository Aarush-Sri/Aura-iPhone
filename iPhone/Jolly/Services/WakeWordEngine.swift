import AVFoundation
import Foundation
import Speech

/// Always-on wake-word listener using on-device `SFSpeechRecognizer`.
/// Keeps an `AVAudioSession` active under `UIBackgroundModes = [audio]` so it continues listening
/// while the app is backgrounded or the screen is locked, and seamlessly rolls recognition tasks
/// every ~50 seconds to bypass Apple's ~60-second continuous recognition limit.
final class WakeWordEngine {
    var onWakeDetected: ((String) -> Void)?
    var onStatusChanged: ((Bool, String) -> Void)?
    var onError: ((String) -> Void)?

    private let recognizer: SFSpeechRecognizer? = SFSpeechRecognizer(locale: Locale(identifier: "en-US"))
    private let audioEngine = AVAudioEngine()
    private var request: SFSpeechAudioBufferRecognitionRequest?
    private var task: SFSpeechRecognitionTask?
    private var cycleTimer: Timer?
    private var isRestarting = false
    private var cooldownUntil: Date = .distantPast
    private var wakePhrase: String = "hey jolly"
    private(set) var isListening = false
    private(set) var isStandbyDesired = false

    private var lastTranscriptSeen = ""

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
        let normalized = phrase.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        wakePhrase = normalized.isEmpty ? "hey jolly" : normalized
    }

    func start(wakeWord: String) {
        updateWakeWord(wakeWord)
        isStandbyDesired = true
        startSession()
    }

    /// Temporarily pauses wake listening (e.g., while streaming voice or speaking TTS) without forgetting standby intent.
    func pauseForActiveTurn() {
        teardownRecognition(keepDesired: true)
        DispatchQueue.main.async { [weak self] in
            self?.onStatusChanged?(false, "Paused for active turn")
        }
    }

    func resumeIfDesired() {
        guard isStandbyDesired, !isListening else { return }
        cooldownUntil = Date().addingTimeInterval(0.75)
        startSession()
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

        do {
            let session = AVAudioSession.sharedInstance()
            try session.setCategory(
                .playAndRecord,
                mode: .measurement,
                options: [.defaultToSpeaker, .allowBluetoothHFP, .allowBluetoothA2DP, .mixWithOthers]
            )
            try session.setActive(true, options: .notifyOthersOnDeactivation)

            let req = SFSpeechAudioBufferRecognitionRequest()
            req.shouldReportPartialResults = true
            req.taskHint = .dictation
            if recognizer.supportsOnDeviceRecognition {
                req.requiresOnDeviceRecognition = true
            }
            // Bias recognizer toward the wake phrase so detection is snappier
            req.contextualStrings = [wakePhrase, "hey jolly", "jolly", "ok jolly"]
            request = req

            let input = audioEngine.inputNode
            let format = input.outputFormat(forBus: 0)
            guard format.sampleRate > 0 else {
                throw NSError(domain: "JollyWake", code: 2, userInfo: [NSLocalizedDescriptionKey: "No microphone input format."])
            }

            input.removeTap(onBus: 0)
            input.installTap(onBus: 0, bufferSize: 1024, format: format) { [weak self] buffer, _ in
                self?.request?.append(buffer)
            }

            audioEngine.prepare()
            try audioEngine.start()

            isListening = true
            DispatchQueue.main.async { [weak self] in
                guard let self else { return }
                self.onStatusChanged?(true, "Listening for \"\(self.wakePhrase)\"")
            }

            task = recognizer.recognitionTask(with: req) { [weak self] result, error in
                guard let self else { return }
                if let result {
                    let transcript = result.bestTranscription.formattedString.lowercased()
                    if transcript != self.lastTranscriptSeen {
                        self.lastTranscriptSeen = transcript
                        self.evaluateTranscript(transcript)
                    }
                }

                if error != nil || (result?.isFinal ?? false) {
                    if self.isStandbyDesired && !self.isRestarting {
                        self.scheduleRestart(delay: 0.45)
                    }
                }
            }

            // Proactively cycle recognition before Apple's ~60s hard session limit.
            cycleTimer = Timer.scheduledTimer(withTimeInterval: 48.0, repeats: false) { [weak self] _ in
                guard let self, self.isStandbyDesired else { return }
                self.scheduleRestart(delay: 0.15)
            }
        } catch {
            isListening = false
            DispatchQueue.main.async { [weak self] in
                self?.onError?("Wake word mic error: \(error.localizedDescription)")
                self?.onStatusChanged?(false, "Mic error")
            }
        }
    }

    private func evaluateTranscript(_ transcript: String) {
        guard Date() >= cooldownUntil else { return }

        // Support minor phonetic variations when the wake word is the default "hey jolly"
        var candidates = [wakePhrase]
        if wakePhrase == "hey jolly" {
            candidates.append(contentsOf: ["hey joly", "hey dolly", "hey golly", "hey charlie", "a jolly", "hey jollie"])
        }

        for phrase in candidates {
            if let range = transcript.range(of: phrase) {
                let trailing = String(transcript[range.upperBound...])
                    .trimmingCharacters(in: CharacterSet.whitespacesAndNewlines.union(.punctuationCharacters))
                cooldownUntil = Date().addingTimeInterval(2.0)
                teardownRecognition(keepDesired: true)
                DispatchQueue.main.async { [weak self] in
                    self?.onWakeDetected?(trailing)
                }
                return
            }
        }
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
        request?.endAudio()
        request = nil
        if audioEngine.isRunning {
            audioEngine.inputNode.removeTap(onBus: 0)
            audioEngine.stop()
        }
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
                scheduleRestart(delay: 0.5)
            }
        @unknown default:
            break
        }
    }

    @objc private func handleRouteChange(_ notification: Notification) {
        guard isStandbyDesired, isListening else { return }
        // Safely re-bind the tap when AirPods/Bluetooth audio routes connect or disconnect.
        scheduleRestart(delay: 0.6)
    }
}
