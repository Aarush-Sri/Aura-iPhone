import AudioToolbox
import Foundation
import SwiftUI
import UIKit

/// Central coordinator connecting wake word, realtime voice, chat REST API, live alerts,
/// sprite animation engine, notifications, and the Dynamic Island Live Activity.
@MainActor
final class AppController: ObservableObject {
    static let shared = AppController()

    @Published var config: AppConfig
    @Published var apiKey: String
    @Published var botState: BotState = .idle
    @Published var surfaceMode: IslandSurfaceMode = .compact
    @Published var statusLabel: String = "Ready"
    @Published var wakeStatusText: String = "Standby off"
    @Published var isWakeActive: Bool = false
    @Published var alertConnectionStatus: String = "Paused"
    @Published var alerts: [AlertRecord] = []
    @Published var currentAlert: AlertRecord?
    @Published var messages: [ChatMessage] = []
    @Published var lastReplyRaw: String = ""
    @Published var lastTranscript: String = ""
    @Published var micLevel: Double = 0
    @Published var errorBanner: String?
    @Published var isVoiceSessionActive: Bool = false
    @Published var copiedFeedback: Bool = false
    @Published var showSettingsSheet: Bool = false
    @Published var showAlertsSheet: Bool = false
    @Published var showHistorySheet: Bool = false
    @Published var inputText: String = ""
    @Published var serverHealthy: Bool?
    @Published var activeProviderSummary: String = ""
    @Published var liveActivityStatus: String = "Idle"

    let spriteEngine = SpriteEngine()
    let notifications = NotificationManager()

    private let configStore = ConfigStore()
    private let chatClient = AuraChatClient()
    private let voiceClient = AuraVoiceClient()
    private let audioEngine = PcmAudioEngine()
    private let wakeEngine = WakeWordEngine()
    private let alertClient = AuraAlertClient()
    private let liveActivity = LiveActivityManager()

    private var sessionId: String?
    private var streamingReply = ""
    private var voiceReplyDone = false
    private var hideOutputTask: Task<Void, Never>?
    private var idleSleepTask: Task<Void, Never>?

    private init() {
        let loaded = configStore.loadConfig()
        config = loaded
        apiKey = KeychainStore.loadApiKey()
        messages = configStore.loadHistory()
        sessionId = configStore.loadSessionId()
        bindCallbacks()
    }

    var activeAlertCount: Int {
        alerts.filter(\.isActive).count
    }

