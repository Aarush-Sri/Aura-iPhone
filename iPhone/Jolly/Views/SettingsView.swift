import SwiftUI

/// Mirrors desktop `SettingsWindow.cs` aesthetic + iPhone wake-word, background & Keychain settings.
struct SettingsView: View {
    @EnvironmentObject private var controller: AppController
    @Environment(\.dismiss) private var dismiss

    @State private var draft: AppConfig = .default
    @State private var draftApiKey = ""
    @State private var testStatus = ""
    @State private var testing = false

    var body: some View {
        NavigationStack {
            ZStack {
                JollyTheme.settingsBgGradient.ignoresSafeArea()

                ScrollView {
                    VStack(spacing: 16) {
                        sectionCard("AURA CONNECTION") {
                            fieldRow("Server URL", placeholder: "http://192.168.1.100:8000", text: $draft.apiBaseUrl, keyboard: .URL)
                            Divider().overlay(JollyTheme.divider)
                            secureFieldRow("API Key (Keychain)", placeholder: "Bearer token from .env", text: $draftApiKey)
                            Divider().overlay(JollyTheme.divider)
                            fieldRow("Preferred Model / Provider", placeholder: "Auto (optional)", text: $draft.model, keyboard: .default)

                            HStack(spacing: 10) {
                                Button(testing ? "Testing…" : "Test Connection") {
                                    testConnection()
                                }
                                .buttonStyle(JollySecondaryButtonStyle())
                                .disabled(testing)

                                if !testStatus.isEmpty {
                                    Text(testStatus)
                                        .font(.system(size: 12))
                                        .foregroundStyle(testStatus.hasPrefix("Connected") ? JollyTheme.talking : JollyTheme.danger)
                                        .lineLimit(2)
                                }
                                Spacer()
                            }
                            .padding(.top, 4)
                        }

                        sectionCard("WAKE WORD & VOICE") {
                            fieldRow("Wake Phrase", placeholder: "hey jolly", text: $draft.wakeWord, keyboard: .default)
                            Divider().overlay(JollyTheme.divider)
                            VStack(alignment: .leading, spacing: 6) {
                                HStack {
                                    Text("Auto-Send Pause Delay")
                                        .font(.system(size: 13.5, weight: .medium))
                                        .foregroundStyle(JollyTheme.textPrimary)
                                    Spacer()
                                    Text(String(format: "%.1fs", draft.voiceSilenceTimeoutSeconds))
                                        .font(.system(size: 12, weight: .semibold, design: .monospaced))
                                        .foregroundStyle(JollyTheme.listening)
                                }
                                Slider(value: $draft.voiceSilenceTimeoutSeconds, in: 0.7...3.0, step: 0.1)
                                    .tint(JollyTheme.listening)
                                Text("Jolly automatically sends your voice after you pause speaking.")
                                    .font(.system(size: 11.5))
                                    .foregroundStyle(JollyTheme.textMuted)
                            }
                            Divider().overlay(JollyTheme.divider)
                            toggleRow("Enable Wake Word", subtitle: "Listen on-device for your wake phrase", isOn: $draft.wakeWordEnabled)
                            Divider().overlay(JollyTheme.divider)
                            toggleRow("Keep Active in Background", subtitle: "Uses iOS background audio mode so wake word stays live", isOn: $draft.keepAliveInBackground)
                            Divider().overlay(JollyTheme.divider)
                            toggleRow("Auto-Send Trailing Command", subtitle: "\"Hey Jolly, turn on AC\" sends instantly", isOn: $draft.autoSendAfterWake)
                            Divider().overlay(JollyTheme.divider)
                            toggleRow("Dynamic Island Live Activity", subtitle: "Status: \(controller.liveActivityStatus)", isOn: $draft.liveActivityEnabled)
                        }

                        sectionCard("ALERTS & INTERFACE") {
                            toggleRow("Proactive Alerts", subtitle: "Connect to WS /v1/alerts/ws", isOn: $draft.alertsEnabled)
                            Divider().overlay(JollyTheme.divider)
                            toggleRow("Speak Incoming Alerts", subtitle: "Read alerts aloud using iOS TTS", isOn: $draft.speakAlerts)
                            Divider().overlay(JollyTheme.divider)
                            toggleRow("Show Hoodie Bot Sprite", subtitle: "Animate Jolly above the Dynamic Island", isOn: $draft.showSprite)
                            Divider().overlay(JollyTheme.divider)
                            toggleRow("Haptic Feedback", subtitle: "Subtle feedback on wake & alerts", isOn: $draft.hapticFeedback)
                        }

                        Text("iOS requires the orange microphone indicator while background wake-word listening is active. Force-quitting the app stops listening — use the Action Button or Siri Shortcut \"Start Jolly Voice\" to relaunch hands-free.")
                            .font(.system(size: 11.5))
                            .foregroundStyle(JollyTheme.textMuted)
                            .padding(.horizontal, 4)
                    }
                    .padding(16)
                }
            }
            .navigationTitle("Settings")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) {
                    Button("Cancel") { dismiss() }
                        .foregroundStyle(JollyTheme.textSecondary)
                }
                ToolbarItem(placement: .topBarTrailing) {
                    Button("Save") {
                        controller.saveSettings(newConfig: draft, newApiKey: draftApiKey)
                        dismiss()
                    }
                    .fontWeight(.semibold)
                    .foregroundStyle(JollyTheme.textPrimary)
                }
            }
        }
        .preferredColorScheme(.dark)
        .onAppear {
            draft = controller.config
            draftApiKey = controller.apiKey
        }
    }

    private func sectionCard<Content: View>(_ title: String, @ViewBuilder content: @escaping () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(title)
                .font(.system(size: 10.5, weight: .semibold, design: .monospaced))
                .tracking(1.4)
                .foregroundStyle(JollyTheme.textMuted)
                .padding(.leading, 4)

            ObsidianCard(cornerRadius: 14, rim: JollyTheme.islandRim) {
                VStack(alignment: .leading, spacing: 11) {
                    content()
                }
                .padding(14)
            }
        }
    }

    private func fieldRow(_ label: String, placeholder: String, text: Binding<String>, keyboard: UIKeyboardType) -> some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(label)
                .font(.system(size: 12.5, weight: .medium))
                .foregroundStyle(JollyTheme.textSecondary)
            TextField("", text: text, prompt: Text(placeholder).foregroundStyle(JollyTheme.textMuted))
                .font(.system(size: 14))
                .foregroundStyle(JollyTheme.textPrimary)
                .textInputAutocapitalization(.never)
                .autocorrectionDisabled()
                .keyboardType(keyboard)
                .padding(.horizontal, 11)
                .padding(.vertical, 9)
                .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 9, style: .continuous))
                .overlay(
                    RoundedRectangle(cornerRadius: 9, style: .continuous)
                        .strokeBorder(JollyTheme.border, lineWidth: 1)
                )
        }
    }

    private func secureFieldRow(_ label: String, placeholder: String, text: Binding<String>) -> some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(label)
                .font(.system(size: 12.5, weight: .medium))
                .foregroundStyle(JollyTheme.textSecondary)
            SecureField("", text: text, prompt: Text(placeholder).foregroundStyle(JollyTheme.textMuted))
                .font(.system(size: 14))
                .foregroundStyle(JollyTheme.textPrimary)
                .textInputAutocapitalization(.never)
                .autocorrectionDisabled()
                .padding(.horizontal, 11)
                .padding(.vertical, 9)
                .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 9, style: .continuous))
                .overlay(
                    RoundedRectangle(cornerRadius: 9, style: .continuous)
                        .strokeBorder(JollyTheme.border, lineWidth: 1)
                )
        }
    }

    private func toggleRow(_ title: String, subtitle: String, isOn: Binding<Bool>) -> some View {
        Toggle(isOn: isOn) {
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(.system(size: 13.5, weight: .medium))
                    .foregroundStyle(JollyTheme.textPrimary)
                Text(subtitle)
                    .font(.system(size: 11.5))
                    .foregroundStyle(JollyTheme.textMuted)
            }
        }
        .tint(JollyTheme.toggleTrackOn)
    }

    private func testConnection() {
        testing = true
        testStatus = ""
        let client = AuraChatClient(timeout: 10)
        Task {
            do {
                let status = try await client.fetchStatus(config: draft, apiKey: draftApiKey)
                let count = status.providers.filter { $0.configured && $0.healthy }.count
                testStatus = "Connected (\(count) provider\(count == 1 ? "" : "s") healthy)"
            } catch {
                testStatus = error.localizedDescription
            }
            testing = false
        }
    }
}
