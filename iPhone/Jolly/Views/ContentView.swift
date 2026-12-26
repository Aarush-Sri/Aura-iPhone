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
            // Clean void-black canvas with a restrained cool radial depth vignette
            ZStack {
                JollyTheme.canvas
                RadialGradient(
                    colors: [stateAccentColor.opacity(0.11), .clear],
                    center: .init(x: 0.5, y: 0.40),
                    startRadius: 20,
                    endRadius: 300
                )
            }
            .ignoresSafeArea()
            .onTapGesture {
                inputFocused = false
            }

            VStack(spacing: 0) {
                topBar
                    .padding(.horizontal, 20)
                    .padding(.top, 10)

                Spacer(minLength: 18)

                // Futuristic minimal voice centerpiece
                VStack(spacing: 24) {
                    voiceOrbStage

                    VStack(spacing: 12) {
                        Text(stateCodeLabel)
                            .font(.system(size: 11, weight: .semibold, design: .monospaced))
                            .tracking(2.0)
                            .foregroundStyle(stateAccentColor)

                        WaveformBarsView(
                            state: controller.botState,
                            micLevel: controller.micLevel,
                            barWidth: 2.6,
                            maxHeight: 24,
                            spacing: 4.5
                        )

                        Text(subtitleText)
                            .font(.system(size: 13.5, weight: .regular))
                            .foregroundStyle(JollyTheme.textSecondary)
                            .multilineTextAlignment(.center)
                            .lineLimit(2)
                            .padding(.horizontal, 36)
                    }

                    // Contextual card (appears cleanly only for replies, alerts, or quick actions)
                    if shouldShowContextCard {
                        contextCard
                            .padding(.horizontal, 20)
                            .transition(.opacity.combined(with: .scale(scale: 0.98)))
                    }
                }

                Spacer(minLength: 18)

                if let banner = controller.errorBanner, !banner.isEmpty {
                    errorPill(banner)
                        .padding(.horizontal, 20)
                        .padding(.bottom, 10)
                        .transition(.move(edge: .bottom).combined(with: .opacity))
                }

                bottomDock
                    .padding(.horizontal, 20)
                    .padding(.bottom, 16)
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

    // MARK: - Top Minimal Bar

    private var topBar: some View {
        HStack(spacing: 10) {
            HStack(spacing: 7) {
                Circle()
                    .fill(connectionDotColor)
                    .frame(width: 6.5, height: 6.5)
                Text(connectionText.uppercased())
                    .font(.system(size: 10.5, weight: .semibold, design: .monospaced))
                    .tracking(1.1)
                    .foregroundStyle(JollyTheme.textSecondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 11)
            .padding(.vertical, 7)
            .background(JollyTheme.surface, in: Capsule())
            .overlay(Capsule().strokeBorder(JollyTheme.border, lineWidth: 1))

            Spacer()

            topIconButton("bell", badge: controller.activeAlertCount) {
                controller.showAlertsSheet = true
            }
            topIconButton("clock.arrow.circlepath") {
                controller.showHistorySheet = true
            }
            topIconButton("slider.horizontal.3") {
                controller.showSettingsSheet = true
            }
        }
    }

    private func topIconButton(_ symbol: String, badge: Int = 0, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            ZStack(alignment: .topTrailing) {
                Image(systemName: symbol)
                    .font(.system(size: 14, weight: .medium))
                    .foregroundStyle(JollyTheme.textSecondary)
                    .frame(width: 36, height: 36)
                    .background(JollyTheme.surface, in: Circle())
                    .overlay(Circle().strokeBorder(JollyTheme.border, lineWidth: 1))

                if badge > 0 {
                    Text("\(min(badge, 99))")
                        .font(.system(size: 9, weight: .bold, design: .monospaced))
                        .foregroundStyle(JollyTheme.accentInk)
                        .padding(.horizontal, 4.5)
                        .padding(.vertical, 1.5)
                        .background(JollyTheme.danger, in: Capsule())
                        .offset(x: 4, y: -3)
                }
            }
        }
    }

    // MARK: - Futuristic Precision Orb Stage

    private var voiceOrbStage: some View {
        let reactiveScale = controller.botState == .listening ? (1.0 + controller.micLevel * 0.14) : 1.0

        return Button {
            controller.toggleVoiceSession()
        } label: {
            ZStack {
                // Outer precision ring
                Circle()
                    .strokeBorder(stateAccentColor.opacity(0.16), lineWidth: 1)
                    .frame(width: 224, height: 224)
                    .scaleEffect(reactiveScale)
                    .animation(.easeOut(duration: 0.08), value: controller.micLevel)

                // Mid hairline ring
                Circle()
                    .strokeBorder(stateAccentColor.opacity(isActiveState ? 0.50 : 0.20), lineWidth: 1.25)
                    .frame(width: 194, height: 194)
                    .scaleEffect(1.0 + (reactiveScale - 1.0) * 0.55)
                    .animation(.easeOut(duration: 0.08), value: controller.micLevel)

                // Inner matte void disc
                Circle()
                    .fill(JollyTheme.surface)
                    .frame(width: 170, height: 170)
                    .overlay(
                        Circle()
                            .strokeBorder(JollyTheme.border, lineWidth: 1)
                    )

                if controller.config.showSprite, let image = spriteEngine.currentImage {
                    Image(uiImage: image)
                        .interpolation(.high)
                        .resizable()
                        .scaledToFit()
                        .frame(width: 136, height: 124)
                } else {
                    Image(systemName: orbFallbackIcon)
                        .font(.system(size: 40, weight: .ultraLight))
                        .foregroundStyle(isActiveState ? stateAccentColor : JollyTheme.textPrimary)
                }
            }
        }
        .buttonStyle(.plain)
        .accessibilityLabel(controller.isVoiceSessionActive ? "Stop voice session" : "Talk to Jolly")
    }

    // MARK: - Contextual Response / Alert Card

    private var shouldShowContextCard: Bool {
        if controller.surfaceMode == .alert && controller.currentAlert != nil { return true }
        if controller.surfaceMode == .output && !controller.lastReplyRaw.isEmpty { return true }
        if controller.surfaceMode == .listening && !controller.lastTranscript.isEmpty { return true }
        return false
    }

    private var contextCard: some View {
        ObsidianCard(cornerRadius: 18, rim: activeRimGradient) {
            VStack(alignment: .leading, spacing: 0) {
                if controller.surfaceMode == .alert, let alert = controller.currentAlert {
                    inlineAlertBody(alert)
                } else if controller.surfaceMode == .output && !controller.lastReplyRaw.isEmpty {
                    HStack {
                        Text("RESPONSE")
                            .font(.system(size: 10, weight: .semibold, design: .monospaced))
                            .tracking(1.4)
                            .foregroundStyle(JollyTheme.textMuted)
                        Spacer()
                        Button {
                            controller.copyLastReply()
                        } label: {
                            Image(systemName: controller.copiedFeedback ? "checkmark" : "doc.on.doc")
                                .font(.system(size: 11.5, weight: .medium))
                                .foregroundStyle(controller.copiedFeedback ? JollyTheme.talking : JollyTheme.textSecondary)
                                .frame(width: 28, height: 28)
                                .background(Color.white.opacity(0.05), in: Circle())
                        }
                        Button {
                            controller.surfaceMode = .compact
                        } label: {
                            Image(systemName: "xmark")
                                .font(.system(size: 10.5, weight: .semibold))
                                .foregroundStyle(JollyTheme.textSecondary)
                                .frame(width: 28, height: 28)
                                .background(Color.white.opacity(0.05), in: Circle())
                        }
                    }
                    .padding(.horizontal, 16)
                    .padding(.top, 12)
                    .padding(.bottom, 6)

                    Rectangle().fill(JollyTheme.divider).frame(height: 1).padding(.horizontal, 16)

                    ScrollView {
                        MarkdownTextView(rawText: controller.lastReplyRaw)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(.horizontal, 16)
                            .padding(.vertical, 12)
                    }
                    .frame(maxHeight: 200)
                } else if controller.surfaceMode == .listening && !controller.lastTranscript.isEmpty {
                    Text(controller.lastTranscript)
                        .font(.system(size: 14))
                        .foregroundStyle(JollyTheme.textPrimary)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(.horizontal, 16)
                        .padding(.vertical, 13)
                }
            }
        }
    }

    private func inlineAlertBody(_ alert: AlertRecord) -> some View {
        VStack(alignment: .leading, spacing: 11) {
            HStack {
                Circle()
                    .fill(alert.isUrgent ? JollyTheme.danger : JollyTheme.listening)
                    .frame(width: 6.5, height: 6.5)
                Text(alert.priority.uppercased())
                    .font(.system(size: 10, weight: .semibold, design: .monospaced))
                    .tracking(1.4)
                    .foregroundStyle(alert.isUrgent ? JollyTheme.danger : JollyTheme.listening)
                Spacer()
                Button {
                    controller.surfaceMode = .compact
                } label: {
                    Image(systemName: "xmark")
                        .font(.system(size: 10.5, weight: .semibold))
                        .foregroundStyle(JollyTheme.textSecondary)
                }
            }

            Text(alert.title)
                .font(.system(size: 14.5, weight: .semibold))
                .foregroundStyle(JollyTheme.textPrimary)

            if !alert.body.isEmpty {
                Text(alert.body)
                    .font(.system(size: 13))
                    .foregroundStyle(JollyTheme.bodyText)
                    .lineLimit(4)
            }

            HStack(spacing: 8) {
                Button("Ack") {
                    Task { await controller.acknowledgeAlert(alert.alertId) }
                }
                .buttonStyle(JollyPrimaryButtonStyle())

                Button("Snooze") {
                    Task { await controller.snoozeAlert(alert.alertId, minutes: 30) }
                }
                .buttonStyle(JollySecondaryButtonStyle())

                Spacer()

                Button("Dismiss") {
                    Task { await controller.dismissAlert(alert.alertId) }
                }
                .font(.system(size: 12.5, weight: .medium))
                .foregroundStyle(JollyTheme.danger)
            }
        }
        .padding(16)
    }

    private func errorPill(_ text: String) -> some View {
        HStack(spacing: 9) {
            Circle()
                .fill(JollyTheme.danger)
                .frame(width: 6, height: 6)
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
        .padding(.horizontal, 14)
        .padding(.vertical, 10)
        .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .strokeBorder(JollyTheme.danger.opacity(0.32), lineWidth: 1)
        )
    }

    // MARK: - Minimal Futuristic Bottom Dock

    private var bottomDock: some View {
        VStack(spacing: 11) {
            HStack(spacing: 10) {
                // Wake-word standby toggle
                Button {
                    controller.toggleStandby()
                } label: {
                    HStack(spacing: 7) {
                        Circle()
                            .fill(controller.isWakeActive ? JollyTheme.listening : JollyTheme.textMuted.opacity(0.6))
                            .frame(width: 6.5, height: 6.5)
                        Text(controller.isWakeActive ? "WAKE ON" : "WAKE OFF")
                            .font(.system(size: 11.5, weight: .semibold, design: .monospaced))
                            .tracking(1.1)
                    }
                    .foregroundStyle(controller.isWakeActive ? JollyTheme.listening : JollyTheme.textSecondary)
                    .frame(maxWidth: .infinity)
                    .frame(height: 46)
                    .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 13, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 13, style: .continuous)
                            .strokeBorder(controller.isWakeActive ? JollyTheme.listening.opacity(0.45) : JollyTheme.border, lineWidth: 1)
                    )
                }

                // Primary Talk / Done button
                Button {
                    if controller.botState == .talking {
                        controller.interruptReply()
                    } else {
                        controller.toggleVoiceSession()
                    }
                } label: {
                    HStack(spacing: 7) {
                        Image(systemName: primaryActionIcon)
                            .font(.system(size: 12.5, weight: .semibold))
                        Text(primaryActionLabel)
                            .font(.system(size: 11.5, weight: .bold, design: .monospaced))
                            .tracking(1.1)
                    }
                    .foregroundStyle(JollyTheme.accentInk)
                    .frame(maxWidth: .infinity)
                    .frame(height: 46)
                    .background(
                        controller.isVoiceSessionActive
                            ? AnyShapeStyle(JollyTheme.cyanGradient)
                            : AnyShapeStyle(JollyTheme.accentGradient),
                        in: RoundedRectangle(cornerRadius: 13, style: .continuous)
                    )
                }
            }

            // Clean single-row command input
            ObsidianCard(cornerRadius: 14, rim: inputFocused ? JollyTheme.listeningRim : JollyTheme.islandRim) {
                HStack(spacing: 10) {
                    TextField("", text: $controller.inputText, prompt: Text("Message Jolly…").foregroundStyle(JollyTheme.textMuted))
                        .font(.system(size: 15))
                        .foregroundStyle(JollyTheme.textPrimary)
                        .tint(JollyTheme.listening)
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
                .padding(.leading, 15)
                .padding(.trailing, 8)
                .frame(height: 48)
            }
        }
    }

    // MARK: - Computed Visual Tokens

    private var isActiveState: Bool {
        controller.botState != .idle || controller.isWakeActive
    }

    private var stateAccentColor: Color {
        if controller.surfaceMode == .alert {
            return controller.currentAlert?.isUrgent == true ? JollyTheme.danger : JollyTheme.listening
        }
        switch controller.botState {
        case .listening: return JollyTheme.listening
        case .talking: return JollyTheme.talking
        case .thinking: return JollyTheme.indigo
        case .standby: return JollyTheme.listening
        case .idle: return JollyTheme.textMuted
        }
    }

    private var stateCodeLabel: String {
        if controller.surfaceMode == .alert {
            return "ALERT"
        }
        switch controller.botState {
        case .idle: return "READY"
        case .standby: return "STANDBY"
        case .listening: return "LISTENING"
        case .thinking: return "PROCESSING"
        case .talking: return "SPEAKING"
        }
    }

    private var subtitleText: String {
        if controller.botState == .listening {
            return controller.statusLabel == "Listening…" ? "Speak naturally — tap Stop when done" : controller.statusLabel
        }
        if controller.botState == .standby {
            return "Say \"\(controller.config.wakeWord)\" or tap Talk"
        }
        if controller.surfaceMode == .alert, let alert = controller.currentAlert {
            return alert.title
        }
        return controller.botState == .idle ? "Tap the orb or say your wake phrase" : controller.statusLabel
    }

    private var primaryActionIcon: String {
        if controller.botState == .talking { return "stop.fill" }
        return controller.isVoiceSessionActive ? "stop.fill" : "mic.fill"
    }

    private var primaryActionLabel: String {
        if controller.botState == .talking { return "STOP" }
        return controller.isVoiceSessionActive ? "DONE" : "TALK"
    }

    private var orbFallbackIcon: String {
        switch controller.botState {
        case .listening: return "waveform"
        case .thinking: return "ellipsis"
        case .talking: return "speaker.wave.2"
        case .standby: return "mic"
        case .idle: return "circle.circle"
        }
    }

    private var activeRimGradient: LinearGradient {
        switch controller.surfaceMode {
        case .listening: return JollyTheme.listeningRim
        case .thinking: return JollyTheme.thinkingRim
        case .talking: return JollyTheme.talkingRim
        case .alert: return controller.currentAlert?.isUrgent == true ? JollyTheme.urgentRim : JollyTheme.listeningRim
        default: return JollyTheme.islandRim
        }
    }

    private var connectionDotColor: Color {
        if !controller.hasApiKey { return JollyTheme.warning }
        if controller.serverHealthy == true { return JollyTheme.talking }
        if controller.serverHealthy == false { return JollyTheme.danger }
        return JollyTheme.textMuted
    }

    private var connectionText: String {
        if !controller.hasApiKey { return "Setup" }
        if controller.serverHealthy == true { return "Online" }
        if controller.serverHealthy == false { return "Offline" }
        return "Aura"
    }
}