    var hasApiKey: Bool {
        !apiKey.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    func bootstrap() {
        notifications.configure()
        Task {
            _ = await notifications.requestPermission()
            await refreshHealthStatus()
        }
        startAlertsIfConfigured()
        if config.wakeWordEnabled && hasApiKey {
            Task { await enableStandby(requestPerms: true) }
        }
        scheduleIdleSleepTimer()
        syncLiveActivity()
    }

    func handleScenePhase(_ phase: ScenePhase) {
        switch phase {
        case .active:
            spriteEngine.resume()
            startAlertsIfConfigured()
            if config.wakeWordEnabled && isWakeActive && !isVoiceSessionActive {
                wakeEngine.resumeIfDesired()
            }
        case .background:
            spriteEngine.pause()
            if !config.keepAliveInBackground {
                wakeEngine.pauseForActiveTurn()
            }
            syncLiveActivity()
        default:
            break
        }
    }

    // MARK: - Settings & Health

    func saveSettings(newConfig: AppConfig, newApiKey: String) {
        config = newConfig
        apiKey = newApiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        configStore.saveConfig(config)
        KeychainStore.saveApiKey(apiKey)
        wakeEngine.updateWakeWord(config.wakeWord)

        startAlertsIfConfigured()
        if config.wakeWordEnabled {
            if !isWakeActive && !isVoiceSessionActive {
                Task { await enableStandby(requestPerms: true) }
            }
        } else {
            disableStandby()
        }

        Task { await refreshHealthStatus() }
        scheduleIdleSleepTimer()
        syncLiveActivity()
    }

    func refreshHealthStatus() async {
        let healthy = await chatClient.checkHealth(config: config)
        serverHealthy = healthy
        guard healthy, hasApiKey else {
            if !healthy { activeProviderSummary = "Unreachable" }
            return
        }
        do {
            let status = try await chatClient.fetchStatus(config: config, apiKey: apiKey)
            if let first = status.providers.first(where: { $0.configured && $0.healthy }) {
                activeProviderSummary = first.model.map { "\(first.name) · \($0)" } ?? first.name
            } else {
                activeProviderSummary = status.status.capitalized
            }
        } catch {
            activeProviderSummary = "Auth error"
        }
    }

    // MARK: - Wake Word Standby

    func toggleStandby() {
        haptic(.medium)
        if isWakeActive || wakeEngine.isStandbyDesired {
            disableStandby()
        } else {
            Task { await enableStandby(requestPerms: true) }
        }
    }

    func enableStandby(requestPerms: Bool) async {
        if requestPerms {
            let perms = await WakeWordEngine.requestPermissions()
            guard perms.mic, perms.speech else {
                errorBanner = !perms.mic
                    ? "Allow Microphone access in iOS Settings to enable wake word."
                    : "Allow Speech Recognition in iOS Settings to enable wake word."
                isWakeActive = false
                wakeStatusText = "Permission required"
                syncLiveActivity()
                return
            }
        }
        errorBanner = nil
        config.wakeWordEnabled = true
        configStore.saveConfig(config)
        wakeEngine.start(wakeWord: config.wakeWord)
        if !isVoiceSessionActive {
            botState = .standby
            statusLabel = "Standby · \"\(config.wakeWord)\""
            spriteEngine.play("idle", fallback: "idle")
        }
        syncLiveActivity()
    }

    func disableStandby() {
        config.wakeWordEnabled = false
        configStore.saveConfig(config)
        wakeEngine.stop()
        isWakeActive = false
        if !isVoiceSessionActive && botState == .standby {
            botState = .idle
            statusLabel = "Ready"
        }
        syncLiveActivity()
    }

    // MARK: - Realtime Voice Session

    func toggleVoiceSession() {
        haptic(.medium)
        if isVoiceSessionActive {
            stopVoiceSession(commitIfListening: botState == .listening)
        } else {
            startVoiceSession(initialCommand: nil)
        }
    }

    func startVoiceSession(initialCommand: String? = nil) {
        guard hasApiKey else {
            errorBanner = "Add your AURA API key in Settings first."
            showSettingsSheet = true
            return
        }

        // If the wake word already captured a trailing command (e.g. "Hey Jolly, what's the weather?"),
        // send it directly through chat so it's instant and reliable!
        if let trailing = initialCommand?.trimmingCharacters(in: .whitespacesAndNewlines),
           trailing.count >= 2,
           config.autoSendAfterWake {
            Task { await sendTextMessage(trailing, speakReply: true) }
            return
        }

        cancelTimers()
        notifications.stopSpeaking()
        let hadWakeActive = wakeEngine.isListening
        wakeEngine.pauseForActiveTurn()
        audioEngine.flushPlayback()
        streamingReply = ""
        voiceReplyDone = false
        lastTranscript = ""
        errorBanner = nil
        isVoiceSessionActive = true
        botState = .listening
        surfaceMode = .listening
        statusLabel = "Connecting…"
        spriteEngine.play("listening", fallback: "idle")
        syncLiveActivity()

        Task { @MainActor [weak self] in
            guard let self else { return }
            let granted = await PcmAudioEngine.requestMicPermission()
            guard self.isVoiceSessionActive else { return }
            guard granted else {
                self.failVoiceSession("Allow Microphone access in iOS Settings > Jolly.")
                return
            }
            if hadWakeActive {
                // Give iOS a brief window to release the wake-word audio session cleanly.
                try? await Task.sleep(nanoseconds: 160_000_000)
                guard self.isVoiceSessionActive else { return }
            }
            do {
                try self.voiceClient.connect(config: self.config, apiKey: self.apiKey)
            } catch {
                self.failVoiceSession(error.localizedDescription)
            }
        }
    }

    func stopVoiceSession(commitIfListening: Bool = false) {
        if commitIfListening && voiceClient.isReady {
            voiceClient.sendCommit()
            audioEngine.stopMicCapture()
            botState = .thinking
            surfaceMode = .thinking
            statusLabel = "Thinking…"
            spriteEngine.play("thinking", fallback: "idle")
            syncLiveActivity()
            return
        }

        isVoiceSessionActive = false
        audioEngine.stopAll()
        voiceClient.disconnect()
        botState = wakeEngine.isStandbyDesired ? .standby : .idle
        statusLabel = wakeEngine.isStandbyDesired ? "Standby · \"\(config.wakeWord)\"" : "Ready"
        if surfaceMode == .listening || surfaceMode == .thinking || surfaceMode == .talking {
            surfaceMode = lastReplyRaw.isEmpty ? .compact : .output
        }
        spriteEngine.play("idle", fallback: "idle")
        if wakeEngine.isStandbyDesired {
            wakeEngine.resumeIfDesired()
        }
        scheduleIdleSleepTimer()
        syncLiveActivity()
    }

    func interruptReply() {
        haptic(.light)
        notifications.stopSpeaking()
        audioEngine.flushPlayback()
        if voiceClient.isConnected {
            voiceClient.sendInterrupt()
        }
        botState = .idle
        if wakeEngine.isStandbyDesired {
            botState = .standby
            wakeEngine.resumeIfDesired()
        }
        statusLabel = wakeEngine.isStandbyDesired ? "Standby · \"\(config.wakeWord)\"" : "Ready"
        syncLiveActivity()
    }

    // MARK: - Text Chat Command

    func submitInput() {
        let text = inputText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return }
        inputText = ""
        Task { await sendTextMessage(text, speakReply: false) }
    }

