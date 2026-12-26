import Foundation

/// Realtime voice WebSocket client matching desktop `AuraVoiceClient.cs` (`/v1/voice/ws`).
/// Sends 16kHz mono 16-bit PCM binary chunks; receives 24kHz mono 16-bit PCM binary chunks + JSON events.
final class AuraVoiceClient {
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

    private var session: URLSession?
    private var task: URLSessionWebSocketTask?
    private var receiveTask: Task<Void, Never>?
    private(set) var isConnected = false
    private(set) var isReady = false

    func connect(config: AppConfig, apiKey: String) throws {
        disconnect()
        let token = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !token.isEmpty else { throw AuraClientError.missingApiKey }
        guard let url = config.wsUrl(path: "/v1/voice/ws", token: token) else {
            throw AuraClientError.invalidUrl
        }

        let cfg = URLSessionConfiguration.default
        cfg.timeoutIntervalForRequest = 15
        let urlSession = URLSession(configuration: cfg)
        var req = URLRequest(url: url)
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")

        let wsTask = urlSession.webSocketTask(with: req)
        session = urlSession
        task = wsTask
        isConnected = true
        isReady = false
        wsTask.resume()

        receiveTask = Task { [weak self, weak wsTask] in
            guard let self, let wsTask else { return }
            await self.receiveLoop(wsTask)
        }
    }

    func sendAudioChunk(_ pcmData: Data) {
        guard isReady, isConnected, !pcmData.isEmpty, let task else { return }
        task.send(.data(pcmData)) { _ in }
    }

    func sendCommit() {
        sendControl(["type": "commit"])
    }

    func sendInterrupt() {
        sendControl(["type": "interrupt"])
    }

    private func sendControl(_ dict: [String: Any]) {
        guard let task, isConnected,
              let data = try? JSONSerialization.data(withJSONObject: dict),
              let str = String(data: data, encoding: .utf8) else {
            return
        }
        task.send(.string(str)) { _ in }
    }

    func disconnect() {
        receiveTask?.cancel()
        receiveTask = nil
        isReady = false
        isConnected = false

        if let task {
            task.cancel(with: .normalClosure, reason: "client_stop".data(using: .utf8))
        }
        task = nil
        session?.invalidateAndCancel()
        session = nil
    }

    private func receiveLoop(_ wsTask: URLSessionWebSocketTask) async {
        defer {
            if self.task === wsTask {
                self.isConnected = false
                self.isReady = false
                self.task = nil
                DispatchQueue.main.async { [weak self] in
                    self?.onDisconnected?()
                }
            }
        }

        while !Task.isCancelled && isConnected {
            do {
                let message = try await wsTask.receive()
                switch message {
                case .data(let data):
                    if !data.isEmpty {
                        DispatchQueue.main.async { [weak self] in
                            self?.onAudioChunk?(data)
                        }
                    }
                case .string(let text):
                    let event = AuraVoiceEvent.parse(json: text)
                    DispatchQueue.main.async { [weak self] in
                        self?.dispatch(event)
                    }
                @unknown default:
                    break
                }
            } catch {
                if !Task.isCancelled && isConnected {
                    let msg = error.localizedDescription
                    DispatchQueue.main.async { [weak self] in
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
            isReady = true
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
