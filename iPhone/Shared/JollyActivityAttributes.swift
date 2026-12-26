import Foundation
#if canImport(ActivityKit)
import ActivityKit

/// Shared Live Activity state rendered in the iPhone Dynamic Island & Lock Screen.
struct JollyActivityAttributes: ActivityAttributes {
    struct ContentState: Codable, Hashable {
        /// "standby", "listening", "thinking", "talking", "alert", or "paused"
        var mode: String
        var statusText: String
        var detailText: String
        var alertCount: Int
        var wakeWord: String
    }

    var assistantName: String
}
#endif