    func sendTextMessage(_ text: String, speakReply: Bool = false) async {
        let cleaned = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !cleaned.isEmpty else { return }
        guard hasApiKey else {
            errorBanner = "Add your AURA API key in Settings first."
            showSettingsSheet = true
            return
        }

        cancelTimers()
        errorBanner = nil
        notifications.stopSpeaking()
        audioEngine.flushPlayback()
        if isVoiceSessionActive {
            stopVoiceSession(commitIfListening: false)
        }
        if wakeEngine.isStandbyDesired && speakReply {
            wakeEngine.pauseForActiveTurn()
        }

        appendMessage(ChatMessage(role: .user, content: cleaned, source: "ios"))
        botState = .thinking
        surfaceMode = .thinking
        statusLabel = "Thinking…"
        spriteEngine.play("thinking", fallback: "idle")
        syncLiveActivity()

        do {
            let response = try await chatClient.sendMessage(
                config: config,
                apiKey: apiKey,
                sessionId: sessionId,
                userMessage: cleaned
            )
            if let sid = response.sessionId, !sid.isEmpty {
                sessionId = sid
                configStore.saveSessionId(sid)
            }

            let parsed = DirectiveParser.parse(response.reply, knownAnimations: spriteEngine.knownAnimations)
            lastReplyRaw = response.reply
            appendMessage(ChatMessage(role: .assistant, content: response.reply, source: "aura"))

            botState = speakReply ? .talking : .idle
            surfaceMode = .output
            statusLabel = speakReply ? "Speaking" : "Jolly"
            spriteEngine.play(parsed.animation, fallback: "idle")
            haptic(.light)

            if speakReply {
                notifications.speakText(parsed.spokenText)
                let approxSec = max(2.2, min(14.0, Double(parsed.spokenText.count) / 14.0))
                try? await Task.sleep(nanoseconds: UInt64(approxSec * 1_000_000_000))
                if botState == .talking && !isVoiceSessionActive {
                    botState = wakeEngine.isStandbyDesired ? .standby : .idle
                    statusLabel = wakeEngine.isStandbyDesired ? "Standby · \"\(config.wakeWord)\"" : "Ready"
                    if wakeEngine.isStandbyDesired {
                        wakeEngine.resumeIfDesired()
                    }
                }
            }

            scheduleIdleSleepTimer()
            syncLiveActivity()
        } catch {
            errorBanner = error.localizedDescription
            botState = wakeEngine.isStandbyDesired ? .standby : .idle
            surfaceMode = .compact
            statusLabel = "Error"
            spriteEngine.play("annoyed", fallback: "idle")
            syncLiveActivity()
        }
    }

