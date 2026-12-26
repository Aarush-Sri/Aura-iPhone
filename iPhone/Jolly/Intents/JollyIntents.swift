import AppIntents
import Foundation

/// Launches Jolly straight into a live voice turn (ideal for iPhone Action Button, Back Tap, or Siri).
struct StartJollyVoiceIntent: AppIntent {
    static var title: LocalizedStringResource = "Start Jolly Voice"
    static var description = IntentDescription("Opens Jolly and starts a live voice conversation with AURA.")
    static var openAppWhenRun = true

    @MainActor
    func perform() async throws -> some IntentResult {
        AppController.shared.startVoiceSession()
        return .result()
    }
}

/// Toggles background wake-word standby on or off.
struct ToggleJollyStandbyIntent: AppIntent {
    static var title: LocalizedStringResource = "Toggle Jolly Standby"
    static var description = IntentDescription("Turns Jolly's wake-word standby listening on or off.")
    static var openAppWhenRun = true

    @MainActor
    func perform() async throws -> some IntentResult {
        AppController.shared.toggleStandby()
        return .result()
    }
}

/// Sends a one-shot command to AURA directly from Siri or Shortcuts without opening the app.
struct AskJollyIntent: AppIntent {
    static var title: LocalizedStringResource = "Ask Jolly"
    static var description = IntentDescription("Send a command or question straight to your AURA Cloud API.")
    static var openAppWhenRun = false

    @Parameter(title: "Command")
    var prompt: String

    func perform() async throws -> some IntentResult & ReturnsValue<String> & ProvidesDialog {
        let store = ConfigStore()
        let config = store.loadConfig()
        let apiKey = KeychainStore.loadApiKey()
        guard !apiKey.isEmpty else {
            return .result(value: "Missing API key", dialog: "Open Jolly Settings to add your AURA API key first.")
        }

        let client = AuraChatClient()
        let res = try await client.sendMessage(
            config: config,
            apiKey: apiKey,
            sessionId: store.loadSessionId(),
            userMessage: prompt
        )
        if let sid = res.sessionId, !sid.isEmpty {
            store.saveSessionId(sid)
        }
        let spoken = DirectiveParser.parse(res.reply).spokenText
        return .result(value: spoken, dialog: IntentDialog(stringLiteral: spoken))
    }
}

struct JollyShortcutsProvider: AppShortcutsProvider {
    static var appShortcuts: [AppShortcut] {
        AppShortcut(
            intent: StartJollyVoiceIntent(),
            phrases: [
                "Talk to \(.applicationName)",
                "Start \(.applicationName) voice"
            ],
            shortTitle: "Talk to Jolly",
            systemImageName: "mic.fill"
        )
        AppShortcut(
            intent: AskJollyIntent(),
            phrases: [
                "Ask \(.applicationName) something"
            ],
            shortTitle: "Ask Jolly",
            systemImageName: "waveform"
        )
        AppShortcut(
            intent: ToggleJollyStandbyIntent(),
            phrases: [
                "Toggle \(.applicationName) standby"
            ],
            shortTitle: "Jolly Standby",
            systemImageName: "ear.fill"
        )
    }
}
