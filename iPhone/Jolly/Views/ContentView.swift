import SwiftUI

struct ContentView: View {
    @EnvironmentObject private var controller: AppController
    @ObservedObject private var spriteEngine: SpriteEngine
    @FocusState private var composerFocused: Bool
    @Namespace private var modeNamespace

    init() {
        _spriteEngine = ObservedObject(wrappedValue: AppController.shared.spriteEngine)
    }

    var body: some View {
        ZStack {
            // Void-black canvas with subtle state vignette in Voice mode
            ZStack {
                JollyTheme.canvas
                if controller.activeViewMode == .voice {
                    RadialGradient(
                        colors: [stateAccentColor.opacity(0.11), .clear],
                        center: .init(x: 0.5, y: 0.39),
                        startRadius: 20,
                        endRadius: 300
                    )
                }
            }
            .ignoresSafeArea()
            .onTapGesture {
                if controller.activeViewMode == .voice {
                    composerFocused = false
                }
            }

            VStack(spacing: 0) {
                topBar
                    .padding(.horizontal, 16)
                    .padding(.top, 8)
                    .padding(.bottom, 6)

                if controller.activeViewMode == .voice {
                    voiceContent
                        .transition(.opacity.combined(with: .scale(scale: 0.99)))
                } else {
                    chatContent
                        .transition(.opacity)
                }
            }
        }
        .animation(JollyTheme.springMorph, value: controller.activeViewMode)
        .animation(JollyTheme.springMorph, value: controller.surfaceMode)
        .animation(JollyTheme.springMorph, value: controller.botState)
        .animation(JollyTheme.quickFade, value: controller.errorBanner)
        .animation(JollyTheme.quickFade, value: controller.isUserSpeaking)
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

    // MARK: - Top Minimal Bar with Voice / Chat Switcher

    private var topBar: some View {
        HStack(spacing: 10) {
            // Compact connection dot badge
            HStack(spacing: 6) {
                Circle()
                    .fill(connectionDotColor)
                    .frame(width: 6.5, height: 6.5)
                Text(connectionText.uppercased())
                    .font(.system(size: 10, weight: .semibold, design: .monospaced))
                    .tracking(0.9)
                    .foregroundStyle(JollyTheme.textSecondary)
                    .lineLimit(1)
            }
            .padding(.horizontal, 9.5)
            .padding(.vertical, 7)
            .background(JollyTheme.surface, in: Capsule())
            .overlay(Capsule().strokeBorder(JollyTheme.border, lineWidth: 1))

            Spacer(minLength: 4)

            // Sleek Voice | Chat segmented pill
            HStack(spacing: 2) {
                modeTabButton(title: "Voice", icon: "waveform", mode: .voice)
                modeTabButton(title: "Chat", icon: "bubble.left", mode: .chat)
            }
            .padding(3)
            .background(JollyTheme.surface, in: Capsule())
            .overlay(Capsule().strokeBorder(JollyTheme.border, lineWidth: 1))

            Spacer(minLength: 4)

            HStack(spacing: 6) {
                topIconButton("bell", badge: controller.activeAlertCount) {
                    composerFocused = false
                    controller.showAlertsSheet = true
                }
                topIconButton("slider.horizontal.3") {
                    composerFocused = false
                    controller.showSettingsSheet = true
                }
            }
        }
    }

    private func modeTabButton(title: String, icon: String, mode: MainViewMode) -> some View {
        let selected = controller.activeViewMode == mode
        return Button {
            if mode == .voice {
                composerFocused = false
            }
            withAnimation(JollyTheme.springMorph) {
                controller.activeViewMode = mode
            }
        } label: {
            HStack(spacing: 5) {
                Image(systemName: icon)
                    .font(.system(size: 10.5, weight: .semibold))
                Text(title)
                    .font(.system(size: 11.5, weight: .semibold))
            }
            .foregroundStyle(selected ? JollyTheme.accentInk : JollyTheme.textSecondary)
            .padding(.horizontal, 11)
            .padding(.vertical, 6)
            .background {
                if selected {
                    Capsule()
                        .fill(JollyTheme.accentGradient)
                        .matchedGeometryEffect(id: "modeThumb", in: modeNamespace)
                }
            }
        }
        .buttonStyle(.plain)
    }

    private func topIconButton(_ symbol: String, badge: Int = 0, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            ZStack(alignment: .topTrailing) {
                Image(systemName: symbol)
                    .font(.system(size: 13.5, weight: .medium))
                    .foregroundStyle(JollyTheme.textSecondary)
                    .frame(width: 34, height: 34)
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

    // MARK: - Voice Mode

    private var voiceContent: some View {
        VStack(spacing: 0) {
            Spacer(minLength: 14)

            VStack(spacing: 22) {
                voiceOrbStage

                VStack(spacing: 11) {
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

                    // Auto end-of-speech hairline indicator when user pauses
                    if controller.botState == .listening && controller.speechSilenceProgress > 0.04 {
                        GeometryReader { geo in
                            ZStack(alignment: .leading) {
                                Capsule()
                                    .fill(Color.white.opacity(0.08))
                                Capsule()
                                    .fill(JollyTheme.listening)
                                    .frame(width: geo.size.width * min(1.0, controller.speechSilenceProgress))
                                    .animation(.linear(duration: 0.08), value: controller.speechSilenceProgress)
                            }
                        }
                        .frame(width: 96, height: 2.5)
                        .transition(.opacity)
                    }

                    Text(voiceSubtitleText)
                        .font(.system(size: 13.5, weight: .regular))
                        .foregroundStyle(controller.isUserSpeaking || !controller.lastTranscript.isEmpty ? JollyTheme.textPrimary : JollyTheme.textSecondary)
                        .multilineTextAlignment(.center)
                        .lineLimit(3)
                        .padding(.horizontal, 32)
                }

                if shouldShowVoiceContextCard {
                    voiceContextCard
                        .padding(.horizontal, 20)
                        .transition(.opacity.combined(with: .scale(scale: 0.98)))
                }
            }

            Spacer(minLength: 14)

            if let banner = controller.errorBanner, !banner.isEmpty {
                errorPill(banner, showRetry: false)
                    .padding(.horizontal, 20)
                    .padding(.bottom, 10)
                    .transition(.move(edge: .bottom).combined(with: .opacity))
            }

            voiceBottomDock
                .padding(.horizontal, 20)
                .padding(.bottom, 16)
        }
    }

    private var voiceOrbStage: some View {
        let reactiveScale = (controller.botState == .listening)
            ? (1.0 + controller.micLevel * (controller.isUserSpeaking ? 0.16 : 0.09))
            : 1.0

        return Button {
            controller.toggleVoiceSession(stayInCurrentMode: false)
        } label: {
            ZStack {
                // Outer precision ring
                Circle()
                    .strokeBorder(stateAccentColor.opacity(controller.isUserSpeaking ? 0.30 : 0.14), lineWidth: 1)
                    .frame(width: 224, height: 224)
                    .scaleEffect(reactiveScale)
                    .animation(.easeOut(duration: 0.08), value: controller.micLevel)

                // Mid hairline ring
                Circle()
                    .strokeBorder(stateAccentColor.opacity(isActiveState ? 0.45 : 0.20), lineWidth: 1.25)
                    .frame(width: 194, height: 194)
                    .scaleEffect(1.0 + (reactiveScale - 1.0) * 0.55)
                    .animation(.easeOut(duration: 0.08), value: controller.micLevel)

                // Auto-send pause progress ring
                if controller.botState == .listening && controller.speechSilenceProgress > 0.03 {
                    Circle()
                        .trim(from: 0, to: min(1.0, controller.speechSilenceProgress))
                        .stroke(
                            JollyTheme.listening,
                            style: StrokeStyle(lineWidth: 2.4, lineCap: .round)
                        )
                        .frame(width: 194, height: 194)
                        .rotationEffect(.degrees(-90))
                        .animation(.linear(duration: 0.08), value: controller.speechSilenceProgress)
                }

                // Inner matte void disc
                Circle()
                    .fill(JollyTheme.surface)
                    .frame(width: 170, height: 170)
                    .overlay(Circle().strokeBorder(JollyTheme.border, lineWidth: 1))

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
        .accessibilityLabel(voiceAccessibilityLabel)
    }

    private var shouldShowVoiceContextCard: Bool {
        if controller.surfaceMode == .alert && controller.currentAlert != nil { return true }
        if controller.surfaceMode == .output && !controller.lastReplyRaw.isEmpty && !controller.isVoiceSessionActive {
            return true
        }
        return false
    }

    private var voiceContextCard: some View {
        ObsidianCard(cornerRadius: 18, rim: activeRimGradient) {
            VStack(alignment: .leading, spacing: 0) {
                if controller.surfaceMode == .alert, let alert = controller.currentAlert {
                    inlineAlertBody(alert)
                } else if controller.surfaceMode == .output && !controller.lastReplyRaw.isEmpty {
                    HStack(spacing: 8) {
                        Circle()
                            .fill(JollyTheme.talking)
                            .frame(width: 6, height: 6)
                        Text("JOLLY")
                            .font(.system(size: 10, weight: .semibold, design: .monospaced))
                            .tracking(1.4)
                            .foregroundStyle(JollyTheme.textMuted)
                        Spacer()
                        Button {
                            withAnimation(JollyTheme.springMorph) {
                                controller.activeViewMode = .chat
                            }
                        } label: {
                            Text("Open Chat")
                                .font(.system(size: 11, weight: .medium))
                                .foregroundStyle(JollyTheme.textSecondary)
                                .padding(.horizontal, 9)
                                .padding(.vertical, 5)
                                .background(Color.white.opacity(0.05), in: Capsule())
                        }
                        Button {
                            controller.copyLastReply()
                        } label: {
                            Image(systemName: controller.copiedFeedback ? "checkmark" : "doc.on.doc")
                                .font(.system(size: 11, weight: .medium))
                                .foregroundStyle(controller.copiedFeedback ? JollyTheme.talking : JollyTheme.textSecondary)
                                .frame(width: 26, height: 26)
                                .background(Color.white.opacity(0.05), in: Circle())
                        }
                        Button {
                            controller.surfaceMode = .compact
                        } label: {
                            Image(systemName: "xmark")
                                .font(.system(size: 10, weight: .semibold))
                                .foregroundStyle(JollyTheme.textSecondary)
                                .frame(width: 26, height: 26)
                                .background(Color.white.opacity(0.05), in: Circle())
                        }
                    }
                    .padding(.horizontal, 14)
                    .padding(.top, 11)
                    .padding(.bottom, 7)

                    Rectangle().fill(JollyTheme.divider).frame(height: 1).padding(.horizontal, 14)

                    ScrollView {
                        MarkdownTextView(rawText: controller.lastReplyRaw)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(.horizontal, 14)
                            .padding(.vertical, 11)
                    }
                    .frame(maxHeight: 165)
                }
            }
        }
    }

    private var voiceBottomDock: some View {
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
                            .tracking(1.0)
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

                // Primary Hands-Free Voice Control (no manual "DONE" step!)
                if controller.isVoiceSessionActive && controller.botState != .talking {
                    HStack(spacing: 8) {
                        HStack(spacing: 7) {
                            if controller.botState == .thinking {
                                ProgressView()
                                    .scaleEffect(0.75)
                                    .tint(JollyTheme.accentInk)
                            } else {
                                Circle()
                                    .fill(JollyTheme.accentInk.opacity(controller.isUserSpeaking ? 0.95 : 0.6))
                                    .frame(width: 7, height: 7)
                            }
                            Text(controller.botState == .thinking ? "THINKING" : (controller.isUserSpeaking ? "SPEAKING…" : "LISTENING"))
                                .font(.system(size: 11, weight: .bold, design: .monospaced))
                                .tracking(1.0)
                        }
                        .foregroundStyle(JollyTheme.accentInk)
                        .frame(maxWidth: .infinity)
                        .frame(height: 46)
                        .background(JollyTheme.cyanGradient, in: RoundedRectangle(cornerRadius: 13, style: .continuous))

                        Button {
                            controller.cancelVoiceSession()
                        } label: {
                            Image(systemName: "xmark")
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundStyle(JollyTheme.textPrimary)
                                .frame(width: 46, height: 46)
                                .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 13, style: .continuous))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 13, style: .continuous)
                                        .strokeBorder(JollyTheme.borderStrong, lineWidth: 1)
                                )
                        }
                        .accessibilityLabel("Cancel voice session")
                    }
                    .frame(maxWidth: .infinity)
                } else {
                    Button {
                        if controller.botState == .talking {
                            controller.interruptReply()
                        } else {
                            controller.startVoiceSession(stayInCurrentMode: false)
                        }
                    } label: {
                        HStack(spacing: 7) {
                            Image(systemName: controller.botState == .talking ? "stop.fill" : "mic.fill")
                                .font(.system(size: 12.5, weight: .semibold))
                            Text(controller.botState == .talking ? "INTERRUPT" : "TALK")
                                .font(.system(size: 11.5, weight: .bold, design: .monospaced))
                                .tracking(1.1)
                        }
                        .foregroundStyle(JollyTheme.accentInk)
                        .frame(maxWidth: .infinity)
                        .frame(height: 46)
                        .background(
                            controller.botState == .talking
                                ? AnyShapeStyle(JollyTheme.cyanGradient)
                                : AnyShapeStyle(JollyTheme.accentGradient),
                            in: RoundedRectangle(cornerRadius: 13, style: .continuous)
                        )
                    }
                }
            }

            // Tap-to-chat trigger bar (opens full Chat mode & focuses keyboard cleanly)
            Button {
                withAnimation(JollyTheme.springMorph) {
                    controller.activeViewMode = .chat
                }
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) {
                    composerFocused = true
                }
            } label: {
                ObsidianCard(cornerRadius: 14, rim: JollyTheme.islandRim) {
                    HStack(spacing: 10) {
                        Image(systemName: "message")
                            .font(.system(size: 14, weight: .regular))
                            .foregroundStyle(JollyTheme.textMuted)
                        Text("Message Jolly…")
                            .font(.system(size: 15))
                            .foregroundStyle(JollyTheme.textMuted)
                        Spacer()
                        if !controller.messages.isEmpty {
                            Text("\(controller.messages.count)")
                                .font(.system(size: 10.5, weight: .semibold, design: .monospaced))
                                .foregroundStyle(JollyTheme.textMuted)
                                .padding(.horizontal, 7)
                                .padding(.vertical, 3)
                                .background(Color.white.opacity(0.05), in: Capsule())
                        }
                        Image(systemName: "arrow.up.right")
                            .font(.system(size: 12, weight: .medium))
                            .foregroundStyle(JollyTheme.textMuted)
                    }
                    .padding(.horizontal, 15)
                    .frame(height: 48)
                }
            }
            .buttonStyle(.plain)
        }
    }

    // MARK: - Chat Mode (Full Native Type Chat UI)

    private var chatContent: some View {
        VStack(spacing: 0) {
            // Subtle chat subheader bar with History & Clear actions
            HStack {
                Text(controller.messages.isEmpty ? "NEW CONVERSATION" : "\(controller.messages.count) MESSAGE\(controller.messages.count == 1 ? "" : "S")")
                    .font(.system(size: 10, weight: .semibold, design: .monospaced))
                    .tracking(1.3)
                    .foregroundStyle(JollyTheme.textMuted)

                Spacer()

                Button {
                    composerFocused = false
                    controller.showHistorySheet = true
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "clock.arrow.circlepath")
                            .font(.system(size: 11, weight: .medium))
                        Text("Memory")
                            .font(.system(size: 11.5, weight: .medium))
                    }
                    .foregroundStyle(JollyTheme.textSecondary)
                }

                if !controller.messages.isEmpty {
                    Text("·")
                        .foregroundStyle(JollyTheme.textMuted)
                        .padding(.horizontal, 2)

                    Button("Clear") {
                        controller.clearConversation()
                    }
                    .font(.system(size: 11.5, weight: .medium))
                    .foregroundStyle(JollyTheme.textMuted)
                }
            }
            .padding(.horizontal, 18)
            .padding(.top, 4)
            .padding(.bottom, 8)

            Rectangle()
                .fill(JollyTheme.divider)
                .frame(height: 1)

            // Message Thread
            ScrollViewReader { proxy in
                ScrollView {
                    LazyVStack(alignment: .leading, spacing: 14) {
                        if controller.messages.isEmpty && !controller.isAnyThinking {
                            chatEmptyState
                                .padding(.top, 56)
                        } else {
                            ForEach(controller.messages) { msg in
                                chatBubbleRow(msg)
                                    .id(msg.id)
                            }
                        }

                        if controller.isAnyThinking {
                            thinkingBubble
                                .id("thinking_indicator")
                        }

                        Color.clear
                            .frame(height: 6)
                            .id("chat_bottom")
                    }
                    .padding(.horizontal, 16)
                    .padding(.top, 14)
                    .padding(.bottom, 10)
                }
                .scrollDismissesKeyboard(.interactively)
                .onAppear {
                    scrollToBottom(proxy: proxy, animated: false)
                }
                .onChange(of: controller.messages.count) { _, _ in
                    scrollToBottom(proxy: proxy, animated: true)
                }
                .onChange(of: controller.isAnyThinking) { _, _ in
                    scrollToBottom(proxy: proxy, animated: true)
                }
                .onChange(of: composerFocused) { _, focused in
                    if focused {
                        DispatchQueue.main.asyncAfter(deadline: .now() + 0.18) {
                            scrollToBottom(proxy: proxy, animated: true)
                        }
                    }
                }
            }

            // Inline error with one-tap retry
            if let banner = controller.errorBanner, !banner.isEmpty {
                errorPill(banner, showRetry: controller.lastFailedMessage != nil)
                    .padding(.horizontal, 14)
                    .padding(.bottom, 8)
                    .transition(.move(edge: .bottom).combined(with: .opacity))
            }

            // Compact live voice strip when talking from inside Chat mode
            if controller.isVoiceSessionActive {
                chatVoiceStrip
                    .padding(.horizontal, 14)
                    .padding(.bottom, 8)
                    .transition(.move(edge: .bottom).combined(with: .opacity))
            }

            // Auto-growing Multiline Composer
            chatComposerBar
                .padding(.horizontal, 14)
                .padding(.top, 4)
                .padding(.bottom, 10)
        }
    }

    private var chatEmptyState: some View {
        VStack(spacing: 20) {
            ZStack {
                Circle()
                    .fill(JollyTheme.surface)
                    .frame(width: 62, height: 62)
                    .overlay(Circle().strokeBorder(JollyTheme.border, lineWidth: 1))
                Image(systemName: "sparkle")
                    .font(.system(size: 22, weight: .light))
                    .foregroundStyle(JollyTheme.listening)
            }

            VStack(spacing: 6) {
                Text("Chat with Jolly")
                    .font(.system(size: 18, weight: .semibold))
                    .foregroundStyle(JollyTheme.textPrimary)
                Text("Type a message or tap the mic for hands-free voice.")
                    .font(.system(size: 13.5))
                    .foregroundStyle(JollyTheme.textSecondary)
                    .multilineTextAlignment(.center)
                    .padding(.horizontal, 28)
            }

            VStack(spacing: 8) {
                quickPromptChip("What's my current status?", icon: "wave.3.right")
                quickPromptChip("Summarize my recent alerts", icon: "bell")
                quickPromptChip("Help me plan the rest of my day", icon: "calendar")
            }
            .padding(.top, 4)
        }
        .frame(maxWidth: .infinity)
    }

    private func quickPromptChip(_ text: String, icon: String) -> some View {
        Button {
            composerFocused = false
            controller.sendQuickPrompt(text)
        } label: {
            HStack(spacing: 10) {
                Image(systemName: icon)
                    .font(.system(size: 12.5, weight: .medium))
                    .foregroundStyle(JollyTheme.textMuted)
                    .frame(width: 18)
                Text(text)
                    .font(.system(size: 13.5, weight: .medium))
                    .foregroundStyle(JollyTheme.bodyText)
                Spacer()
                Image(systemName: "arrow.up.right")
                    .font(.system(size: 11, weight: .medium))
                    .foregroundStyle(JollyTheme.textMuted)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 12)
            .frame(maxWidth: 320)
            .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 13, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 13, style: .continuous)
                    .strokeBorder(JollyTheme.border, lineWidth: 1)
            )
        }
        .buttonStyle(.plain)
    }

    @ViewBuilder
    private func chatBubbleRow(_ msg: ChatMessage) -> some View {
        let isUser = msg.role == .user
        if isUser {
            HStack {
                Spacer(minLength: 52)
                VStack(alignment: .trailing, spacing: 4) {
                    Text(msg.content)
                        .font(.system(size: 15))
                        .lineSpacing(2.5)
                        .foregroundStyle(JollyTheme.textPrimary)
                        .textSelection(.enabled)
                        .padding(.horizontal, 14)
                        .padding(.vertical, 10)
                        .background(
                            Color(red: 25/255, green: 29/255, blue: 38/255),
                            in: UnevenRoundedRectangle(
                                topLeadingRadius: 18,
                                bottomLeadingRadius: 18,
                                bottomTrailingRadius: 5,
                                topTrailingRadius: 18,
                                style: .continuous
                            )
                        )
                        .overlay(
                            UnevenRoundedRectangle(
                                topLeadingRadius: 18,
                                bottomLeadingRadius: 18,
                                bottomTrailingRadius: 5,
                                topTrailingRadius: 18,
                                style: .continuous
                            )
                            .strokeBorder(Color.white.opacity(0.09), lineWidth: 1)
                        )

                    HStack(spacing: 4) {
                        if msg.source.contains("voice") {
                            Image(systemName: "mic.fill")
                                .font(.system(size: 8.5))
                                .foregroundStyle(JollyTheme.textMuted)
                        }
                        Text(msg.createdAt, style: .time)
                            .font(.system(size: 10.5))
                            .foregroundStyle(JollyTheme.textMuted)
                    }
                    .padding(.trailing, 4)
                }
            }
        } else {
            let isCopied = controller.copiedMessageId == msg.id
            let isSpeakingThis = controller.isSpeakingMessageId == msg.id

            VStack(alignment: .leading, spacing: 7) {
                HStack(spacing: 6) {
                    Circle()
                        .fill(isSpeakingThis ? JollyTheme.talking : JollyTheme.listening)
                        .frame(width: 6, height: 6)
                    Text("Jolly")
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundStyle(JollyTheme.textSecondary)
                    if msg.source.contains("voice") {
                        Image(systemName: "waveform")
                            .font(.system(size: 9.5))
                            .foregroundStyle(JollyTheme.textMuted)
                    }
                    Spacer()
                    Text(msg.createdAt, style: .time)
                        .font(.system(size: 10.5))
                        .foregroundStyle(JollyTheme.textMuted)
                }

                MarkdownTextView(rawText: msg.content)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 12)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 16, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 16, style: .continuous)
                            .strokeBorder(isSpeakingThis ? JollyTheme.talking.opacity(0.35) : JollyTheme.border, lineWidth: 1)
                    )

                HStack(spacing: 14) {
                    Button {
                        controller.copyMessage(msg)
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: isCopied ? "checkmark" : "doc.on.doc")
                                .font(.system(size: 10.5, weight: .medium))
                            Text(isCopied ? "Copied" : "Copy")
                                .font(.system(size: 11, weight: .medium))
                        }
                        .foregroundStyle(isCopied ? JollyTheme.talking : JollyTheme.textMuted)
                    }

                    Button {
                        controller.speakMessage(msg)
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: isSpeakingThis ? "stop.fill" : "speaker.wave.2")
                                .font(.system(size: 10.5, weight: .medium))
                            Text(isSpeakingThis ? "Stop" : "Speak")
                                .font(.system(size: 11, weight: .medium))
                        }
                        .foregroundStyle(isSpeakingThis ? JollyTheme.talking : JollyTheme.textMuted)
                    }

                    Spacer()
                }
                .padding(.leading, 6)
            }
            .padding(.trailing, 26)
        }
    }

    private var thinkingBubble: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 6) {
                Circle()
                    .fill(JollyTheme.indigo)
                    .frame(width: 6, height: 6)
                Text("Jolly")
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundStyle(JollyTheme.textSecondary)
            }
            TypingDotsView()
                .padding(.horizontal, 14)
                .padding(.vertical, 12)
                .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 16, style: .continuous))
                .overlay(
                    RoundedRectangle(cornerRadius: 16, style: .continuous)
                        .strokeBorder(JollyTheme.border, lineWidth: 1)
                )
        }
    }

    private var chatVoiceStrip: some View {
        ObsidianCard(cornerRadius: 14, rim: controller.botState == .talking ? JollyTheme.talkingRim : JollyTheme.listeningRim) {
            VStack(spacing: 6) {
                HStack(spacing: 10) {
                    WaveformBarsView(
                        state: controller.botState,
                        micLevel: controller.micLevel,
                        barWidth: 2.2,
                        maxHeight: 16,
                        spacing: 3
                    )

                    Text(voiceSubtitleText)
                        .font(.system(size: 12.5))
                        .foregroundStyle(JollyTheme.textPrimary)
                        .lineLimit(1)
                        .frame(maxWidth: .infinity, alignment: .leading)

                    Button {
                        if controller.botState == .talking {
                            controller.interruptReply()
                        } else {
                            controller.cancelVoiceSession()
                        }
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundStyle(JollyTheme.textSecondary)
                            .frame(width: 26, height: 26)
                            .background(Color.white.opacity(0.06), in: Circle())
                    }
                }

                if controller.botState == .listening && controller.speechSilenceProgress > 0.04 {
                    GeometryReader { geo in
                        ZStack(alignment: .leading) {
                            Capsule().fill(Color.white.opacity(0.08))
                            Capsule()
                                .fill(JollyTheme.listening)
                                .frame(width: geo.size.width * min(1.0, controller.speechSilenceProgress))
                                .animation(.linear(duration: 0.08), value: controller.speechSilenceProgress)
                        }
                    }
                    .frame(height: 2)
                }
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 9)
        }
    }

    private var chatComposerBar: some View {
        let trimmedEmpty = controller.inputText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        return ObsidianCard(cornerRadius: 22, rim: composerFocused ? JollyTheme.listeningRim : JollyTheme.islandRim) {
            HStack(alignment: .bottom, spacing: 8) {
                TextField(
                    "",
                    text: $controller.inputText,
                    prompt: Text("Message Jolly…").foregroundStyle(JollyTheme.textMuted),
                    axis: .vertical
                )
                .font(.system(size: 15.5))
                .foregroundStyle(JollyTheme.textPrimary)
                .tint(JollyTheme.listening)
                .lineLimit(1...5)
                .focused($composerFocused)
                .padding(.vertical, 10)
                .padding(.leading, 14)

                // Voice mic right inside the composer
                Button {
                    composerFocused = false
                    controller.toggleVoiceSession(stayInCurrentMode: true)
                } label: {
                    Image(systemName: controller.isVoiceSessionActive ? "waveform" : "mic")
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(controller.isVoiceSessionActive ? JollyTheme.accentInk : JollyTheme.textSecondary)
                        .frame(width: 34, height: 34)
                        .background(
                            controller.isVoiceSessionActive
                                ? AnyShapeStyle(JollyTheme.cyanGradient)
                                : AnyShapeStyle(Color.white.opacity(0.06)),
                            in: Circle()
                        )
                }
                .accessibilityLabel("Hands-free voice input")

                // Crisp Send button
                Button {
                    controller.submitInput()
                } label: {
                    Image(systemName: "arrow.up")
                        .font(.system(size: 13.5, weight: .bold))
                        .foregroundStyle(trimmedEmpty ? JollyTheme.sendDisabledInk : JollyTheme.accentInk)
                        .frame(width: 34, height: 34)
                        .background(
                            trimmedEmpty ? AnyShapeStyle(JollyTheme.sendDisabledBg) : AnyShapeStyle(JollyTheme.accentGradient),
                            in: Circle()
                        )
                }
                .disabled(trimmedEmpty || controller.isTextThinking)
                .accessibilityLabel("Send message")
            }
            .padding(.trailing, 7)
            .padding(.vertical, 4)
        }
    }

    private func scrollToBottom(proxy: ScrollViewProxy, animated: Bool) {
        let target: AnyHashable = controller.isAnyThinking ? "thinking_indicator" : "chat_bottom"
        if animated {
            withAnimation(.easeOut(duration: 0.22)) {
                proxy.scrollTo(target, anchor: .bottom)
            }
        } else {
            proxy.scrollTo(target, anchor: .bottom)
        }
    }

    // MARK: - Inline Alert & Error Pill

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

    private func errorPill(_ text: String, showRetry: Bool) -> some View {
        HStack(spacing: 9) {
            Circle()
                .fill(JollyTheme.danger)
                .frame(width: 6, height: 6)
            Text(text)
                .font(.system(size: 12.5))
                .foregroundStyle(JollyTheme.textPrimary)
                .lineLimit(2)
            Spacer()
            if showRetry {
                Button("Retry") {
                    controller.retryLastFailedMessage()
                }
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundStyle(JollyTheme.listening)
            }
            Button {
                controller.errorBanner = nil
            } label: {
                Image(systemName: "xmark")
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundStyle(JollyTheme.textMuted)
            }
        }
        .padding(.horizontal, 13)
        .padding(.vertical, 9)
        .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .strokeBorder(JollyTheme.danger.opacity(0.32), lineWidth: 1)
        )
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
        case .listening:
            if controller.statusLabel == "Connecting…" { return "CONNECTING" }
            if controller.speechSilenceProgress > 0.25 { return "SENDING…" }
            return controller.isUserSpeaking ? "HEARING YOU" : "LISTENING"
        case .thinking: return "THINKING"
        case .talking: return "SPEAKING"
        }
    }

    private var voiceSubtitleText: String {
        if controller.botState == .listening {
            if !controller.lastTranscript.isEmpty {
                return controller.lastTranscript
            }
            if controller.statusLabel == "Connecting…" {
                return "Connecting to AURA…"
            }
            if controller.isUserSpeaking {
                return "Keep speaking — auto-sends when you pause"
            }
            return "Start speaking — I'll know when you're done"
        }
        if controller.botState == .standby {
            return "Say \"\(controller.config.wakeWord)\" or tap to talk"
        }
        if controller.botState == .talking {
            return "Tap to interrupt"
        }
        if controller.surfaceMode == .alert, let alert = controller.currentAlert {
            return alert.title
        }
        return controller.botState == .idle ? "Tap to talk — auto-sends on pause" : controller.statusLabel
    }

    private var voiceAccessibilityLabel: String {
        if controller.botState == .talking { return "Interrupt Jolly" }
        return controller.isVoiceSessionActive ? "Cancel voice session" : "Talk to Jolly"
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

/// Subtle animated 3-dot indicator rendered in the Chat thread while Jolly replies.
private struct TypingDotsView: View {
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        if reduceMotion {
            HStack(spacing: 5) {
                ForEach(0..<3, id: \.self) { _ in
                    Circle()
                        .fill(JollyTheme.textSecondary.opacity(0.65))
                        .frame(width: 6, height: 6)
                }
            }
        } else {
            TimelineView(.animation(minimumInterval: 1.0 / 20.0)) { context in
                let t = context.date.timeIntervalSinceReferenceDate
                HStack(spacing: 5) {
                    ForEach(0..<3, id: \.self) { i in
                        let wave = (sin(t * 5.2 - Double(i) * 0.85) + 1.0) * 0.5
                        Circle()
                            .fill(JollyTheme.textSecondary.opacity(0.32 + 0.62 * wave))
                            .frame(width: 6, height: 6)
                            .offset(y: -wave * 2.5)
                    }
                }
            }
        }
    }
}