    func fetchServerMemory() async -> [AuraMemoryEntry] {
        guard hasApiKey else { return [] }
        do {
            return try await chatClient.fetchMemory(config: config, apiKey: apiKey, sessionId: nil, limit: 80).entries
        } catch {
            errorBanner = error.localizedDescription
            return []
        }
    }

    func clearConversation() {
        haptic(.light)
        messages.removeAll()
        sessionId = nil
        lastReplyRaw = ""
        lastTranscript = ""
        configStore.saveHistory([], maxCount: config.maxHistoryMessages)
        configStore.saveSessionId(nil)
        surfaceMode = .compact
        statusLabel = wakeEngine.isStandbyDesired ? "Standby · \"\(config.wakeWord)\"" : "Cleared"
        spriteEngine.play("happy", fallback: "idle")
        scheduleIdleSleepTimer()
    }

    func copyLastReply() {
        guard !lastReplyRaw.isEmpty else { return }
        UIPasteboard.general.string = DirectiveParser.formatForClipboard(lastReplyRaw)
        copiedFeedback = true
        haptic(.light)
        Task {
            try? await Task.sleep(nanoseconds: 1_500_000_000)
            copiedFeedback = false
        }
    }

    // MARK: - Alerts

    func startAlertsIfConfigured() {
        alertClient.start(config: config, apiKey: apiKey)
    }

    func sendTestAlert() async {
        guard hasApiKey else {
            errorBanner = "Add your AURA API key in Settings first."
            return
        }
        do {
            _ = try await alertClient.sendTestAlert(config: config, apiKey: apiKey)
            haptic(.light)
        } catch {
            errorBanner = error.localizedDescription
        }
    }

    func acknowledgeAlert(_ alertId: String) async {
        guard hasApiKey else { return }
        do {
            let updated = try await alertClient.acknowledge(config: config, apiKey: apiKey, alertId: alertId)
            handleAlertUpdatedLocally(updated)
        } catch {
            errorBanner = error.localizedDescription
        }
    }

    func snoozeAlert(_ alertId: String, minutes: Int = 30) async {
        guard hasApiKey else { return }
        do {
            let updated = try await alertClient.snooze(config: config, apiKey: apiKey, alertId: alertId, minutes: minutes)
            handleAlertUpdatedLocally(updated)
        } catch {
            errorBanner = error.localizedDescription
        }
    }

    func dismissAlert(_ alertId: String) async {
        guard hasApiKey else { return }
        do {
            let updated = try await alertClient.dismiss(config: config, apiKey: apiKey, alertId: alertId)
            handleAlertUpdatedLocally(updated)
        } catch {
            errorBanner = error.localizedDescription
        }
    }

    func approveAlertAction(_ alertId: String, actionIndex: Int) async -> String? {
        guard hasApiKey else { return "Missing API key" }
        do {
            let res = try await alertClient.approveAction(config: config, apiKey: apiKey, alertId: alertId, actionIndex: actionIndex)
            handleAlertUpdatedLocally(res.alert)
            return res.action.success ? "Executed \(res.action.skill)" : (res.action.error ?? "Action failed")
        } catch {
            return error.localizedDescription
        }
    }

    // MARK: - Private Wiring

