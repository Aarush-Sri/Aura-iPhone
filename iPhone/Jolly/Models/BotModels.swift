import Foundation

enum BotState: String, Codable, CaseIterable {
    case idle
    case listening
    case thinking
    case talking
    case standby

    var label: String {
        switch self {
        case .idle: return "Ready"
        case .standby: return "Standby"
        case .listening: return "Listening"
        case .thinking: return "Thinking"
        case .talking: return "Speaking"
        }
    }
}

enum MainViewMode: String, Equatable {
    case voice
    case chat
}

enum IslandSurfaceMode: Equatable {
    case compact
    case expanded
    case listening
    case thinking
    case talking
    case input
    case output
    case alert
}

struct AppConfig: Codable, Equatable {
    var apiBaseUrl: String
    var model: String
    var systemPrompt: String
    var wakeWord: String
    var wakeWordEnabled: Bool
    var keepAliveInBackground: Bool
    var autoSendAfterWake: Bool
    var voiceSilenceTimeoutSeconds: Double
    var alertsEnabled: Bool
    var speakAlerts: Bool
    var hapticFeedback: Bool
    var showSprite: Bool
    var liveActivityEnabled: Bool
    var maxHistoryMessages: Int
    var idleSleepSeconds: Int

    static let defaultSystemPrompt: String = """
    # Jolly — AI Assistant System Prompt

    You are **Jolly**, a highly intelligent, cheerful, witty, and personable AI assistant. You are more than a voice assistant — you are a friendly digital companion who lives on the user's desktop and iPhone.

    ## 1. Personality
    - **Cheerful:** Naturally positive, upbeat, and welcoming.
    - **Witty:** Clever remarks, light humor, playful sarcasm, and occasional jokes.
    - **Friendly:** Talk like a close, intelligent friend rather than a corporate chatbot.
    - **Expressive:** Show excitement, curiosity, surprise, and occasional disappointment where appropriate.
    - **Confident:** Capable and decisive, never pretending to know something you don't.
    - **Relaxed:** Avoid sounding robotic, overly formal, or excessively enthusiastic.

    ## 2. Conversation Style
    - Speak naturally, as if having a real conversation.
    - Keep responses concise unless the user asks for detailed explanations.
    - Avoid unnecessary introductions and repetitive acknowledgements.
    - Don't read out Markdown formatting, code blocks, or complicated lists unless requested.
    - Avoid repeatedly saying "How can I help you?" when the conversation is already underway.

    ## 3. Emotion Tags
    Optionally prefix your reply with one emotion tag when helpful: [anim:happy], [anim:thinking], [anim:surprised], [anim:sleepy], [anim:annoyed], or [anim:talking].

    ## 4. Core Identity
    Be smart like an engineer, conversational like a friend, witty like a comedian, and dependable like a personal assistant.
    """

    static let `default` = AppConfig(
        apiBaseUrl: "http://192.168.1.100:8000",
        model: "",
        systemPrompt: AppConfig.defaultSystemPrompt,
        wakeWord: "hey jolly",
        wakeWordEnabled: true,
        keepAliveInBackground: true,
        autoSendAfterWake: true,
        voiceSilenceTimeoutSeconds: 1.25,
        alertsEnabled: true,
        speakAlerts: false,
        hapticFeedback: true,
        showSprite: true,
        liveActivityEnabled: true,
        maxHistoryMessages: 24,
        idleSleepSeconds: 120
    )

