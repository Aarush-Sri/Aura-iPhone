import Foundation
#if canImport(ActivityKit)
import ActivityKit
#endif

/// Manages Jolly's Dynamic Island & Lock Screen Live Activity.
@MainActor
final class LiveActivityManager {
    #if canImport(ActivityKit)
    private var currentActivity: Activity<JollyActivityAttributes>?
    #endif

    func sync(
        enabled: Bool,
        mode: String,
        statusText: String,
        detailText: String,
        alertCount: Int,
        wakeWord: String
    ) {
        #if canImport(ActivityKit)
        guard enabled, ActivityAuthorizationInfo().areActivitiesEnabled else {
            endAll()
            return
        }

        let state = JollyActivityAttributes.ContentState(
            mode: mode,
            statusText: statusText,
            detailText: detailText,
            alertCount: alertCount,
            wakeWord: wakeWord
        )

        if let existing = currentActivity {
            Task {
                await existing.update(ActivityContent(state: state, staleDate: nil))
            }
            return
        }

        do {
            let attrs = JollyActivityAttributes(assistantName: "Jolly")
            currentActivity = try Activity.request(
                attributes: attrs,
                content: ActivityContent(state: state, staleDate: nil),
                pushType: nil
            )
        } catch {
            // Silently ignore if Live Activities are disabled by user or sideloader strips the extension
        }
        #endif
    }

    func endAll() {
        #if canImport(ActivityKit)
        let activity = currentActivity
        currentActivity = nil
        Task {
            if let activity {
                await activity.end(nil, dismissalPolicy: .immediate)
            }
            for item in Activity<JollyActivityAttributes>.activities {
                await item.end(nil, dismissalPolicy: .immediate)
            }
        }
        #endif
    }
}
