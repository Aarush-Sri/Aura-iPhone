import Foundation

enum AuraClientError: LocalizedError {
    case invalidUrl
    case missingApiKey
    case httpError(statusCode: Int, detail: String)
    case invalidResponse

    var errorDescription: String? {
        switch self {
        case .invalidUrl:
            return "Invalid AURA server URL. Check Settings."
        case .missingApiKey:
            return "AURA API key is missing. Add it in Settings."
        case .httpError(let code, let detail):
            return "AURA returned \(code): \(detail)"
        case .invalidResponse:
            return "Unexpected response from AURA server."
        }
    }
}

/// REST client matching `API_SPEC.md` and desktop `CloudAiClient.cs`.
final class AuraChatClient {
    private let session: URLSession

    init(timeout: TimeInterval = 45) {
        let cfg = URLSessionConfiguration.default
        cfg.timeoutIntervalForRequest = timeout
        cfg.timeoutIntervalForResource = max(timeout, 60)
        cfg.waitsForConnectivity = false
        self.session = URLSession(configuration: cfg)
    }

    func sendMessage(
        config: AppConfig,
        apiKey: String,
        sessionId: String?,
        userMessage: String
    ) async throws -> AuraMessageResponse {
        guard let url = config.messageUrl else { throw AuraClientError.invalidUrl }
        let token = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !token.isEmpty else { throw AuraClientError.missingApiKey }

        var outgoing = userMessage
        if (sessionId ?? "").isEmpty, !config.systemPrompt.isEmpty {
            let compactPrompt = config.systemPrompt
                .replacingOccurrences(of: "\r", with: " ")
                .replacingOccurrences(of: "\n", with: " ")
            outgoing = "[Client Persona & Animation Guide: \(compactPrompt)]\n\n\(userMessage)"
        }

        var payload: [String: Any] = [
            "message": outgoing,
            "source": "ios",
            "complexity": "auto",
            "context": [
                "client": "jolly-ios",
                "instructions": config.systemPrompt
            ]
        ]
        if let sessionId, !sessionId.isEmpty {
            payload["session_id"] = sessionId
        }
        let preferred = config.model.trimmingCharacters(in: .whitespacesAndNewlines)
        if !preferred.isEmpty, preferred.caseInsensitiveCompare(token) != .orderedSame {
            payload["preferred_provider"] = preferred
        }

        var req = URLRequest(url: url)
        req.httpMethod = "POST"
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.httpBody = try JSONSerialization.data(withJSONObject: payload)

        let (data, resp) = try await session.data(for: req)
        try validate(resp: resp, data: data)

        var decoded = try JSONDecoder().decode(AuraMessageResponse.self, from: data)
        decoded = AuraMessageResponse(
            requestId: decoded.requestId,
            sessionId: decoded.sessionId,
            reply: DirectiveParser.normalizeSpeechText(decoded.reply.trimmingCharacters(in: .whitespacesAndNewlines)),
            provider: decoded.provider,
            model: decoded.model,
            latencyMs: decoded.latencyMs
        )
        return decoded
    }

    func fetchStatus(config: AppConfig, apiKey: String) async throws -> AuraAssistantStatus {
        guard let url = config.statusUrl else { throw AuraClientError.invalidUrl }
        let token = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !token.isEmpty else { throw AuraClientError.missingApiKey }

        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")

        let (data, resp) = try await session.data(for: req)
        try validate(resp: resp, data: data)
        return try JSONDecoder().decode(AuraAssistantStatus.self, from: data)
    }

    func fetchMemory(config: AppConfig, apiKey: String, sessionId: String? = nil, limit: Int = 50) async throws -> AuraMemoryResponse {
        guard let url = config.memoryUrl(sessionId: sessionId, limit: limit) else { throw AuraClientError.invalidUrl }
        let token = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !token.isEmpty else { throw AuraClientError.missingApiKey }

        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")

        let (data, resp) = try await session.data(for: req)
        try validate(resp: resp, data: data)
        return try JSONDecoder().decode(AuraMemoryResponse.self, from: data)
    }

    func checkHealth(config: AppConfig) async -> Bool {
        guard let url = config.healthUrl else { return false }
        var req = URLRequest(url: url)
        req.timeoutInterval = 8
        do {
            let (_, resp) = try await session.data(for: req)
            return (resp as? HTTPURLResponse)?.statusCode == 200
        } catch {
            return false
        }
    }

    private func validate(resp: URLResponse, data: Data) throws {
        guard let http = resp as? HTTPURLResponse else {
            throw AuraClientError.invalidResponse
        }
        guard (200...299).contains(http.statusCode) else {
            let body = String(data: data, encoding: .utf8) ?? ""
            let snippet = body.count > 220 ? String(body.prefix(220)) + "…" : body
            throw AuraClientError.httpError(statusCode: http.statusCode, detail: snippet.isEmpty ? HTTPURLResponse.localizedString(forStatusCode: http.statusCode) : snippet)
        }
    }
}
