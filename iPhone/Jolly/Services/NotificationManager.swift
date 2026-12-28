import AVFoundation
import Foundation
import UserNotifications

/// Local notifications for AURA alerts with Acknowledge / Snooze 30m / Dismiss banner actions
/// plus reliable speaker-routed TTS playback via `AVSpeechSynthesizerDelegate`.
final class NotificationManager: NSObject, UNUserNotificationCenterDelegate, AVSpeechSynthesizerDelegate {
    static let categoryId = "JOLLY_ALERT"
    static let ackActionId = "JOLLY_ALERT_ACK"
    static let snoozeActionId = "JOLLY_ALERT_SNOOZE"
    static let dismissActionId = "JOLLY_ALERT_DISMISS"

    var onAction: ((String, String) -> Void)? // (actionId, alertId)

    private let synthesizer = AVSpeechSynthesizer()
    private var speechFinishedHandler: (() -> Void)?

    override init() {
        super.init()
        synthesizer.delegate = self
    }

    func configure() {
        let center = UNUserNotificationCenter.current()
        center.delegate = self

        let ack = UNNotificationAction(identifier: Self.ackActionId, title: "Acknowledge", options: [])
        let snooze = UNNotificationAction(identifier: Self.snoozeActionId, title: "Snooze 30m", options: [])
        let dismiss = UNNotificationAction(identifier: Self.dismissActionId, title: "Dismiss", options: [.destructive])

        let category = UNNotificationCategory(
            identifier: Self.categoryId,
            actions: [ack, snooze, dismiss],
            intentIdentifiers: [],
            options: []
        )
        center.setNotificationCategories([category])
    }

    func requestPermission() async -> Bool {
        do {
            return try await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound, .badge])
        } catch {
            return false
        }
    }

    func presentLocalAlert(_ alert: AlertRecord, speak: Bool) {
        let content = UNMutableNotificationContent()
        content.title = alert.title
        content.body = alert.body
        content.sound = .default
        content.categoryIdentifier = Self.categoryId
        content.userInfo = ["alert_id": alert.alertId]
        content.interruptionLevel = alert.isUrgent ? .timeSensitive : (alert.isHighPriority ? .active : .passive)

        let req = UNNotificationRequest(identifier: alert.alertId, content: content, trigger: nil)
        UNUserNotificationCenter.current().add(req)

        if speak {
            speakText("\(alert.title). \(alert.body)")
        }
    }

    func speakText(_ text: String, onFinished: (() -> Void)? = nil) {
        let cleaned = DirectiveParser.cleanForSpeech(text)
        guard !cleaned.isEmpty else {
            onFinished?()
            return
        }

        // Ensure TTS routes cleanly to the loud speaker or connected Bluetooth headphones.
        PcmAudioEngine.activateForSpeechPlayback()

        speechFinishedHandler = nil
        if synthesizer.isSpeaking {
            synthesizer.stopSpeaking(at: .immediate)
        }

        speechFinishedHandler = onFinished
        let utterance = AVSpeechUtterance(string: cleaned)
        utterance.rate = AVSpeechUtteranceDefaultSpeechRate * 1.01
        utterance.pitchMultiplier = 1.02
        utterance.voice = Self.preferredVoice()
        synthesizer.speak(utterance)
    }

    func stopSpeaking() {
        speechFinishedHandler = nil
        if synthesizer.isSpeaking {
            synthesizer.stopSpeaking(at: .immediate)
        }
    }

    private static func preferredVoice() -> AVSpeechSynthesisVoice? {
        let englishVoices = AVSpeechSynthesisVoice.speechVoices().filter {
            $0.language.lowercased().hasPrefix("en-us")
        }
        if let premium = englishVoices.first(where: { $0.quality == .premium }) {
            return premium
        }
        if let enhanced = englishVoices.first(where: { $0.quality == .enhanced }) {
            return enhanced
        }
        return AVSpeechSynthesisVoice(language: "en-US")
    }

    // MARK: - AVSpeechSynthesizerDelegate

    func speechSynthesizer(_ synthesizer: AVSpeechSynthesizer, didFinish utterance: AVSpeechUtterance) {
        let handler = speechFinishedHandler
        speechFinishedHandler = nil
        DispatchQueue.main.async {
            handler?()
        }
    }

    func speechSynthesizer(_ synthesizer: AVSpeechSynthesizer, didCancel utterance: AVSpeechUtterance) {
        let handler = speechFinishedHandler
        speechFinishedHandler = nil
        DispatchQueue.main.async {
            handler?()
        }
    }

    // MARK: - UNUserNotificationCenterDelegate

    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        willPresent notification: UNNotification,
        withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void
    ) {
        completionHandler([.banner, .sound, .list])
    }

    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        didReceive response: UNNotificationResponse,
        withCompletionHandler completionHandler: @escaping () -> Void
    ) {
        if let alertId = response.notification.request.content.userInfo["alert_id"] as? String {
            onAction?(response.actionIdentifier, alertId)
        }
        completionHandler()
    }
}
