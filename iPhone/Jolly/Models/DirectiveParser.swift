import Foundation

/// Swift port of desktop `DirectiveParser.cs`.
enum DirectiveParser {
    private static let tagRegex = try! NSRegularExpression(
        pattern: #"\[\s*(?:anim|mood|emote|action)\s*:\s*([a-zA-Z0-9_\-]+)\s*\]"#,
        options: [.caseInsensitive]
    )
    private static let whitespaceRegex = try! NSRegularExpression(pattern: #"\s{2,}"#)
    private static let multiBlankRegex = try! NSRegularExpression(pattern: #"\n{3,}"#)
    private static let markdownLinkRegex = try! NSRegularExpression(pattern: #"\[([^\]]+)\]\([^)]+\)"#)
    private static let codeFenceRegex = try! NSRegularExpression(pattern: #"```[a-zA-Z0-9_\-]*\r?\n?"#)
    private static let headingRegex = try! NSRegularExpression(pattern: #"^[ \t]*#{1,6}[ \t]+([^\r\n]+)$"#, options: [.anchorsMatchLines])
    private static let bulletRegex = try! NSRegularExpression(pattern: #"^[ \t]*[-*][ \t]+"#, options: [.anchorsMatchLines])
    private static let boldRegex = try! NSRegularExpression(pattern: #"\*\*([^*]+)\*\*|__([^_]+)__"#)
    private static let italicRegex = try! NSRegularExpression(pattern: #"(?<!\*)\*([^*\r\n]+)\*(?!\*)"#)
    private static let inlineCodeRegex = try! NSRegularExpression(pattern: #"`([^`\r\n]+)`"#)

    private static let aliases: [String: String] = [
        "joy": "happy", "excited": "happy", "smile": "happy", "laugh": "happy", "cheerful": "happy",
        "angry": "annoyed", "grumpy": "annoyed", "confused": "annoyed", "frustrated": "annoyed", "sad": "annoyed",
        "shocked": "surprised", "wow": "surprised", "amazed": "surprised",
        "tired": "sleepy", "yawn": "sleepy", "sleep": "sleepy",
        "think": "thinking", "ponder": "thinking", "curious": "thinking",
        "normal": "talking", "neutral": "talking", "calm": "talking", "speak": "talking", "talk": "talking"
    ]

    static func parse(
        _ rawReply: String,
        knownAnimations: Set<String> = ["idle", "listening", "thinking", "talking", "happy", "surprised", "sleepy", "annoyed"],
        defaultAnimation: String = "talking"
    ) -> ParsedReply {
        guard !rawReply.isEmpty else {
            return ParsedReply(animation: defaultAnimation, spokenText: "", rawText: "")
        }

        let ns = rawReply as NSString
        let matches = tagRegex.matches(in: rawReply, range: NSRange(location: 0, length: ns.length))
        var chosen: String?
        for match in matches where match.numberOfRanges > 1 {
            let candidate = ns.substring(with: match.range(at: 1))
            if let resolved = resolveAnimation(candidate, known: knownAnimations) {
                chosen = resolved
                break
            }
        }

        if chosen == nil {
            chosen = inferFromTone(rawReply, known: knownAnimations) ?? defaultAnimation
        }

        let withoutTags = replace(rawReply, regex: tagRegex, with: " ")
        return ParsedReply(
            animation: chosen ?? defaultAnimation,
            spokenText: cleanForSpeech(withoutTags),
            rawText: rawReply
        )
    }

    static func stripControlTags(_ text: String) -> String {
        guard !text.isEmpty else { return "" }
        return replace(text, regex: tagRegex, with: "")
            .replacingOccurrences(of: "\r\n", with: "\n")
            .replacingOccurrences(of: "\r", with: "\n")
    }

    static func cleanForSpeech(_ text: String) -> String {
        guard !text.isEmpty else { return "" }
        var s = text.replacingOccurrences(of: "\r\n", with: "\n").replacingOccurrences(of: "\r", with: "\n")
        s = replace(s, regex: codeFenceRegex, with: " ")
        s = replace(s, regex: markdownLinkRegex, with: "$1")
        s = replace(s, regex: headingRegex, with: "$1")
        s = replace(s, regex: bulletRegex, with: " ")
        s = replace(s, regex: boldRegex, with: "$1$2")
        s = replace(s, regex: italicRegex, with: "$1")
        s = replace(s, regex: inlineCodeRegex, with: "$1")
        s = replace(s, regex: whitespaceRegex, with: " ")
        return s.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    static func formatForClipboard(_ text: String) -> String {
        guard !text.isEmpty else { return "" }
        var s = replace(text, regex: tagRegex, with: " ")
            .replacingOccurrences(of: "\r\n", with: "\n")
            .replacingOccurrences(of: "\r", with: "\n")
        s = replace(s, regex: markdownLinkRegex, with: "$1")
        s = replace(s, regex: headingRegex, with: "$1")
        s = replace(s, regex: bulletRegex, with: "• ")
        s = replace(s, regex: boldRegex, with: "$1$2")
        s = replace(s, regex: italicRegex, with: "$1")
        s = replace(s, regex: inlineCodeRegex, with: "$1")
        s = replace(s, regex: multiBlankRegex, with: "\n\n")
        return s.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    static func normalizeSpeechText(_ text: String) -> String {
        text
            .replacingOccurrences(of: "\u{202F}", with: " ")
            .replacingOccurrences(of: "\u{00A0}", with: " ")
            .replacingOccurrences(of: "\u{2011}", with: "-")
            .replacingOccurrences(of: "\u{2013}", with: "-")
            .replacingOccurrences(of: "\u{2014}", with: "-")
            .replacingOccurrences(of: "\u{2018}", with: "'")
            .replacingOccurrences(of: "\u{2019}", with: "'")
            .replacingOccurrences(of: "\u{201C}", with: "\"")
            .replacingOccurrences(of: "\u{201D}", with: "\"")
    }

    static func inferFromTone(_ text: String, known: Set<String>) -> String? {
        let lower = text.lowercased()
        if lower.contains("sorry") || lower.contains("error") || lower.contains("failed") ||
            lower.contains("couldn't") || lower.contains("cannot") || lower.contains("unable") {
            return resolveAnimation("annoyed", known: known)
        }
        if lower.contains("good night") || lower.contains("sleepy") || lower.contains("tired") {
            return resolveAnimation("sleepy", known: known)
        }
        if lower.contains("whoa") || lower.contains("wait what") || text.contains("?!") {
            return resolveAnimation("surprised", known: known)
        }
        if lower.contains("awesome") || lower.contains("great") || lower.contains("happy") ||
            lower.contains("welcome") || lower.contains("haha") || text.contains("!") {
            return resolveAnimation("happy", known: known)
        }
        if text.trimmingCharacters(in: .whitespacesAndNewlines).hasSuffix("?") {
            return resolveAnimation("thinking", known: known)
        }
        return nil
    }

    static func resolveAnimation(_ candidate: String, known: Set<String>) -> String? {
        let trimmed = candidate.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard !trimmed.isEmpty else { return nil }
        if known.isEmpty { return trimmed }
        if let match = known.first(where: { $0.caseInsensitiveCompare(trimmed) == .orderedSame }) {
            return match
        }
        if let alias = aliases[trimmed],
           let match = known.first(where: { $0.caseInsensitiveCompare(alias) == .orderedSame }) {
            return match
        }
        return nil
    }

    private static func replace(_ input: String, regex: NSRegularExpression, with template: String) -> String {
        let range = NSRange(location: 0, length: (input as NSString).length)
        return regex.stringByReplacingMatches(in: input, range: range, withTemplate: template)
    }
}
