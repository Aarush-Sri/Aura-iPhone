import SwiftUI

struct AlertSheetView: View {
    @EnvironmentObject private var controller: AppController
    @Environment(\.dismiss) private var dismiss
    @State private var actionStatus: String?
    @State private var sendingTest = false

    var body: some View {
        NavigationStack {
            ZStack {
                JollyTheme.settingsBgGradient.ignoresSafeArea()

                ScrollView {
                    VStack(spacing: 12) {
                        HStack {
                            HStack(spacing: 7) {
                                Circle()
                                    .fill(controller.alertConnectionStatus == "Connected" ? JollyTheme.talking : JollyTheme.warning)
                                    .frame(width: 7, height: 7)
                                Text("Stream: \(controller.alertConnectionStatus)")
                                    .font(.system(size: 12.5, weight: .medium))
                                    .foregroundStyle(JollyTheme.textSecondary)
                            }
                            Spacer()
                            Button {
                                sendingTest = true
                                Task {
                                    await controller.sendTestAlert()
                                    sendingTest = false
                                }
                            } label: {
                                Text(sendingTest ? "Sending…" : "Send Test")
                            }
                            .buttonStyle(JollySecondaryButtonStyle())
                            .disabled(sendingTest)
                        }
                        .padding(.bottom, 4)

                        if let status = actionStatus {
                            Text(status)
                                .font(.system(size: 12.5))
                                .foregroundStyle(JollyTheme.talking)
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .padding(10)
                                .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 10, style: .continuous))
                        }

                        if controller.alerts.isEmpty {
                            VStack(spacing: 10) {
                                Image(systemName: "bell.slash")
                                    .font(.system(size: 28, weight: .light))
                                    .foregroundStyle(JollyTheme.textMuted)
                                Text("No alerts yet")
                                    .font(.system(size: 15, weight: .medium))
                                    .foregroundStyle(JollyTheme.textSecondary)
                                Text("Live AURA alerts will appear here and trigger iOS notifications.")
                                    .font(.system(size: 13))
                                    .foregroundStyle(JollyTheme.textMuted)
                                    .multilineTextAlignment(.center)
                            }
                            .padding(.top, 70)
                            .padding(.horizontal, 24)
                        } else {
                            ForEach(controller.alerts) { alert in
                                alertCard(alert)
                            }
                        }
                    }
                    .padding(16)
                }
            }
            .navigationTitle("Alerts")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarTrailing) {
                    Button("Done") { dismiss() }
                        .foregroundStyle(JollyTheme.textPrimary)
                }
            }
        }
        .preferredColorScheme(.dark)
    }

    private func alertCard(_ alert: AlertRecord) -> some View {
        ObsidianCard(cornerRadius: 14, rim: alert.isUrgent ? JollyTheme.urgentRim : JollyTheme.islandRim) {
            VStack(alignment: .leading, spacing: 9) {
                HStack(spacing: 8) {
                    Circle()
                        .fill(priorityColor(alert.priority))
                        .frame(width: 7, height: 7)
                    Text(alert.source.uppercased())
                        .font(.system(size: 10.5, weight: .semibold))
                        .foregroundStyle(JollyTheme.textMuted)
                    Spacer()
                    Text(alert.status.capitalized)
                        .font(.system(size: 10.5, weight: .medium))
                        .foregroundStyle(alert.isActive ? JollyTheme.textSecondary : JollyTheme.textMuted)
                }

                Text(alert.title)
                    .font(.system(size: 14.5, weight: .semibold))
                    .foregroundStyle(JollyTheme.textPrimary)

                if !alert.body.isEmpty {
                    Text(alert.body)
                        .font(.system(size: 13.5))
                        .foregroundStyle(JollyTheme.bodyText)
                }

                if let reason = alert.reason, !reason.isEmpty {
                    Text(reason)
                        .font(.system(size: 12))
                        .foregroundStyle(JollyTheme.textMuted)
                }

                if !alert.suggestedActions.isEmpty {
                    HStack(spacing: 8) {
                        ForEach(Array(alert.suggestedActions.enumerated()), id: \.offset) { idx, action in
                            Button(action.label) {
                                Task {
                                    actionStatus = await controller.approveAlertAction(alert.alertId, actionIndex: idx)
                                }
                            }
                            .buttonStyle(JollySecondaryButtonStyle(tint: JollyTheme.talking))
                        }
                    }
                }

                if alert.isActive {
                    HStack(spacing: 8) {
                        Button("Ack") {
                            Task { await controller.acknowledgeAlert(alert.alertId) }
                        }
                        .buttonStyle(JollyPrimaryButtonStyle())

                        Button("Snooze 30m") {
                            Task { await controller.snoozeAlert(alert.alertId, minutes: 30) }
                        }
                        .buttonStyle(JollySecondaryButtonStyle())

                        Spacer()

                        Button {
                            Task { await controller.dismissAlert(alert.alertId) }
                        } label: {
                            Text("Dismiss")
                                .font(.system(size: 12.5, weight: .medium))
                                .foregroundStyle(JollyTheme.danger)
                        }
                    }
                    .padding(.top, 2)
                }
            }
            .padding(14)
        }
    }

    private func priorityColor(_ priority: String) -> Color {
        switch priority.lowercased() {
        case "urgent": return JollyTheme.danger
        case "high": return JollyTheme.listening
        case "low": return JollyTheme.textMuted
        default: return JollyTheme.talking
        }
    }
}
