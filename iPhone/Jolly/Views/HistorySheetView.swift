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

                VStack(spacing: 10) {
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
                VStack(spacing: 10) {
                    Image(systemName: "bubble.left.and.bubble.right")
                        .font(.system(size: 26, weight: .light))
                        .foregroundStyle(JollyTheme.textMuted)
                    Text("No messages yet.")
                        .font(.system(size: 14))
                        .foregroundStyle(JollyTheme.textMuted)
                }
                .padding(.top, 90)
            } else {
                LazyVStack(alignment: .leading, spacing: 12) {
                    ForEach(controller.messages) { msg in
                        historyBubble(
                            isUser: msg.role == .user,
                            text: msg.content,
                            isVoice: msg.source.contains("voice"),
                            meta: nil,
                            timestamp: msg.createdAt,
                            onCopy: { controller.copyMessage(msg) },
                            isCopied: controller.copiedMessageId == msg.id
                        )
                    }
                }
                .padding(.horizontal, 16)
                .padding(.top, 6)
                .padding(.bottom, 24)
            }
        }
    }

    private var serverList: some View {
        ScrollView {
            if loadingServer {
                ProgressView()
                    .tint(JollyTheme.textPrimary)
                    .padding(.top, 90)
            } else if serverEntries.isEmpty {
                VStack(spacing: 10) {
                    Image(systemName: "tray")
                        .font(.system(size: 26, weight: .light))
                        .foregroundStyle(JollyTheme.textMuted)
                    Text("No server memory loaded.")
                        .font(.system(size: 14))
                        .foregroundStyle(JollyTheme.textMuted)
                    Button("Refresh") { loadServerMemory() }
                        .buttonStyle(JollySecondaryButtonStyle())
                }
                .padding(.top, 80)
            } else {
                LazyVStack(alignment: .leading, spacing: 12) {
                    ForEach(serverEntries) { entry in
                        historyBubble(
                            isUser: entry.role.lowercased() == "user",
                            text: entry.content,
                            isVoice: (entry.source ?? "").lowercased().contains("voice"),
                            meta: entry.source,
                            timestamp: nil,
                            onCopy: nil,
                            isCopied: false
                        )
                    }
                }
                .padding(.horizontal, 16)
                .padding(.top, 6)
                .padding(.bottom, 24)
            }
        }
        .refreshable {
            serverEntries = await controller.fetchServerMemory()
        }
    }

    @ViewBuilder
    private func historyBubble(
        isUser: Bool,
        text: String,
        isVoice: Bool,
        meta: String?,
        timestamp: Date?,
        onCopy: (() -> Void)?,
        isCopied: Bool
    ) -> some View {
        if isUser {
            HStack {
                Spacer(minLength: 48)
                VStack(alignment: .trailing, spacing: 4) {
                    Text(DirectiveParser.stripControlTags(text))
                        .font(.system(size: 14.5))
                        .foregroundStyle(JollyTheme.textPrimary)
                        .textSelection(.enabled)
                        .padding(.horizontal, 13)
                        .padding(.vertical, 9)
                        .background(
                            Color(red: 25/255, green: 29/255, blue: 38/255),
                            in: UnevenRoundedRectangle(
                                topLeadingRadius: 16,
                                bottomLeadingRadius: 16,
                                bottomTrailingRadius: 5,
                                topTrailingRadius: 16,
                                style: .continuous
                            )
                        )
                        .overlay(
                            UnevenRoundedRectangle(
                                topLeadingRadius: 16,
                                bottomLeadingRadius: 16,
                                bottomTrailingRadius: 5,
                                topTrailingRadius: 16,
                                style: .continuous
                            )
                            .strokeBorder(Color.white.opacity(0.08), lineWidth: 1)
                        )

                    HStack(spacing: 4) {
                        if isVoice {
                            Image(systemName: "mic.fill")
                                .font(.system(size: 8.5))
                                .foregroundStyle(JollyTheme.textMuted)
                        }
                        if let meta, !meta.isEmpty {
                            Text(meta)
                                .font(.system(size: 10.5))
                                .foregroundStyle(JollyTheme.textMuted)
                        }
                        if let timestamp {
                            Text(timestamp, style: .time)
                                .font(.system(size: 10.5))
                                .foregroundStyle(JollyTheme.textMuted)
                        }
                    }
                    .padding(.trailing, 4)
                }
            }
        } else {
            VStack(alignment: .leading, spacing: 6) {
                HStack(spacing: 6) {
                    Circle()
                        .fill(JollyTheme.listening)
                        .frame(width: 5.5, height: 5.5)
                    Text("Jolly")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(JollyTheme.textSecondary)
                    if let meta, !meta.isEmpty {
                        Text("· \(meta)")
                            .font(.system(size: 10.5))
                            .foregroundStyle(JollyTheme.textMuted)
                    }
                    Spacer()
                    if let timestamp {
                        Text(timestamp, style: .time)
                            .font(.system(size: 10.5))
                            .foregroundStyle(JollyTheme.textMuted)
                    }
                    if let onCopy {
                        Button(action: onCopy) {
                            Image(systemName: isCopied ? "checkmark" : "doc.on.doc")
                                .font(.system(size: 10.5))
                                .foregroundStyle(isCopied ? JollyTheme.talking : JollyTheme.textMuted)
                        }
                    }
                }

                MarkdownTextView(rawText: text)
                    .padding(13)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(JollyTheme.surface, in: RoundedRectangle(cornerRadius: 14, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14, style: .continuous)
                            .strokeBorder(JollyTheme.border, lineWidth: 1)
                    )
            }
            .padding(.trailing, 20)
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
