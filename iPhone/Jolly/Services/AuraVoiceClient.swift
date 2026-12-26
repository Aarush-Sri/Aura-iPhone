import Foundation

/// Realtime voice WebSocket client matching desktop `AuraVoiceClient.cs` (`/v1/voice/ws`).
/// Sends 16kHz mono 16-bit PCM binary chunks sequentially via a bounded FIFO queue
/// (preventing concurrent send storms over WAN/Cloudflare Tunnel) and keeps the socket
/// alive with periodic pings.
final class AuraVoiceClient: @unchecked Sendable {
    var onReady: (() -> Void)?
    var onAudioChunk: ((Data) -> Void)?
    var onTranscriptPartial: ((String) -> Void)?
    var onTranscriptFinal: ((String) -> Void)?
    var onTextDelta: ((String) -> Void)?
    var onToolCallStarted: ((String) -> Void)?
    var onReplyDone: ((String) -> Void)?
    var onInterrupted: (() -> Void)?
    var onError: ((String) -> Void)?
    var onDisconnected: (() -> Void)?

    private let stateLock = NSLock()
    private let sendQueue = DispatchQueue(label: "com.jolly.voice.send", qos: .userInteractive)
    private var pendingMessages: [URLSessionWebSocketTask.Message] = []
    private var isSending = false
    private let maxQueuedAudioFrames = 40 // ~2.4s cap @ 60ms chunks

    private var session: URLSession?
    private var task: URLSessionWebSocketTask?
    private var receiveTask: Task<Void, Never>?
    private var pingTask: Task<Void, Never>?
    private var _isConnected = false
    private var _isReady = false

    var isConnected: Bool {
        stateLock.lock()
        defer { stateLock.unlock() }
        return _isConnected
    }

    var isReady: Bool {
        stateLock.lock()
        defer { stateLock.unlock() }
        return _isConnected && _isReady
    }

    func connect(config: AppConfig, apiKey: String) throws {
        disconnect()
        let token = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !token.isEmpty else { throw AuraClientError.missingApiKey }
        guard let url = config.wsUrl(path: "/v1/voice/ws", token: token) else {
            throw AuraClientError.invalidUrl
        }

        let cfg = URLSessionConfiguration.default
        cfg.timeoutIntervalForRequest = 15
        cfg.networkServiceType = .voice
        cfg.allowsExpensiveNetworkAccess = true
        cfg.waitsForConnectivity = false

        let urlSession = URLSession(configuration: cfg)
        var req = URLRequest(url: url)
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")

        let wsTask = urlSession.webSocketTask(with: req)
        stateLock.lock()
        session = urlSession
        task = wsTask
        _isConnected = true
        _isReady = false
        stateLock.unlock()

        wsTask.resume()

        receiveTask = Task { [weak self, weak wsTask] in
            guard let self, let wsTask else { return }
            await self.receiveLoop(wsTask)
        }

        pingTask = Task { [weak self, weak wsTask] in
            while !Task.isCancelled {
                try? await Task.sleep(nanoseconds: 15_000_000_000)
                guard !Task.isCancelled, let self, let wsTask, self.isCurrentTask(wsTask) else { return }
                wsTask.sendPing { _ in }
            }
        }
    }

    func sendAudioChunk(_ pcmData: Data) {
        guard isReady, !pcmData.isEmpty else { return }
        enqueueMessage(.data(pcmData), isControl: false)
    }

    func sendCommit() {
        sendControl(["type": "commit"])
    }

    func sendInterrupt() {
        sendControl(["type": "interrupt"])
    }

    private func sendControl(_ dict: [String: Any]) {
        guard isConnected,
              let data = try? JSONSerialization.data(withJSONObject: dict),
              let str = String(data: data, encoding: .utf8) else {
            return
        }
        enqueueMessage(.string(str), isControl: true)
    }

