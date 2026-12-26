import SwiftUI

struct HistorySheetView: View {
    @EnvironmentObject private var controller: AppController
    @Environment(\.dismiss) private var dismiss
    @State private var tab = 0
    @State private var serverEntries: [AuraMemoryEntry] = []
    @State private var loadingServer = false

    var body: some View {
        NavigationStack {
            ZStack {
                JollyTheme.settingsBgGradient.ignoresSafeArea()

                VStack(spacing: 12) {
                    Picker("Source", selection: $tab) {
                        Text("This iPhone").tag(0)
                        Text("AURA Memory").tag(1)
                    }
                    .pickerStyle(.segmented)
                    .padding(.horizontal, 16)
                    .padding(.top, 8)
                    .onChange(of: tab) { _, newVal in
                        if newVal == 1 && serverEntries.isEmpty {
                            loadServerMemory()
                        }
                    }

                    if tab == 0 {
                        localList
                    } else {
                        serverList
                    }
                }
            }
            .navigationTitle("History")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) {
                    if tab == 0 && !controller.messages.isEmpty {
                        Button("Clear") { controller.clearConversation() }
                            .foregroundStyle(JollyTheme.danger)
                    }
                }
                ToolbarItem(placement: .topBarTrailing) {
                    Button("Done") { dismiss() }
                        .foregroundStyle(JollyTheme.textPrimary)
                }
            }
        }
        .preferredColorScheme(.dark)
    }

    private var localList: some View {
        ScrollView {
            if controller.messages.isEmpty {
                Text("No messages yet.")
                    .font(.system(size: 14))
                    .foregroundStyle(JollyTheme.textMuted)
                    .padding(.top, 80)
            } else {
                LazyVStack(alignment: .leading, spacing: 10) {
                    ForEach(controller.messages) { msg in
                        VStack(alignment: .leading, spacing: 5) {
                            HStack {
                                Text(msg.role == .user ? "You" : "Jolly")
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .foregroundStyle(msg.role == .user ? JollyTheme.listening : JollyTheme.talking)
                                Spacer()
                                Text(msg.createdAt, style: .time)
                                    .font(.system(size: 11))
                                    .foregroundStyle(JollyTheme.textMuted)
                            }
                            if msg.role == .assistant {
                                MarkdownTextView(rawText: msg.content)
                            } else {
                                Text(msg.content)
                                    .font(.system(size: 14))
                                    .foregroundStyle(JollyTheme.textPrimary)
                            }
                        }
                        .padding(13)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 12, style: .continuous)
                                .strokeBorder(JollyTheme.border, lineWidth: 1)
                        )
                    }
                }
                .padding(.horizontal, 16)
                .padding(.bottom, 20)
            }
        }
    }

    private var serverList: some View {
        ScrollView {
            if loadingServer {
                ProgressView()
                    .tint(JollyTheme.textPrimary)
                    .padding(.top, 80)
            } else if serverEntries.isEmpty {
                VStack(spacing: 10) {
                    Text("No server memory loaded.")
                        .font(.system(size: 14))
                        .foregroundStyle(JollyTheme.textMuted)
                    Button("Refresh") { loadServerMemory() }
                        .buttonStyle(JollySecondaryButtonStyle())
                }
                .padding(.top, 80)
            } else {
                LazyVStack(alignment: .leading, spacing: 10) {
                    ForEach(serverEntries) { entry in
                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text(entry.role.capitalized)
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .foregroundStyle(entry.role == "user" ? JollyTheme.listening : JollyTheme.talking)
                                if let src = entry.source {
                                    Text("· \(src)")
                                        .font(.system(size: 11))
                                        .foregroundStyle(JollyTheme.textMuted)
                                }
                                Spacer()
                            }
                            Text(DirectiveParser.stripControlTags(entry.content))
                                .font(.system(size: 13.5))
                                .foregroundStyle(JollyTheme.bodyText)
                        }
                        .padding(13)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                        .overlay(
                            RoundedRectangle(cornerRadius: 12, style: .continuous)
                                .strokeBorder(JollyTheme.border, lineWidth: 1)
                        )
                    }
                }
                .padding(.horizontal, 16)
                .padding(.bottom, 20)
            }
        }
    }

    private func loadServerMemory() {
        loadingServer = true
        Task {
            serverEntries = await controller.fetchServerMemory()
            loadingServer = false
        }
    }
}
