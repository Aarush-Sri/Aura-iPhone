import SwiftUI

struct ContentView: View {
    @EnvironmentObject private var controller: AppController
    @ObservedObject private var spriteEngine: SpriteEngine
    @FocusState private var inputFocused: Bool

    init() {
        _spriteEngine = ObservedObject(wrappedValue: AppController.shared.spriteEngine)
    }

    var body: some View {
        ZStack {
            JollyTheme.canvas
                .ignoresSafeArea()
                .onTapGesture {
                    inputFocused = false
                }

            VStack(spacing: 0) {
                topStatusBar
                    .padding(.horizontal, 18)
                    .padding(.top, 8)

                Spacer(minLength: 14)

                // Hero Dynamic Island & Animated Jolly Sprite
                VStack(spacing: 22) {
                    if controller.config.showSprite {
                        spriteStage
                    }

                    dynamicIslandPill
                        .padding(.horizontal, 18)
                }

                Spacer(minLength: 14)

                if let banner = controller.errorBanner, !banner.isEmpty {
                    errorPill(banner)
                        .padding(.horizontal, 18)
                        .padding(.bottom, 10)
                        .transition(.move(edge: .bottom).combined(with: .opacity))
                }

                bottomDock
                    .padding(.horizontal, 18)
                    .padding(.bottom, 14)
            }
        }
        .animation(JollyTheme.springMorph, value: controller.surfaceMode)
        .animation(JollyTheme.springMorph, value: controller.botState)
        .animation(JollyTheme.quickFade, value: controller.errorBanner)
        .sheet(isPresented: $controller.showSettingsSheet) {
            SettingsView()
                .environmentObject(controller)
        }
        .sheet(isPresented: $controller.showAlertsSheet) {
            AlertSheetView()
                .environmentObject(controller)
        }
        .sheet(isPresented: $controller.showHistorySheet) {
            HistorySheetView()
                .environmentObject(controller)
        }
    }

    // MARK: - Top Bar

    private var topStatusBar: some View {
        HStack(spacing: 10) {
            HStack(spacing: 7) {
                Circle()
                    .fill(connectionDotColor)
                    .frame(width: 7, height: 7)
                Text(connectionText)
                    .font(.system(size: 12.5, weight: .medium))
                    .foregroundStyle(JollyTheme.textSecondary)
            }
            .padding(.horizontal, 11)
            .padding(.vertical, 6)
            .background(JollyTheme.surface, in: Capsule())
            .overlay(Capsule().strokeBorder(JollyTheme.border, lineWidth: 1))

            Spacer()

            // Alerts button
            Button {
                controller.showAlertsSheet = true
            } label: {
                ZStack(alignment: .topTrailing) {
                    Image(systemName: "bell")
                        .font(.system(size: 14, weight: .medium))
                        .foregroundStyle(JollyTheme.textSecondary)
                        .frame(width: 34, height: 34)
                        .background(JollyTheme.surface, in: Circle())
                        .overlay(Circle().strokeBorder(JollyTheme.border, lineWidth: 1))

                    if controller.activeAlertCount > 0 {
                        Text("\(min(controller.activeAlertCount, 99))")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundStyle(.white)
                            .padding(.horizontal, 4.5)
                            .padding(.vertical, 1.5)
                            .background(JollyTheme.danger, in: Capsule())
                            .offset(x: 4, y: -3)
                    }
                }
            }

            // History / Memory
            Button {
                controller.showHistorySheet = true
            } label: {
                Image(systemName: "clock.arrow.circlepath")
                    .font(.system(size: 14, weight: .medium))
                    .foregroundStyle(JollyTheme.textSecondary)
                    .frame(width: 34, height: 34)
                    .background(JollyTheme.surface, in: Circle())
                    .overlay(Circle().strokeBorder(JollyTheme.border, lineWidth: 1))
            }

            // Settings
            Button {
                controller.showSettingsSheet = true
            } label: {
                Image(systemName: "gearshape")
                    .font(.system(size: 14, weight: .medium))
                    .foregroundStyle(JollyTheme.textSecondary)
                    .frame(width: 34, height: 34)
                    .background(JollyTheme.surface, in: Circle())
                    .overlay(Circle().strokeBorder(JollyTheme.border, lineWidth: 1))
            }
        }
    }

