import Foundation
#if canImport(ActivityKit)
import ActivityKit
#endif

/// Manages Jolly's Dynamic Island & Lock Screen Live Activity.
/// Properly re-creates an activity if the user dismissed the previous one,
/// and surfaces diagnostic status when Live Activities are unavailable.
@MainActor
final class LiveActivityManager {
    private(set) var lastStatus: String = "Idle"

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
        guard enabled else {
            endAll()
            lastStatus = "Disabled"
            return
        }

        guard ActivityAuthorizationInfo().areActivitiesEnabled else {
            lastStatus = "Off in iOS Settings"
            return
        }

        let state = JollyActivityAttributes.ContentState(
            mode: mode,
            statusText: statusText,
            detailText: detailText,
            alertCount: alertCount,
            wakeWord: wakeWord
        )

        // Reuse an active activity if present; clear stale/dismissed references.
        if let existing = currentActivity, existing.activityState == .active {
            lastStatus = "Active"
            Task {
                await existing.update(ActivityContent(state: state, staleDate: nil))
            }
            return
        }

        if let active = Activity<JollyActivityAttributes>.activities.first(where: { $0.activityState == .active }) {
            currentActivity = active
            lastStatus = "Active"
            Task {
                await active.update(ActivityContent(state: state, staleDate: nil))
            }
            return
        }

        currentActivity = nil
        do {
            let attrs = JollyActivityAttributes(assistantName: "Jolly")
            currentActivity = try Activity.request(
                attributes: attrs,
                content: ActivityContent(state: state, staleDate: nil),
                pushType: nil
            )
            lastStatus = "Active"
        } catch {
            lastStatus = "Unavailable: \(error.localizedDescription)"
        }
        #else
        lastStatus = "Unsupported"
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
