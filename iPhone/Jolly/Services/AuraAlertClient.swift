import Foundation

/// Live alert stream + REST actions client matching `ALERT_SPEC.md` and desktop `AuraAlertClient.cs`.
final class AuraAlertClient {
    var onLiveAlert: ((AlertRecord) -> Void)?
    var onReplayedAlert: ((AlertRecord) -> Void)?
    var onAlertsChanged: (([AlertRecord]) -> Void)?
    var onConnectionStatusChanged: ((String) -> Void)?

    private static let backoffSeconds: [TimeInterval] = [1, 2, 4, 8, 16, 30]
    private let session: URLSession
    private var streamTask: Task<Void, Never>?
    private var pollTask: Task<Void, Never>?
    private var activeWs: URLSessionWebSocketTask?
    private var wsSession: URLSession?
    private var alertsById: [String: AlertRecord] = [:]
    private var alertOrder: [String] = []
    private let lock = NSLock()
    private var initialSyncDone = false

    private(set) var connectionStatus = "Paused"

    init() {
        let cfg = URLSessionConfiguration.default
        cfg.timeoutIntervalForRequest = 20
        self.session = URLSession(configuration: cfg)
    }

    deinit {
        stop()
    }

    func start(config: AppConfig, apiKey: String) {
        stop()
        guard config.alertsEnabled else {
            updateStatus("Paused")
            return
        }
        let token = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !token.isEmpty else {
            updateStatus("Missing API key")
            return
        }

        initialSyncDone = false
        streamTask = Task { [weak self] in
            await self?.runStreamLoop(config: config, token: token)
        }
        pollTask = Task { [weak self] in
            await self?.runPollLoop(config: config, token: token)
        }
    }

    func stop() {
        streamTask?.cancel()
        streamTask = nil
        pollTask?.cancel()
        pollTask = nil
        activeWs?.cancel(with: .normalClosure, reason: nil)
        activeWs = nil
        wsSession?.invalidateAndCancel()
        wsSession = nil
        updateStatus("Paused")
    }

    func currentAlerts() -> [AlertRecord] {
        lock.lock()
        defer { lock.unlock() }
        return alertOrder.compactMap { alertsById[$0] }
    }

    func activeAlertCount() -> Int {
        lock.lock()
        defer { lock.unlock() }
        return alertOrder.compactMap { alertsById[$0] }.filter(\.isActive).count
    }

    // MARK: - REST Actions

    func fetchAlerts(config: AppConfig, apiKey: String, limit: Int = 50) async throws -> [AlertRecord] {
        guard let url = config.alertsUrl(limit: limit) else { throw AuraClientError.invalidUrl }
        let token = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !token.isEmpty else { throw AuraClientError.missingApiKey }

        var req = URLRequest(url: url)
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        let (data, resp) = try await session.data(for: req)
        try validate(resp: resp, data: data)
        let decoded = try JSONDecoder().decode(AlertListResponse.self, from: data)
        for alert in decoded.alerts.reversed() {
            upsert(alert, emitLive: false, isReplay: true)
        }
        notifyAlertsChanged()
        return currentAlerts()
    }

    func sendTestAlert(config: AppConfig, apiKey: String, title: String = "iPhone Test", body: String = "Connected to AURA successfully", priority: String = "high") async throws -> AlertRecord {
        let record: AlertRecord = try await postJson(
            config: config,
            apiKey: apiKey,
            path: "/v1/alerts/test",
            body: ["title": title, "body": body, "priority": priority]
        )
        upsert(record, emitLive: true, isReplay: false)
        return record
    }

    func acknowledge(config: AppConfig, apiKey: String, alertId: String) async throws -> AlertRecord {
        let record: AlertRecord = try await postJson(config: config, apiKey: apiKey, path: "/v1/alerts/\(alertId)/ack", body: nil)
        upsert(record, emitLive: false, isReplay: true)
        notifyAlertsChanged()
        return record
    }

    func dismiss(config: AppConfig, apiKey: String, alertId: String) async throws -> AlertRecord {
        let record: AlertRecord = try await postJson(config: config, apiKey: apiKey, path: "/v1/alerts/\(alertId)/dismiss", body: nil)
        upsert(record, emitLive: false, isReplay: true)
        notifyAlertsChanged()
        return record
    }

    func snooze(config: AppConfig, apiKey: String, alertId: String, minutes: Int = 30) async throws -> AlertRecord {
        let clamped = min(max(minutes, 1), 10080)
        let record: AlertRecord = try await postJson(config: config, apiKey: apiKey, path: "/v1/alerts/\(alertId)/snooze", body: ["minutes": clamped])
        upsert(record, emitLive: false, isReplay: true)
        notifyAlertsChanged()
        return record
    }

    func approveAction(config: AppConfig, apiKey: String, alertId: String, actionIndex: Int) async throws -> AlertApproveResponse {
        let res: AlertApproveResponse = try await postJson(
            config: config,
            apiKey: apiKey,
            path: "/v1/alerts/\(alertId)/approve",
            body: ["action_index": actionIndex]
        )
        upsert(res.alert, emitLive: false, isReplay: true)
        notifyAlertsChanged()
        return res
    }