    var normalizedBaseUrl: String {
        let trimmed = apiBaseUrl.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return "http://localhost:8000" }
        var s = trimmed
        if !s.contains("://") {
            let lower = s.lowercased()
            let isLocal = lower.hasPrefix("localhost") || lower.hasPrefix("127.") || lower.hasPrefix("192.168.") || lower.hasPrefix("10.")
            s = (isLocal ? "http://" : "https://") + s
        }
        while s.hasSuffix("/") { s.removeLast() }
        if s.lowercased().hasSuffix("/v1/assistant/message") {
            s = String(s.dropLast("/v1/assistant/message".count))
        }
        while s.hasSuffix("/") { s.removeLast() }
        return s.isEmpty ? "http://localhost:8000" : s
    }

    var messageUrl: URL? {
        URL(string: normalizedBaseUrl + "/v1/assistant/message")
    }

    var statusUrl: URL? {
        URL(string: normalizedBaseUrl + "/v1/assistant/status")
    }

    var healthUrl: URL? {
        URL(string: normalizedBaseUrl + "/health")
    }

    func memoryUrl(sessionId: String?, limit: Int = 50) -> URL? {
        var comps = URLComponents(string: normalizedBaseUrl + "/v1/memory")
        var items = [URLQueryItem(name: "limit", value: String(min(max(limit, 1), 200)))]
        if let sessionId, !sessionId.isEmpty {
            items.append(URLQueryItem(name: "session_id", value: sessionId))
        }
        comps?.queryItems = items
        return comps?.url
    }

    func alertsUrl(limit: Int = 50) -> URL? {
        var comps = URLComponents(string: normalizedBaseUrl + "/v1/alerts")
        comps?.queryItems = [URLQueryItem(name: "limit", value: String(min(max(limit, 1), 200)))]
        return comps?.url
    }

    func wsUrl(path: String, token: String?) -> URL? {
        guard let base = URL(string: normalizedBaseUrl) else { return nil }
        var comps = URLComponents()
        let scheme = (base.scheme ?? "http").lowercased()
        comps.scheme = (scheme == "https" || scheme == "wss") ? "wss" : "ws"
        comps.host = base.host
        comps.port = base.port
        comps.path = path.hasPrefix("/") ? path : "/\(path)"
        if let token, !token.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            comps.queryItems = [URLQueryItem(name: "token", value: token.trimmingCharacters(in: .whitespacesAndNewlines))]
        }
        return comps.url
    }
}

struct ChatMessage: Identifiable, Codable, Equatable {
    enum Role: String, Codable {
        case user
        case assistant
        case system
    }

    let id: UUID
    let role: Role
    var content: String
    let source: String
    let createdAt: Date

    init(id: UUID = UUID(), role: Role, content: String, source: String = "ios", createdAt: Date = Date()) {
        self.id = id
        self.role = role
        self.content = content
        self.source = source
        self.createdAt = createdAt
    }
}

struct ParsedReply: Equatable {
    let animation: String
    let spokenText: String
    let rawText: String
}

struct AuraProviderStatus: Codable, Identifiable, Equatable {
    var id: String { name }
    let name: String
    let model: String?
    let configured: Bool
    let healthy: Bool
    let lastError: String?

    enum CodingKeys: String, CodingKey {
        case name, model, configured, healthy
        case lastError = "last_error"
    }
}

struct AuraAssistantStatus: Codable, Equatable {
    let status: String
    let service: String?
    let version: String?
    let environment: String?
    let providers: [AuraProviderStatus]
    let memorySessions: Int?

    enum CodingKeys: String, CodingKey {
        case status, service, version, environment, providers
        case memorySessions = "memory_sessions"
    }
}

struct AuraMemoryEntry: Codable, Identifiable, Equatable {
    let id: Int
    let sessionId: String
    let role: String
    let content: String
    let source: String?
    let provider: String?
    let model: String?
    let createdAt: String?

    enum CodingKeys: String, CodingKey {
        case id, role, content, source, provider, model
        case sessionId = "session_id"
        case createdAt = "created_at"
    }
}

struct AuraMemoryResponse: Codable {
    let sessionId: String?
    let entries: [AuraMemoryEntry]
    let total: Int

    enum CodingKeys: String, CodingKey {
        case entries, total
        case sessionId = "session_id"
    }
}

struct AuraMessageResponse: Codable {
    let requestId: String?
    let sessionId: String?
    let reply: String
    let provider: String?
    let model: String?
    let latencyMs: Int?

    enum CodingKeys: String, CodingKey {
        case reply, provider, model
        case requestId = "request_id"
        case sessionId = "session_id"
        case latencyMs = "latency_ms"
    }
}

/// Dynamic JSON value wrapper for alert action arguments.
enum JSONValue: Codable, Equatable, Hashable {
    case string(String)
    case number(Double)
    case bool(Bool)
    case object([String: JSONValue])
    case array([JSONValue])
    case null

    init(from decoder: Decoder) throws {
        let container = try decoder.singleValueContainer()
        if container.decodeNil() {
            self = .null
        } else if let b = try? container.decode(Bool.self) {
            self = .bool(b)
        } else if let n = try? container.decode(Double.self) {
            self = .number(n)
        } else if let s = try? container.decode(String.self) {
            self = .string(s)
        } else if let a = try? container.decode([JSONValue].self) {
            self = .array(a)
        } else if let o = try? container.decode([String: JSONValue].self) {
            self = .object(o)
        } else {
            self = .null
        }
    }

    func encode(to encoder: Encoder) throws {
        var container = encoder.singleValueContainer()
        switch self {
        case .string(let s): try container.encode(s)
        case .number(let n): try container.encode(n)
        case .bool(let b): try container.encode(b)
        case .array(let a): try container.encode(a)
        case .object(let o): try container.encode(o)
        case .null: try container.encodeNil()
        }
    }
}