    private func bindCallbacks() {
        // Wake word
        wakeEngine.onWakeDetected = { [weak self] trailing in
            guard let self else { return }
            AudioServicesPlaySystemSound(1113)
            self.haptic(.heavy)
            self.spriteEngine.play("surprised", fallback: "listening")
            self.startVoiceSession(initialCommand: trailing)
        }
        wakeEngine.onStatusChanged = { [weak self] active, label in
            self?.isWakeActive = active
            self?.wakeStatusText = label
            self?.syncLiveActivity()
        }
        wakeEngine.onError = { [weak self] msg in
            self?.errorBanner = msg
        }

        // Voice WebSocket
        voiceClient.onReady = { [weak self] in
            guard let self, self.isVoiceSessionActive else { return }
            do {
                try self.audioEngine.startMicCapture()
                self.botState = .listening
                self.surfaceMode = .listening
                self.statusLabel = "Listening…"
                self.spriteEngine.play("listening", fallback: "idle")
                self.syncLiveActivity()
            } catch {
                self.failVoiceSession("Microphone error: \(error.localizedDescription)")
            }
        }
        voiceClient.onAudioChunk = { [weak self] data in
            guard let self else { return }
            if self.botState != .talking {
                self.botState = .talking
                self.surfaceMode = .talking
                self.statusLabel = "Speaking…"
                self.spriteEngine.play("talking", fallback: "idle")
                self.syncLiveActivity()
            }
            self.audioEngine.enqueuePcm24k(data)
        }
        voiceClient.onTranscriptPartial = { [weak self] text in
            guard let self else { return }
            self.lastTranscript = text
            self.statusLabel = text.isEmpty ? "Listening…" : text
        }
        voiceClient.onTranscriptFinal = { [weak self] text in
            guard let self else { return }
            if !text.isEmpty {
                self.lastTranscript = text
                self.appendMessage(ChatMessage(role: .user, content: text, source: "ios-voice"))
            }
            self.botState = .thinking
            self.surfaceMode = .thinking
            self.statusLabel = "Thinking…"
            self.spriteEngine.play("thinking", fallback: "idle")
            self.syncLiveActivity()
        }
        voiceClient.onTextDelta = { [weak self] delta in
            guard let self else { return }
            self.streamingReply += delta
            self.lastReplyRaw = self.streamingReply
            if self.surfaceMode != .talking {
                self.surfaceMode = .output
            }
        }
        voiceClient.onToolCallStarted = { [weak self] tool in
            self?.statusLabel = tool.isEmpty ? "Running tool…" : "Running \(tool)…"
        }
        voiceClient.onReplyDone = { [weak self] finalText in
            guard let self else { return }
            self.voiceReplyDone = true
            let text = finalText.isEmpty ? self.streamingReply : finalText
            if !text.isEmpty {
                self.lastReplyRaw = text
                self.appendMessage(ChatMessage(role: .assistant, content: text, source: "aura-voice"))
                let parsed = DirectiveParser.parse(text, knownAnimations: self.spriteEngine.knownAnimations)
                self.spriteEngine.play(parsed.animation, fallback: "idle")
            }
            self.audioEngine.markPlaybackStreamComplete()
            if !self.audioEngine.isPlaying {
                self.finishVoiceTurn()
            }
        }
        voiceClient.onInterrupted = { [weak self] in
            self?.audioEngine.flushPlayback()
            self?.statusLabel = "Interrupted"
        }
        voiceClient.onError = { [weak self] msg in
            self?.failVoiceSession(msg)
        }
        voiceClient.onDisconnected = { [weak self] in
            guard let self, self.isVoiceSessionActive else { return }
            self.stopVoiceSession(commitIfListening: false)
        }

        // Audio I/O
        audioEngine.onMicChunk = { [weak self] chunk in
            self?.voiceClient.sendAudioChunk(chunk)
        }
        audioEngine.onMicLevel = { [weak self] level in
            self?.micLevel = level
        }
        audioEngine.onPlaybackIdle = { [weak self] in
            guard let self else { return }
            if self.isVoiceSessionActive && self.voiceReplyDone {
                self.finishVoiceTurn()
            }
        }

        // Alerts
        alertClient.onAlertsChanged = { [weak self] list in
            self?.alerts = list
            self?.syncLiveActivity()
        }
        alertClient.onConnectionStatusChanged = { [weak self] status in
            self?.alertConnectionStatus = status
        }
        alertClient.onLiveAlert = { [weak self] alert in
            guard let self else { return }
            self.currentAlert = alert
            if !self.isVoiceSessionActive {
                self.surfaceMode = .alert
                self.spriteEngine.play(alert.isHighPriority ? "surprised" : "happy", fallback: "idle")
            }
            self.notifications.presentLocalAlert(alert, speak: self.config.speakAlerts)
            self.haptic(alert.isUrgent ? .heavy : .medium)
            self.syncLiveActivity()
        }

        // Notification banner action buttons
        notifications.onAction = { [weak self] actionId, alertId in
            guard let self else { return }
            Task { @MainActor in
                switch actionId {
                case NotificationManager.ackActionId:
                    await self.acknowledgeAlert(alertId)
                case NotificationManager.snoozeActionId:
                    await self.snoozeAlert(alertId, minutes: 30)
                case NotificationManager.dismissActionId:
                    await self.dismissAlert(alertId)
                default:
                    self.showAlertsSheet = true
                }
            }
        }
    }

