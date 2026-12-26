import Foundation

final class ConfigStore {
    private static let configKey = "jolly.app.config.v1"
    private static let historyKey = "jolly.chat.history.v1"
    private static let sessionIdKey = "jolly.aura.session_id.v1"

    private let defaults: UserDefaults

    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
    }

    func loadConfig() -> AppConfig {
        guard let data = defaults.data(forKey: Self.configKey),
              let decoded = try? JSONDecoder().decode(AppConfig.self, from: data) else {
            return .default
        }
        return decoded
    }

    func saveConfig(_ config: AppConfig) {
        if let data = try? JSONEncoder().encode(config) {
            defaults.set(data, forKey: Self.configKey)
        }
    }

    func loadHistory() -> [ChatMessage] {
        guard let data = defaults.data(forKey: Self.historyKey),
              let decoded = try? JSONDecoder().decode([ChatMessage].self, from: data) else {
            return []
        }
        return decoded
    }

    func saveHistory(_ messages: [ChatMessage], maxCount: Int) {
        let trimmed = messages.suffix(max(1, maxCount * 2))
        if let data = try? JSONEncoder().encode(Array(trimmed)) {
            defaults.set(data, forKey: Self.historyKey)
        }
    }

    func loadSessionId() -> String? {
        let value = defaults.string(forKey: Self.sessionIdKey)
        return (value?.isEmpty ?? true) ? nil : value
    }

    func saveSessionId(_ sessionId: String?) {
        if let sessionId, !sessionId.isEmpty {
            defaults.set(sessionId, forKey: Self.sessionIdKey)
        } else {
            defaults.removeObject(forKey: Self.sessionIdKey)
        }
    }
}
