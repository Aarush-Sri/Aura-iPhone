using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace DesktopBot
{
    public static class DirectiveParser
    {
        private static readonly Regex TagRegex = new Regex(
            @"\[\s*(?:anim|mood|emote|action)\s*:\s*([a-zA-Z0-9_\-]+)\s*\]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WhitespaceRegex = new Regex(
            @"\s{2,}",
            RegexOptions.Compiled);

        private static readonly Regex MultiBlankLineRegex = new Regex(
            @"\n{3,}",
            RegexOptions.Compiled);

        private static readonly Regex MarkdownLinkRegex = new Regex(
            @"\[([^\]]+)\]\([^)]+\)",
            RegexOptions.Compiled);

        private static readonly Regex CodeFenceRegex = new Regex(
            @"```[a-zA-Z0-9_\-]*\r?\n?",
            RegexOptions.Compiled);

        private static readonly Regex HeadingLineRegex = new Regex(
            @"(?m)^[ \t]*#{1,6}[ \t]+([^\r\n]+)$",
            RegexOptions.Compiled);

        private static readonly Regex BulletLineRegex = new Regex(
            @"(?m)^[ \t]*[-*][ \t]+",
            RegexOptions.Compiled);

        private static readonly Regex BoldRegex = new Regex(
            @"\*\*([^*]+)\*\*|__([^_]+)__",
            RegexOptions.Compiled);

        private static readonly Regex ItalicAsteriskRegex = new Regex(
            @"(?<!\*)\*([^*\r\n]+)\*(?!\*)",
            RegexOptions.Compiled);

        private static readonly Regex InlineCodeRegex = new Regex(
            @"`([^`\r\n]+)`",
            RegexOptions.Compiled);

        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "joy", "happy" },
            { "excited", "happy" },
            { "smile", "happy" },
            { "laugh", "happy" },
            { "cheerful", "happy" },
            { "angry", "annoyed" },
            { "grumpy", "annoyed" },
            { "confused", "annoyed" },
            { "frustrated", "annoyed" },
            { "sad", "annoyed" },
            { "shocked", "surprised" },
            { "wow", "surprised" },
            { "amazed", "surprised" },
            { "tired", "sleepy" },
            { "yawn", "sleepy" },
            { "sleep", "sleepy" },
            { "think", "thinking" },
            { "ponder", "thinking" },
            { "curious", "thinking" },
            { "normal", "talking" },
            { "neutral", "talking" },
            { "calm", "talking" },
            { "speak", "talking" },
            { "talk", "talking" }
        };

        public static ParsedReply Parse(string rawReply, ICollection<string> knownAnimations, string defaultAnimation)
        {
            if (string.IsNullOrEmpty(rawReply))
            {
                return new ParsedReply(defaultAnimation ?? "talking", string.Empty, string.Empty);
            }

            string chosenAnimation = null;
            MatchCollection matches = TagRegex.Matches(rawReply);
            foreach (Match match in matches)
            {
                if (match.Success && match.Groups.Count > 1)
                {
                    string candidate = ResolveAnimation(match.Groups[1].Value, knownAnimations);
                    if (!string.IsNullOrEmpty(candidate))
                    {
                        chosenAnimation = candidate;
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(chosenAnimation))
            {
                chosenAnimation = InferFromTone(rawReply, knownAnimations) ?? defaultAnimation ?? "talking";
            }

            string cleaned = TagRegex.Replace(rawReply, " ");
            cleaned = CleanForSpeech(cleaned);

            return new ParsedReply(chosenAnimation, cleaned, rawReply);
        }

        public static string CleanForSpeech(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string s = text.Replace("\r\n", "\n").Replace("\r", "\n");
            s = CodeFenceRegex.Replace(s, " ");
            s = MarkdownLinkRegex.Replace(s, "$1");
            s = HeadingLineRegex.Replace(s, "$1");
            s = BulletLineRegex.Replace(s, " ");
            s = BoldRegex.Replace(s, "$1$2");
            s = ItalicAsteriskRegex.Replace(s, "$1");
            s = InlineCodeRegex.Replace(s, "$1");
            s = WhitespaceRegex.Replace(s, " ").Trim();
            return s;
        }

        public static string FormatForDisplay(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string s = TagRegex.Replace(text, " ");
            s = s.Replace("\r\n", "\n").Replace("\r", "\n");
            s = CodeFenceRegex.Replace(s, string.Empty);
            s = MarkdownLinkRegex.Replace(s, "$1");
            s = HeadingLineRegex.Replace(s, "**$1**");
            s = BulletLineRegex.Replace(s, "• ");
            s = ItalicAsteriskRegex.Replace(s, "$1");
            s = MultiBlankLineRegex.Replace(s, "\n\n");

            string[] lines = s.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i] = Regex.Replace(lines[i].Trim(), @" {2,}", " ");
            }
            return string.Join("\n", lines).Trim();
        }

        public static string StripControlTags(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return TagRegex.Replace(text, string.Empty).Replace("\r\n", "\n").Replace("\r", "\n");
        }

        public static string FormatForClipboard(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string s = TagRegex.Replace(text, " ");
            s = s.Replace("\r\n", "\n").Replace("\r", "\n");
            s = MarkdownLinkRegex.Replace(s, "$1");
            s = HeadingLineRegex.Replace(s, "$1");
            s = BulletLineRegex.Replace(s, "• ");
            s = BoldRegex.Replace(s, "$1$2");
            s = ItalicAsteriskRegex.Replace(s, "$1");
            s = InlineCodeRegex.Replace(s, "$1");
            s = MultiBlankLineRegex.Replace(s, "\n\n");
            return s.Trim();
        }

        public static string InferFromTone(string text, ICollection<string> knownAnimations)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string lower = text.ToLowerInvariant();

            if (lower.Contains("sorry") || lower.Contains("error") || lower.Contains("failed") ||
                lower.Contains("couldn't") || lower.Contains("cannot") || lower.Contains("unable"))
            {
                return ResolveAnimation("annoyed", knownAnimations);
            }
            if (lower.Contains("good night") || lower.Contains("sleepy") || lower.Contains("tired"))
            {
                return ResolveAnimation("sleepy", knownAnimations);
            }
            if (lower.Contains("whoa") || lower.Contains("wait what") || text.Contains("?!"))
            {
                return ResolveAnimation("surprised", knownAnimations);
            }
            if (lower.Contains("awesome") || lower.Contains("great") || lower.Contains("happy") ||
                lower.Contains("welcome") || lower.Contains("haha") || text.Contains("!"))
            {
                return ResolveAnimation("happy", knownAnimations);
            }
            if (text.TrimEnd().EndsWith("?"))
            {
                return ResolveAnimation("thinking", knownAnimations);
            }
            return null;
        }

        public static string TruncateDisplayText(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string clean = WhitespaceRegex.Replace(text.Replace("\r", " ").Replace("\n", " "), " ").Trim();
            if (maxChars <= 3 || clean.Length <= maxChars) return clean;

            int cut = clean.LastIndexOf(' ', maxChars - 3);
            if (cut < maxChars / 2)
            {
                cut = maxChars - 3;
            }
            return clean.Substring(0, cut).TrimEnd('.', ',', ';', ':') + "...";
        }

        public static string ResolveAnimation(string candidate, ICollection<string> knownAnimations)
        {
            if (string.IsNullOrEmpty(candidate))
            {
                return null;
            }

            string trimmed = candidate.Trim().ToLowerInvariant();
            if (knownAnimations == null || knownAnimations.Count == 0)
            {
                return trimmed;
            }

            foreach (string known in knownAnimations)
            {
                if (string.Equals(known, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return known;
                }
            }

            string mapped;
            if (Aliases.TryGetValue(trimmed, out mapped))
            {
                foreach (string known in knownAnimations)
                {
                    if (string.Equals(known, mapped, StringComparison.OrdinalIgnoreCase))
                    {
                        return known;
                    }
                }
            }

            return null;
        }
    }
}