    // MARK: - Internal Loops

    private func runStreamLoop(config: AppConfig, token: String) async {
        var attempt = 0
        while !Task.isCancelled {
            guard let url = config.wsUrl(path: "/v1/alerts/ws", token: token) else {
                updateStatus("Invalid URL")
                return
            }

            updateStatus(attempt == 0 ? "Connecting…" : "Reconnecting…")
            let cfg = URLSessionConfiguration.default
            let localSession = URLSession(configuration: cfg)
            var req = URLRequest(url: url)
            req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
            let ws = localSession.webSocketTask(with: req)
            activeWs = ws
            wsSession = localSession
            ws.resume()

            updateStatus("Connected")
            attempt = 0

            do {
                while !Task.isCancelled {
                    let msg = try await ws.receive()
                    if case .string(let text) = msg, let data = text.data(using: .utf8),
                       let frame = try? JSONDecoder().decode(AlertFrame.self, from: data),
                       let alert = frame.alert {
                        let isReplay = frame.replayed ?? false
                        upsert(alert, emitLive: !isReplay, isReplay: isReplay)
                        notifyAlertsChanged()
                    }
                }
            } catch {
                ws.cancel()
                localSession.invalidateAndCancel()
                if Task.isCancelled { return }
                let delay = Self.backoffSeconds[min(attempt, Self.backoffSeconds.count - 1)]
                attempt += 1
                updateStatus("Retrying in \(Int(delay))s")
                try? await Task.sleep(nanoseconds: UInt64(delay * 1_000_000_000))
            }
        }
    }

    private func runPollLoop(config: AppConfig, token: String) async {
        while !Task.isCancelled {
            do {
                let fetched = try await fetchAlertsQuiet(config: config, token: token)
                for alert in fetched.reversed() {
                    let isNewLive = initialSyncDone && alert.isActive && !hasAlert(alert.alertId)
                    upsert(alert, emitLive: isNewLive, isReplay: !isNewLive)
                }
                initialSyncDone = true
                notifyAlertsChanged()
            } catch {
                // Stream loop handles reconnect status messaging
            }
            try? await Task.sleep(nanoseconds: 12_000_000_000)
        }
    }

    private func fetchAlertsQuiet(config: AppConfig, token: String) async throws -> [AlertRecord] {
        guard let url = config.alertsUrl(limit: 50) else { throw AuraClientError.invalidUrl }
        var req = URLRequest(url: url)
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        let (data, resp) = try await session.data(for: req)
        try validate(resp: resp, data: data)
        return try JSONDecoder().decode(AlertListResponse.self, from: data).alerts
    }

    private func postJson<T: Decodable>(config: AppConfig, apiKey: String, path: String, body: [String: Any]?) async throws -> T {
        guard let url = URL(string: config.normalizedBaseUrl + path) else { throw AuraClientError.invalidUrl }
        let token = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !token.isEmpty else { throw AuraClientError.missingApiKey }

        var req = URLRequest(url: url)
        req.httpMethod = "POST"
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        if let body {
            req.httpBody = try JSONSerialization.data(withJSONObject: body)
        }

        let (data, resp) = try await session.data(for: req)
        try validate(resp: resp, data: data)
        return try JSONDecoder().decode(T.self, from: data)
    }

    private func validate(resp: URLResponse, data: Data) throws {
        guard let http = resp as? HTTPURLResponse else { throw AuraClientError.invalidResponse }
        guard (200...299).contains(http.statusCode) else {
            let body = String(data: data, encoding: .utf8) ?? ""
            throw AuraClientError.httpError(statusCode: http.statusCode, detail: body.isEmpty ? HTTPURLResponse.localizedString(forStatusCode: http.statusCode) : body)
        }
    }

    private func hasAlert(_ id: String) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        return alertsById[id] != nil
    }

    private func upsert(_ alert: AlertRecord, emitLive: Bool, isReplay: Bool) {
        lock.lock()
        let existed = alertsById[alert.alertId] != nil
        alertsById[alert.alertId] = alert
        if !existed {
            alertOrder.insert(alert.alertId, at: 0)
            if alertOrder.count > 200 {
                let removed = alertOrder.removeLast()
                alertsById.removeValue(forKey: removed)
            }
        }
        lock.unlock()

        DispatchQueue.main.async { [weak self] in
            if emitLive && !isReplay && !existed {
                self?.onLiveAlert?(alert)
            } else if isReplay && !existed {
                self?.onReplayedAlert?(alert)
            }
        }
    }

    private func notifyAlertsChanged() {
        let snapshot = currentAlerts()
        DispatchQueue.main.async { [weak self] in
            self?.onAlertsChanged?(snapshot)
        }
    }

    private func updateStatus(_ status: String) {
        guard connectionStatus != status else { return }
        connectionStatus = status
        DispatchQueue.main.async { [weak self] in
            self?.onConnectionStatusChanged?(status)
        }
    }
}