    private func enqueueMessage(_ message: URLSessionWebSocketTask.Message, isControl: Bool) {
        sendQueue.async { [weak self] in
            guard let self else { return }
            guard self.activeTask() != nil else { return }

            if isControl {
                // Control frames (commit / interrupt) go straight to the front behind any in-flight frame.
                self.pendingMessages.insert(message, at: 0)
            } else {
                // Bound queued audio frames so a transient Cloudflare stall never causes runaway latency/memory.
                if self.pendingMessages.count >= self.maxQueuedAudioFrames {
                    if let firstDataIdx = self.pendingMessages.firstIndex(where: {
                        if case .data = $0 { return true }
                        return false
                    }) {
                        self.pendingMessages.remove(at: firstDataIdx)
                    }
                }
                self.pendingMessages.append(message)
            }
            self.pumpSendQueue()
        }
    }

    private func pumpSendQueue() {
        guard !isSending, !pendingMessages.isEmpty else { return }
        guard let wsTask = activeTask() else {
            pendingMessages.removeAll()
            return
        }

        let next = pendingMessages.removeFirst()
        isSending = true
        wsTask.send(next) { [weak self] sendError in
            guard let self else { return }
            if let sendError, self.isCurrentTask(wsTask) {
                let msg = sendError.localizedDescription
                Task { @MainActor [weak self] in
                    self?.onError?("Voice send error: \(msg)")
                }
            }
            self.sendQueue.async {
                self.isSending = false
                self.pumpSendQueue()
            }
        }
    }

    func disconnect() {
        receiveTask?.cancel()
        receiveTask = nil
        pingTask?.cancel()
        pingTask = nil

        stateLock.lock()
        _isReady = false
        _isConnected = false
        let wsTask = task
        let urlSession = session
        task = nil
        session = nil
        stateLock.unlock()

        sendQueue.async { [weak self] in
            self?.pendingMessages.removeAll()
            self?.isSending = false
        }

        if let wsTask {
            wsTask.cancel(with: .normalClosure, reason: "client_stop".data(using: .utf8))
        }
        urlSession?.invalidateAndCancel()
    }

    private func activeTask() -> URLSessionWebSocketTask? {
        stateLock.lock()
        defer { stateLock.unlock() }
        return _isConnected ? task : nil
    }

    private func isCurrentTask(_ wsTask: URLSessionWebSocketTask) -> Bool {
        stateLock.lock()
        defer { stateLock.unlock() }
        return _isConnected && task === wsTask
    }

    private func clearTaskIfCurrent(_ wsTask: URLSessionWebSocketTask) -> Bool {
        stateLock.lock()
        defer { stateLock.unlock() }
        if task === wsTask {
            _isConnected = false
            _isReady = false
            task = nil
            return true
        }
        return false
    }

    private func receiveLoop(_ wsTask: URLSessionWebSocketTask) async {
        defer {
            if clearTaskIfCurrent(wsTask) {
                Task { @MainActor [weak self] in
                    self?.onDisconnected?()
                }
            }
        }

        while !Task.isCancelled && isCurrentTask(wsTask) {
            do {
                let message = try await wsTask.receive()
                switch message {
                case .data(let data):
                    if !data.isEmpty {
                        await MainActor.run { [weak self] in
                            self?.onAudioChunk?(data)
                        }
                    }
                case .string(let text):
                    let event = AuraVoiceEvent.parse(json: text)
                    await MainActor.run { [weak self] in
                        self?.dispatch(event)
                    }
                @unknown default:
                    break
                }
            } catch {
                if !Task.isCancelled && isCurrentTask(wsTask) {
                    let msg = error.localizedDescription
                    await MainActor.run { [weak self] in
                        self?.onError?("Voice stream error: \(msg)")
                    }
                }
                return
            }
        }
    }

    private func dispatch(_ ev: AuraVoiceEvent) {
        switch ev.type {
        case "ready":
            stateLock.lock()
            _isReady = true
            stateLock.unlock()
            onReady?()
        case "transcript_partial":
            onTranscriptPartial?(ev.text)
        case "transcript_final":
            onTranscriptFinal?(ev.text)
        case "text_delta":
            onTextDelta?(ev.text)
        case "tool_call":
            onToolCallStarted?(ev.toolName.isEmpty ? ev.text : ev.toolName)
        case "reply_done":
            onReplyDone?(ev.text)
        case "interrupted":
            onInterrupted?()
        case "error":
            onError?(ev.error.isEmpty ? "Voice API error." : ev.error)
        default:
            break
        }
    }
}