    // MARK: - Jolly Sprite

    private var spriteStage: some View {
        Button {
            controller.toggleVoiceSession()
        } label: {
            ZStack {
                Circle()
                    .fill(
                        RadialGradient(
                            colors: [spriteGlowColor.opacity(0.20), .clear],
                            center: .center,
                            startRadius: 16,
                            endRadius: 96
                        )
                    )
                    .frame(width: 192, height: 192)

                if let image = spriteEngine.currentImage {
                    Image(uiImage: image)
                        .interpolation(.high)
                        .resizable()
                        .scaledToFit()
                        .frame(width: 168, height: 152)
                } else {
                    Image(systemName: "waveform.circle")
                        .font(.system(size: 64, weight: .light))
                        .foregroundStyle(JollyTheme.textMuted)
                }
            }
        }
        .buttonStyle(.plain)
        .accessibilityLabel(controller.isVoiceSessionActive ? "Stop voice session" : "Talk to Jolly")
    }

    // MARK: - Morphing Obsidian Dynamic Island

    private var dynamicIslandPill: some View {
        ObsidianCard(cornerRadius: 20, rim: activeRimGradient) {
            VStack(spacing: 0) {
                // Header row (always visible)
                HStack(spacing: 10) {
                    WaveformBarsView(
                        state: controller.botState,
                        micLevel: controller.micLevel,
                        barWidth: 2.8,
                        maxHeight: 19,
                        spacing: 3.0
                    )

                    if let alert = controller.currentAlert, controller.surfaceMode == .alert {
                        Circle()
                            .fill(alert.isUrgent ? JollyTheme.danger : JollyTheme.listening)
                            .frame(width: 6, height: 6)
                    }

                    Text(headerTitle)
                        .font(.system(size: 13.5, weight: .medium))
                        .foregroundStyle(JollyTheme.textPrimary)
                        .lineLimit(1)

                    Spacer(minLength: 4)

                    if controller.surfaceMode == .output && !controller.lastReplyRaw.isEmpty {
                        Button {
                            controller.copyLastReply()
                        } label: {
                            Image(systemName: controller.copiedFeedback ? "checkmark" : "doc.on.doc")
                                .font(.system(size: 12, weight: .medium))
                                .foregroundStyle(controller.copiedFeedback ? JollyTheme.talking : JollyTheme.textSecondary)
                                .frame(width: 28, height: 28)
                                .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 7, style: .continuous))
                        }
                    }

                    if controller.botState == .talking || controller.isVoiceSessionActive {
                        Button {
                            controller.interruptReply()
                        } label: {
                            Image(systemName: "stop.fill")
                                .font(.system(size: 10, weight: .bold))
                                .foregroundStyle(JollyTheme.textPrimary)
                                .frame(width: 28, height: 28)
                                .background(Color.white.opacity(0.09), in: RoundedRectangle(cornerRadius: 7, style: .continuous))
                        }
                    } else if controller.surfaceMode == .output || controller.surfaceMode == .alert {
                        Button {
                            controller.surfaceMode = .compact
                        } label: {
                            Image(systemName: "xmark")
                                .font(.system(size: 10.5, weight: .semibold))
                                .foregroundStyle(JollyTheme.textSecondary)
                                .frame(width: 28, height: 28)
                                .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 7, style: .continuous))
                        }
                    }
                }
                .padding(.horizontal, 16)
                .frame(height: 48)
                .contentShape(Rectangle())
                .onTapGesture {
                    if controller.surfaceMode == .compact {
                        controller.surfaceMode = .expanded
                    } else if controller.surfaceMode == .expanded {
                        controller.surfaceMode = .compact
                    }
                }

                // Expanded / Contextual content
                if controller.surfaceMode == .alert, let alert = controller.currentAlert {
                    Rectangle().fill(JollyTheme.divider).frame(height: 1).padding(.horizontal, 14)
                    inlineAlertBody(alert)
                } else if controller.surfaceMode == .output && !controller.lastReplyRaw.isEmpty {
                    Rectangle().fill(JollyTheme.divider).frame(height: 1).padding(.horizontal, 14)
                    ScrollView {
                        MarkdownTextView(rawText: controller.lastReplyRaw)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(.horizontal, 16)
                            .padding(.vertical, 12)
                    }
                    .frame(maxHeight: 240)
                } else if controller.surfaceMode == .expanded {
                    Rectangle().fill(JollyTheme.divider).frame(height: 1).padding(.horizontal, 14)
                    expandedActionStrip
                } else if controller.surfaceMode == .listening && !controller.lastTranscript.isEmpty {
                    Rectangle().fill(JollyTheme.divider).frame(height: 1).padding(.horizontal, 14)
                    Text(controller.lastTranscript)
                        .font(.system(size: 13.5))
                        .foregroundStyle(JollyTheme.textSecondary)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.horizontal, 16)
                        .padding(.vertical, 11)
                }
            }
        }
    }

    private var expandedActionStrip: some View {
        HStack(spacing: 4) {
            inlineStripButton("Voice", color: JollyTheme.listening) {
                controller.toggleVoiceSession()
            }
            inlineStripButton("Standby", color: controller.isWakeActive ? JollyTheme.talking : JollyTheme.textPrimary) {
                controller.toggleStandby()
            }
            inlineStripButton("Clear", color: JollyTheme.danger) {
                controller.clearConversation()
            }
            inlineStripButton("Settings", color: JollyTheme.textPrimary) {
                controller.showSettingsSheet = true
            }
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 7)
    }

    private func inlineStripButton(_ title: String, color: Color, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(title)
                .font(.system(size: 13, weight: .medium))
                .foregroundStyle(color)
                .frame(maxWidth: .infinity)
                .frame(height: 36)
                .background(Color.white.opacity(0.04), in: RoundedRectangle(cornerRadius: 10, style: .continuous))
        }
    }

    private func inlineAlertBody(_ alert: AlertRecord) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            VStack(alignment: .leading, spacing: 4) {
                Text(alert.title)
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundStyle(JollyTheme.textPrimary)
                if !alert.body.isEmpty {
                    Text(alert.body)
                        .font(.system(size: 13))
                        .foregroundStyle(JollyTheme.bodyText)
                        .lineLimit(5)
                }
                if let reason = alert.reason, !reason.isEmpty {
                    Text(reason)
                        .font(.system(size: 11.5))
                        .foregroundStyle(JollyTheme.textMuted)
                }
            }

            HStack(spacing: 8) {
                Button("Acknowledge") {
                    Task { await controller.acknowledgeAlert(alert.alertId) }
                }
                .buttonStyle(JollyPrimaryButtonStyle())

                Button("Snooze") {
                    Task { await controller.snoozeAlert(alert.alertId, minutes: 30) }
                }
                .buttonStyle(JollySecondaryButtonStyle())

                Spacer()

                Button {
                    Task { await controller.dismissAlert(alert.alertId) }
                } label: {
                    Text("Dismiss")
                        .font(.system(size: 12.5, weight: .medium))
                        .foregroundStyle(JollyTheme.danger)
                }
            }
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 12)
    }

    private func errorPill(_ text: String) -> some View {
        HStack(spacing: 9) {
            Image(systemName: "exclamationmark.triangle.fill")
                .font(.system(size: 12))
                .foregroundStyle(JollyTheme.warning)
            Text(text)
                .font(.system(size: 12.5))
                .foregroundStyle(JollyTheme.textPrimary)
                .lineLimit(2)
            Spacer()
            Button {
                controller.errorBanner = nil
            } label: {
                Image(systemName: "xmark")
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundStyle(JollyTheme.textMuted)
            }
        }
        .padding(.horizontal, 13)
        .padding(.vertical, 10)
        .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .strokeBorder(JollyTheme.warning.opacity(0.35), lineWidth: 1)
        )
    }

    // MARK: - Bottom Command Dock

    private var bottomDock: some View {
        VStack(spacing: 12) {
            // Wake-word standby & Voice buttons row
            HStack(spacing: 10) {
                Button {
                    controller.toggleStandby()
                } label: {
                    HStack(spacing: 7) {
                        Circle()
                            .fill(controller.isWakeActive ? JollyTheme.listening : JollyTheme.textMuted.opacity(0.6))
                            .frame(width: 7, height: 7)
                        Text(controller.isWakeActive ? "Standby On" : "Standby")
                            .font(.system(size: 13.5, weight: .medium))
                    }
                    .foregroundStyle(controller.isWakeActive ? JollyTheme.listening : JollyTheme.textSecondary)
                    .frame(maxWidth: .infinity)
                    .frame(height: 44)
                    .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 12, style: .continuous)
                            .strokeBorder(controller.isWakeActive ? JollyTheme.listening.opacity(0.45) : JollyTheme.border, lineWidth: 1)
                    )
                }

                Button {
                    controller.toggleVoiceSession()
                } label: {
                    HStack(spacing: 7) {
                        Image(systemName: controller.isVoiceSessionActive ? "waveform" : "mic.fill")
                            .font(.system(size: 13.5, weight: .semibold))
                        Text(controller.isVoiceSessionActive ? "Done" : "Talk")
                            .font(.system(size: 13.5, weight: .semibold))
                    }
                    .foregroundStyle(controller.isVoiceSessionActive ? .black : JollyTheme.accentInk)
                    .frame(maxWidth: .infinity)
                    .frame(height: 44)
                    .background(
                        controller.isVoiceSessionActive
                            ? AnyShapeStyle(JollyTheme.listening)
                            : AnyShapeStyle(JollyTheme.accentGradient),
                        in: RoundedRectangle(cornerRadius: 12, style: .continuous)
                    )
                }
            }

            // Direct single-row command input matching desktop capsule input
            ObsidianCard(cornerRadius: 14, rim: inputFocused ? JollyTheme.thinkingRim : JollyTheme.islandRim) {
                HStack(spacing: 10) {
                    TextField("", text: $controller.inputText, prompt: Text("Ask Jolly anything…").foregroundStyle(JollyTheme.textMuted))
                        .font(.system(size: 15))
                        .foregroundStyle(JollyTheme.textPrimary)
                        .tint(JollyTheme.textPrimary)
                        .submitLabel(.send)
                        .focused($inputFocused)
                        .onSubmit {
                            controller.submitInput()
                        }

                    let isEmpty = controller.inputText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
                    Button {
                        inputFocused = false
                        controller.submitInput()
                    } label: {
                        Image(systemName: "arrow.up")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundStyle(isEmpty ? JollyTheme.sendDisabledInk : JollyTheme.accentInk)
                            .frame(width: 32, height: 32)
                            .background(
                                isEmpty ? AnyShapeStyle(JollyTheme.sendDisabledBg) : AnyShapeStyle(JollyTheme.accentGradient),
                                in: RoundedRectangle(cornerRadius: 9, style: .continuous)
                            )
                    }
                    .disabled(isEmpty)
                }
                .padding(.leading, 14)
                .padding(.trailing, 8)
                .frame(height: 48)
            }
        }
    }

    // MARK: - Computed Visual Tokens

    private var activeRimGradient: LinearGradient {
        switch controller.surfaceMode {
        case .listening: return JollyTheme.listeningRim
        case .thinking: return JollyTheme.thinkingRim
        case .talking: return JollyTheme.talkingRim
        case .alert: return controller.currentAlert?.isUrgent == true ? JollyTheme.urgentRim : JollyTheme.listeningRim
        default:
            return controller.isWakeActive ? JollyTheme.listeningRim : JollyTheme.islandRim
        }
    }

    private var spriteGlowColor: Color {
        switch controller.botState {
        case .listening: return JollyTheme.listening
        case .talking: return JollyTheme.talking
        case .standby: return JollyTheme.listening
        case .thinking: return JollyTheme.indigo
        case .idle: return JollyTheme.listening
        }
    }

    private var headerTitle: String {
        if controller.surfaceMode == .alert, let alert = controller.currentAlert {
            return alert.title
        }
        return controller.statusLabel
    }

    private var connectionDotColor: Color {
        if !controller.hasApiKey { return JollyTheme.warning }
        if controller.serverHealthy == true { return JollyTheme.talking }
        if controller.serverHealthy == false { return JollyTheme.danger }
        return JollyTheme.textMuted
    }

    private var connectionText: String {
        if !controller.hasApiKey { return "Setup required" }
        if controller.isWakeActive { return "Active · \"\(controller.config.wakeWord)\"" }
        if controller.serverHealthy == true {
            return controller.activeProviderSummary.isEmpty ? "Connected" : controller.activeProviderSummary
        }
        if controller.serverHealthy == false { return "Offline" }
        return "AURA"
    }
}
