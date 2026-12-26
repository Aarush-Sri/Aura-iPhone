import SwiftUI

/// Minimal obsidian dark-mode Markdown renderer matching desktop `MarkdownRenderer` in `UiTheme.cs`.
struct MarkdownTextView: View {
    let rawText: String

    private enum Block: Identifiable {
        case heading(id: Int, level: Int, text: String)
        case paragraph(id: Int, text: String)
        case bullet(id: Int, indent: Int, text: String)
        case numbered(id: Int, indent: Int, marker: String, text: String)
        case quote(id: Int, text: String)
        case code(id: Int, lang: String, content: String)
        case rule(id: Int)

        var id: Int {
            switch self {
            case .heading(let id, _, _),
                 .paragraph(let id, _),
                 .bullet(let id, _, _),
                 .numbered(let id, _, _, _),
                 .quote(let id, _),
                 .code(let id, _, _),
                 .rule(let id):
                return id
            }
        }
    }

    var body: some View {
        let blocks = parseBlocks(DirectiveParser.stripControlTags(rawText))
        VStack(alignment: .leading, spacing: 7) {
            ForEach(blocks) { block in
                switch block {
                case .heading(_, let level, let text):
                    inlineText(text, color: JollyTheme.textPrimary)
                        .font(.system(size: level == 1 ? 16 : (level == 2 ? 15 : 14), weight: .semibold))
                        .padding(.top, 4)

                case .paragraph(_, let text):
                    inlineText(text, color: JollyTheme.bodyText)
                        .font(.system(size: 14))
                        .lineSpacing(3.5)

                case .bullet(_, let indent, let text):
                    HStack(alignment: .top, spacing: 8) {
                        Text("•")
                            .foregroundStyle(JollyTheme.textMuted)
                            .font(.system(size: 14))
                        inlineText(text, color: JollyTheme.bodyText)
                            .font(.system(size: 14))
                            .lineSpacing(3)
                    }
                    .padding(.leading, CGFloat(indent * 12))

                case .numbered(_, let indent, let marker, let text):
                    HStack(alignment: .top, spacing: 7) {
                        Text(marker)
                            .foregroundStyle(JollyTheme.textMuted)
                            .font(.system(size: 13.5, design: .monospaced))
                            .frame(minWidth: 20, alignment: .leading)
                        inlineText(text, color: JollyTheme.bodyText)
                            .font(.system(size: 14))
                            .lineSpacing(3)
                    }
                    .padding(.leading, CGFloat(indent * 12))

                case .quote(_, let text):
                    HStack(alignment: .top, spacing: 10) {
                        Rectangle()
                            .fill(JollyTheme.quoteBar)
                            .frame(width: 2)
                        inlineText(text, color: JollyTheme.quoteText)
                            .font(.system(size: 13.5))
                            .lineSpacing(3)
                    }
                    .padding(.vertical, 2)

                case .code(_, let lang, let content):
                    VStack(alignment: .leading, spacing: 5) {
                        if !lang.isEmpty {
                            Text(lang)
                                .font(.system(size: 10.5, weight: .medium))
                                .foregroundStyle(JollyTheme.textMuted)
                        }
                        ScrollView(.horizontal, showsIndicators: false) {
                            Text(content)
                                .font(.system(size: 12.2, design: .monospaced))
                                .foregroundStyle(JollyTheme.codeFg)
                                .textSelection(.enabled)
                        }
                    }
                    .padding(.horizontal, 11)
                    .padding(.vertical, 9)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(JollyTheme.codeBlockBg, in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                    .overlay(
                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                            .strokeBorder(JollyTheme.codeBlockBorder, lineWidth: 1)
                    )

                case .rule:
                    Rectangle()
                        .fill(JollyTheme.divider)
                        .frame(height: 1)
                        .padding(.vertical, 4)
                }
            }
        }
        .textSelection(.enabled)
    }

    private func inlineText(_ text: String, color: Color) -> Text {
        if let attributed = try? AttributedString(markdown: text, options: .init(interpretedSyntax: .inlineOnlyPreservingWhitespace)) {
            return Text(attributed).foregroundColor(color)
        }
        return Text(text).foregroundColor(color)
    }

    private func parseBlocks(_ source: String) -> [Block] {
        let lines = source.trimmingCharacters(in: .newlines).components(separatedBy: "\n")
        var result: [Block] = []
        var nextId = 0
        var paragraph: [String] = []
        var quote: [String] = []
        var code: [String] = []
        var inCode = false
        var codeLang = ""

        func flushParagraph() {
            guard !paragraph.isEmpty else { return }
            result.append(.paragraph(id: nextId, text: paragraph.joined(separator: "\n")))
            nextId += 1
            paragraph.removeAll()
        }

        func flushQuote() {
            guard !quote.isEmpty else { return }
            result.append(.quote(id: nextId, text: quote.joined(separator: "\n")))
            nextId += 1
            quote.removeAll()
        }

        func flushCode() {
            result.append(.code(id: nextId, lang: codeLang, content: code.joined(separator: "\n")))
            nextId += 1
            code.removeAll()
            codeLang = ""
        }

        for raw in lines {
            let trimmed = raw.trimmingCharacters(in: .whitespaces)
            if trimmed.hasPrefix("```") {
                flushParagraph(); flushQuote()
                if inCode {
                    inCode = false
                    flushCode()
                } else {
                    inCode = true
                    codeLang = String(trimmed.dropFirst(3)).trimmingCharacters(in: .whitespaces)
                }
                continue
            }
            if inCode {
                code.append(raw)
                continue
            }
            if trimmed.isEmpty {
                flushParagraph(); flushQuote()
                continue
            }
            if trimmed.count >= 3, trimmed.allSatisfy({ $0 == "-" || $0 == "*" || $0 == "_" }) {
                flushParagraph(); flushQuote()
                result.append(.rule(id: nextId))
                nextId += 1
                continue
            }
            if trimmed.hasPrefix("#") {
                let hashes = trimmed.prefix(while: { $0 == "#" })
                if hashes.count <= 6, trimmed.dropFirst(hashes.count).hasPrefix(" ") {
                    flushParagraph(); flushQuote()
                    let text = String(trimmed.dropFirst(hashes.count + 1)).trimmingCharacters(in: .whitespaces)
                    result.append(.heading(id: nextId, level: hashes.count, text: text))
                    nextId += 1
                    continue
                }
            }
            if trimmed.hasPrefix(">") {
                flushParagraph()
                let content = String(trimmed.dropFirst()).trimmingCharacters(in: .whitespaces)
                quote.append(content)
                continue
            }
            flushQuote()

            let leadingSpaces = raw.prefix(while: { $0 == " " || $0 == "\t" }).replacingOccurrences(of: "\t", with: "  ").count
            let indent = min(3, leadingSpaces / 2)

            if trimmed.hasPrefix("- ") || trimmed.hasPrefix("* ") || trimmed.hasPrefix("• ") {
                flushParagraph()
                result.append(.bullet(id: nextId, indent: indent, text: String(trimmed.dropFirst(2))))
                nextId += 1
                continue
            }
            if let dot = trimmed.firstIndex(of: "."), dot != trimmed.startIndex,
               trimmed[..<dot].allSatisfy(\.isNumber),
               trimmed.index(after: dot) < trimmed.endIndex,
               trimmed[trimmed.index(after: dot)] == " " {
                flushParagraph()
                let num = String(trimmed[...dot])
                let rest = String(trimmed[trimmed.index(dot, offsetBy: 2)...])
                result.append(.numbered(id: nextId, indent: indent, marker: num, text: rest))
                nextId += 1
                continue
            }
            paragraph.append(trimmed)
        }

        if inCode && !code.isEmpty { flushCode() }
        flushQuote()
        flushParagraph()
        return result
    }
}
