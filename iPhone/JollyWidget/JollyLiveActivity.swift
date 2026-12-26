import ActivityKit
import SwiftUI
import WidgetKit

struct JollyLiveActivity: Widget {
    var body: some WidgetConfiguration {
        ActivityConfiguration(for: JollyActivityAttributes.self) { context in
            HStack(spacing: 12) {
                Circle()
                    .fill(accentColor(for: context.state.mode))
                    .frame(width: 8, height: 8)

                VStack(alignment: .leading, spacing: 2) {
                    Text(context.state.statusText.uppercased())
                        .font(.system(size: 11, weight: .semibold, design: .monospaced))
                        .tracking(1.4)
                        .foregroundStyle(JollyTheme.textPrimary)
                    Text(context.state.detailText)
                        .font(.system(size: 12.5))
                        .foregroundStyle(JollyTheme.textSecondary)
                        .lineLimit(1)
                }

                Spacer()

                if context.state.alertCount > 0 {
                    Text("\(context.state.alertCount)")
                        .font(.system(size: 11, weight: .bold, design: .monospaced))
                        .foregroundStyle(JollyTheme.accentInk)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 3)
                        .background(JollyTheme.danger, in: Capsule())
                } else {
                    Image(systemName: iconName(for: context.state.mode))
                        .font(.system(size: 15, weight: .medium))
                        .foregroundStyle(accentColor(for: context.state.mode))
                }
            }
            .padding(.horizontal, 18)
            .padding(.vertical, 14)
            .activityBackgroundTint(JollyTheme.canvas)
            .activitySystemActionForegroundColor(JollyTheme.textPrimary)
            .widgetURL(URL(string: "jolly://voice"))
        } dynamicIsland: { context in
            DynamicIsland {
                DynamicIslandExpandedRegion(.leading) {
                    HStack(spacing: 6) {
                        Circle()
                            .fill(accentColor(for: context.state.mode))
                            .frame(width: 7, height: 7)
                        Text(context.state.statusText.uppercased())
                            .font(.system(size: 11, weight: .semibold, design: .monospaced))
                            .tracking(1.2)
                            .foregroundStyle(JollyTheme.textPrimary)
                    }
                    .padding(.leading, 4)
                }
                DynamicIslandExpandedRegion(.trailing) {
                    if context.state.alertCount > 0 {
                        Text("\(context.state.alertCount) ALERT\(context.state.alertCount == 1 ? "" : "S")")
                            .font(.system(size: 10, weight: .semibold, design: .monospaced))
                            .foregroundStyle(JollyTheme.danger)
                            .padding(.trailing, 4)
                    } else {
                        Image(systemName: iconName(for: context.state.mode))
                            .font(.system(size: 13.5, weight: .medium))
                            .foregroundStyle(accentColor(for: context.state.mode))
                            .padding(.trailing, 4)
                    }
                }
                DynamicIslandExpandedRegion(.bottom) {
                    HStack {
                        Text(context.state.detailText)
                            .font(.system(size: 12.5))
                            .foregroundStyle(JollyTheme.textSecondary)
                            .lineLimit(1)
                        Spacer()
                        Link(destination: URL(string: "jolly://voice")!) {
                            Text("TALK")
                                .font(.system(size: 10.5, weight: .bold, design: .monospaced))
                                .tracking(1.0)
                                .foregroundStyle(JollyTheme.accentInk)
                                .padding(.horizontal, 12)
                                .padding(.vertical, 5)
                                .background(JollyTheme.listening, in: Capsule())
                        }
                    }
                    .padding(.top, 4)
                }
            } compactLeading: {
                Circle()
                    .fill(accentColor(for: context.state.mode))
                    .frame(width: 7, height: 7)
                    .padding(.leading, 4)
            } compactTrailing: {
                Image(systemName: iconName(for: context.state.mode))
                    .font(.system(size: 11.5, weight: .medium))
                    .foregroundStyle(accentColor(for: context.state.mode))
                    .padding(.trailing, 4)
            } minimal: {
                Circle()
                    .fill(accentColor(for: context.state.mode))
                    .frame(width: 7, height: 7)
            }
            .widgetURL(URL(string: "jolly://voice"))
            .keylineTint(accentColor(for: context.state.mode))
        }
    }

    private func accentColor(for mode: String) -> Color {
        switch mode {
        case "listening", "standby": return JollyTheme.listening
        case "talking": return JollyTheme.talking
        case "alert": return JollyTheme.danger
        case "thinking": return JollyTheme.indigo
        default: return JollyTheme.idleBar
        }
    }

    private func iconName(for mode: String) -> String {
        switch mode {
        case "listening": return "waveform"
        case "talking": return "speaker.wave.2.fill"
        case "thinking": return "ellipsis"
        case "alert": return "bell.badge.fill"
        case "standby": return "mic.fill"
        default: return "circle.circle"
        }
    }
}