    private func finishVoiceTurn() {
        isVoiceSessionActive = false
        audioEngine.stopAll()
        voiceClient.disconnect()
        botState = wakeEngine.isStandbyDesired ? .standby : .idle
        surfaceMode = lastReplyRaw.isEmpty ? .compact : .output
        statusLabel = wakeEngine.isStandbyDesired ? "Standby · \"\(config.wakeWord)\"" : "Ready"
        if wakeEngine.isStandbyDesired {
            wakeEngine.resumeIfDesired()
        }
        scheduleIdleSleepTimer()
        syncLiveActivity()
    }

    private func failVoiceSession(_ message: String) {
        errorBanner = message
        isVoiceSessionActive = false
        audioEngine.stopAll()
        voiceClient.disconnect()
        botState = wakeEngine.isStandbyDesired ? .standby : .idle
        surfaceMode = .compact
        statusLabel = "Voice error"
        spriteEngine.play("annoyed", fallback: "idle")
        if wakeEngine.isStandbyDesired {
            wakeEngine.resumeIfDesired()
        }
        syncLiveActivity()
    }

    private func handleAlertUpdatedLocally(_ updated: AlertRecord) {
        if currentAlert?.alertId == updated.alertId && !updated.isActive {
            currentAlert = nil
            if surfaceMode == .alert {
                surfaceMode = .compact
            }
        }
        syncLiveActivity()
    }

    private func appendMessage(_ msg: ChatMessage) {
        messages.append(msg)
        configStore.saveHistory(messages, maxCount: config.maxHistoryMessages)
    }

    private func cancelTimers() {
        hideOutputTask?.cancel()
        hideOutputTask = nil
        idleSleepTask?.cancel()
        idleSleepTask = nil
    }

    private func scheduleIdleSleepTimer() {
        idleSleepTask?.cancel()
        guard config.idleSleepSeconds > 0 else { return }
        let seconds = UInt64(config.idleSleepSeconds)
        idleSleepTask = Task { [weak self] in
            try? await Task.sleep(nanoseconds: seconds * 1_000_000_000)
            guard let self, !Task.isCancelled else { return }
            if !self.isVoiceSessionActive && (self.botState == .idle || self.botState == .standby) {
                self.spriteEngine.play("sleepy", fallback: "sleepy")
            }
        }
    }

    private func syncLiveActivity() {
        let mode: String
        switch botState {
        case .listening: mode = "listening"
        case .thinking: mode = "thinking"
        case .talking: mode = "talking"
        case .standby: mode = currentAlert != nil ? "alert" : "standby"
        case .idle: mode = currentAlert != nil ? "alert" : "paused"
        }
        // Keep the Dynamic Island Live Activity running whenever enabled by the user
        // so status is immediately visible across Standby, Voice, Alerts, and Ready states.
        liveActivity.sync(
            enabled: config.liveActivityEnabled,
            mode: mode,
            statusText: botState.label,
            detailText: currentAlert?.title ?? (isWakeActive ? "Say \"\(config.wakeWord)\"" : statusLabel),
            alertCount: activeAlertCount,
            wakeWord: config.wakeWord
        )
        liveActivityStatus = liveActivity.lastStatus
    }

    private func haptic(_ style: UIImpactFeedbackGenerator.FeedbackStyle) {
        guard config.hapticFeedback else { return }
        UIImpactFeedbackGenerator(style: style).impactOccurred()
    }
}