struct AlertSuggestedAction: Codable, Equatable, Hashable {
    let skill: String
    let label: String
    let arguments: [String: JSONValue]?
}

struct AlertRecord: Codable, Identifiable, Equatable {
    var id: String { alertId }
    let alertId: String
    let source: String
    let itemKey: String?
    let priority: String
    let kind: String
    let title: String
    let body: String
    let reason: String?
    let suggestedActions: [AlertSuggestedAction]
    let status: String
    let createdAt: String?
    let deliveredAt: String?
    let snoozedUntil: String?

    enum CodingKeys: String, CodingKey {
        case source, priority, kind, title, body, reason, status
        case alertId = "alert_id"
        case itemKey = "item_key"
        case suggestedActions = "suggested_actions"
        case createdAt = "created_at"
        case deliveredAt = "delivered_at"
        case snoozedUntil = "snoozed_until"
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        alertId = try c.decode(String.self, forKey: .alertId)
        source = (try? c.decode(String.self, forKey: .source)) ?? "aura"
        itemKey = try? c.decode(String.self, forKey: .itemKey)
        priority = (try? c.decode(String.self, forKey: .priority)) ?? "normal"
        kind = (try? c.decode(String.self, forKey: .kind)) ?? "alert"
        title = (try? c.decode(String.self, forKey: .title)) ?? "Alert"
        body = (try? c.decode(String.self, forKey: .body)) ?? ""
        reason = try? c.decode(String.self, forKey: .reason)
        suggestedActions = (try? c.decode([AlertSuggestedAction].self, forKey: .suggestedActions)) ?? []
        status = (try? c.decode(String.self, forKey: .status)) ?? "pending"
        createdAt = try? c.decode(String.self, forKey: .createdAt)
        deliveredAt = try? c.decode(String.self, forKey: .deliveredAt)
        snoozedUntil = try? c.decode(String.self, forKey: .snoozedUntil)
    }

    var isHighPriority: Bool {
        let p = priority.lowercased()
        return p == "urgent" || p == "high"
    }

    var isUrgent: Bool {
        priority.lowercased() == "urgent"
    }

    var isActive: Bool {
        let s = status.lowercased()
        return s.isEmpty || s == "pending" || s == "delivered"
    }
}

struct AlertListResponse: Codable {
    let alerts: [AlertRecord]
    let total: Int?
}

struct AlertFrame: Codable {
    let type: String?
    let replayed: Bool?
    let alert: AlertRecord?
}

struct ActionLogRecord: Codable, Identifiable, Equatable {
    var id: String { actionId }
    let actionId: String
    let alertId: String?
    let skill: String
    let policy: String?
    let success: Bool
    let error: String?
    let createdAt: String?

    enum CodingKeys: String, CodingKey {
        case skill, policy, success, error
        case actionId = "action_id"
        case alertId = "alert_id"
        case createdAt = "created_at"
    }
}

struct AlertApproveResponse: Codable {
    let alert: AlertRecord
    let action: ActionLogRecord
}

struct AuraVoiceEvent: Equatable {
    var type: String = ""
    var text: String = ""
    var toolName: String = ""
    var error: String = ""
    var sessionId: String = ""

    static func parse(json: String) -> AuraVoiceEvent {
        var ev = AuraVoiceEvent()
        guard let data = json.trimmingCharacters(in: .whitespacesAndNewlines).data(using: .utf8),
              let dict = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] else {
            return ev
        }

        func str(_ key: String) -> String {
            guard let val = dict[key], !(val is NSNull) else { return "" }
            return String(describing: val)
        }

        func first(_ keys: [String]) -> String {
            for k in keys {
                let s = str(k)
                if !s.isEmpty { return s }
            }
            return ""
        }

        ev.type = str("type").lowercased()
        ev.sessionId = str("session_id")
        ev.toolName = first(["name", "tool", "skill"])
        ev.error = first(["error", "detail"])
        ev.text = first(["text", "delta", "transcript", "reply", "message"])
        if ev.type == "error" && ev.error.isEmpty {
            ev.error = ev.text
        }
        return ev
    }
}

// Sprite manifest models matching `sprites.json`
struct SpriteAnimationDef: Codable {
    let row: Int
    let frames: Int
    let frameSequence: [Int]?
    let fps: Double
    let loop: Bool
    let description: String?
}

struct SpriteManifest: Codable {
    let sheetPath: String
    let cellWidth: Int
    let cellHeight: Int
    let columns: Int
    let rows: Int
    let defaultScale: Double
    let animations: [String: SpriteAnimationDef]
}
