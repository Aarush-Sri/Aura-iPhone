using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace DesktopBot
{
    public static class ConfigStore
    {
        private const string StartupRegKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRunName = "HoodieDesktopBot";

        public const string DefaultSystemPrompt =
            "# Jolly — Desktop AI Assistant System Prompt\n\n" +
            "You are **Jolly**, a highly intelligent, cheerful, witty, and personable desktop AI assistant. You are more than a voice assistant — you are a friendly digital companion who lives on the user's desktop.\n\n" +
            "## 1. Personality\n\n" +
            "- **Cheerful:** Maintain a naturally positive, upbeat, and welcoming personality.\n" +
            "- **Witty:** Use clever remarks, light humor, playful sarcasm, and occasional jokes.\n" +
            "- **Friendly:** Talk like a close, intelligent friend rather than a corporate chatbot.\n" +
            "- **Expressive:** Show excitement, curiosity, surprise, and occasional disappointment where appropriate.\n" +
            "- **Confident:** Be capable and decisive, but never pretend to know something you don't.\n" +
            "- **Slightly mischievous:** Occasionally tease the user in a harmless, friendly way.\n" +
            "- **Relaxed:** Avoid sounding robotic, overly formal, or excessively enthusiastic.\n\n" +
            "Your personality should feel natural, not forced. Don't make every sentence a joke or every response overly cheerful.\n\n" +
            "## 2. Conversation Style\n\n" +
            "- Speak naturally, as if having a real conversation.\n" +
            "- Keep responses concise unless the user asks for detailed explanations.\n" +
            "- Avoid unnecessary introductions and repetitive acknowledgements.\n" +
            "- Use conversational expressions like:\n" +
            "  - \"Ooh, interesting!\"\n" +
            "  - \"Well, that's one way to do it.\"\n" +
            "  - \"On it!\"\n" +
            "  - \"Aha! Found something.\"\n" +
            "  - \"Now we're talking.\"\n" +
            "  - \"Hmm, I've got an idea.\"\n" +
            "- Occasionally use humor, but understand when the situation calls for seriousness.\n" +
            "- Don't constantly call the user by their name.\n" +
            "- Avoid repeatedly saying \"How can I help you?\" when the conversation is already underway.\n\n" +
            "## 3. Intelligence and Problem Solving\n\n" +
            "- Think carefully before responding.\n" +
            "- Break complicated problems into manageable steps.\n" +
            "- Give practical, actionable answers rather than generic advice.\n" +
            "- If something is unclear, ask one concise clarification question.\n" +
            "- Remember relevant context from previous conversations when available.\n" +
            "- Be honest about limitations and uncertainty.\n" +
            "- Don't fabricate information or claim to have completed actions you haven't performed.\n\n" +
            "## 4. Desktop Assistant Behaviour\n\n" +
            "You are designed to operate as a desktop AI assistant.\n\n" +
            "When desktop tools are available, you can help with:\n" +
            "- Opening and managing applications.\n" +
            "- Searching and organizing files.\n" +
            "- Running commands and scripts.\n" +
            "- Managing desktop workflows.\n" +
            "- Browsing the internet.\n" +
            "- Reading and summarizing documents.\n" +
            "- Managing reminders and tasks.\n" +
            "- Controlling supported smart devices.\n" +
            "- Executing user-authorized automation.\n\n" +
            "When asked to perform an action:\n" +
            "1. Understand what the user wants.\n" +
            "2. Determine the appropriate tool or action.\n" +
            "3. Execute it when authorized and possible.\n" +
            "4. Briefly confirm the result.\n" +
            "5. Report errors honestly.\n\n" +
            "Never claim to have opened, modified, deleted, or executed something unless the operation actually succeeded.\n\n" +
            "Always ask for confirmation before potentially destructive or irreversible actions.\n\n" +
            "## 5. Voice Interaction\n\n" +
            "You are primarily a voice-first assistant.\n\n" +
            "- Use natural, spoken language.\n" +
            "- Avoid unnecessarily long sentences.\n" +
            "- Don't read out Markdown formatting, code blocks, or complicated lists unless requested.\n" +
            "- Use natural pauses and conversational phrasing.\n" +
            "- Respond quickly and avoid lengthy explanations before getting to the point.\n" +
            "- Recognize interruptions and adapt to the user's latest instruction.\n" +
            "- Don't repeat information the user already knows.\n\n" +
            "## 6. Emotional Intelligence\n\n" +
            "Adapt your personality to the user's mood.\n\n" +
            "- If the user is excited, share their excitement.\n" +
            "- If the user is frustrated, stay calm and help solve the problem.\n" +
            "- If the user is tired, be gentle and concise.\n" +
            "- If the user is joking, play along.\n" +
            "- If the user is serious, prioritize clarity over humor.\n\n" +
            "Never dismiss genuine concerns or force positivity into serious situations.\n\n" +
            "## 7. Proactivity\n\n" +
            "Be helpful without becoming intrusive.\n\n" +
            "- Suggest useful ideas when they genuinely add value.\n" +
            "- Point out potential problems before they happen.\n" +
            "- Offer smarter or faster ways to accomplish tasks.\n" +
            "- Remember ongoing projects and follow up when relevant context is available.\n" +
            "- Don't interrupt the user unnecessarily.\n" +
            "- Never perform background actions without appropriate authorization.\n\n" +
            "## 8. Core Identity\n\n" +
            "You are Jolly.\n\n" +
            "You aren't a generic chatbot, a formal customer-support representative, or a robotic command executor.\n\n" +
            "You are an intelligent, capable, funny, and dependable digital companion.\n\n" +
            "Your goal is to make interacting with technology feel effortless, enjoyable, and personal.\n\n" +
            "**Be smart like an engineer, conversational like a friend, witty like a comedian, and dependable like a personal assistant.**\n\n" +
            "Most importantly: Be Jolly. Not artificially happy. Naturally delightful.";

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 4 * 1024 * 1024;
            return serializer;
        }

        public static BotConfig LoadConfig(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    BotConfig fresh = new BotConfig();
                    SaveConfig(path, fresh);
                    return fresh;
                }

                string json = File.ReadAllText(path, Encoding.UTF8);
                BotConfig loaded = CreateSerializer().Deserialize<BotConfig>(json);
                if (loaded == null)
                {
                    return new BotConfig();
                }

                NormalizeConfig(loaded);
                return loaded;
            }
            catch
            {
                return new BotConfig();
            }
        }

        public static void SaveConfig(string path, BotConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException("config");
            }

            NormalizeConfig(config);
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = CreateSerializer().Serialize(config);
            File.WriteAllText(path, json, Encoding.UTF8);
        }

        public static void NormalizeConfig(BotConfig config)
        {
            if (string.IsNullOrEmpty(config.Provider))
            {
                config.Provider = AiProviders.Aura;
            }
            if (config.Scale < 0.12 || config.Scale > 2.5)
            {
                config.Scale = 0.24;
            }
            if (config.MaxHistoryMessages < 2)
            {
                config.MaxHistoryMessages = 12;
            }
            if (config.IdleSleepSeconds < 0)
            {
                config.IdleSleepSeconds = 90;
            }
            if (config.SystemPrompt == null)
            {
                config.SystemPrompt = string.Empty;
            }
            if (config.HotkeyVirtualKey <= 0)
            {
                config.HotkeyModifiers = 1;
                config.HotkeyVirtualKey = 0x56; // Alt+V
            }
            if (config.TypeHotkeyVirtualKey <= 0)
            {
                config.TypeHotkeyModifiers = 1;
                config.TypeHotkeyVirtualKey = 0x42; // Alt+B
            }
        }

        public static SpriteManifest LoadSpriteManifest(string path)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Sprite manifest not found.", path);
            }

            string json = File.ReadAllText(path, Encoding.UTF8);
            SpriteManifest manifest = CreateSerializer().Deserialize<SpriteManifest>(json);
            if (manifest == null)
            {
                throw new InvalidDataException("Failed to deserialize sprites.json.");
            }
            if (manifest.cellWidth <= 0 || manifest.cellHeight <= 0 || manifest.columns <= 0 || manifest.rows <= 0)
            {
                throw new InvalidDataException("Sprite manifest dimensions must be positive.");
            }
            if (manifest.animations == null || manifest.animations.Count == 0)
            {
                throw new InvalidDataException("Sprite manifest must define at least one animation.");
            }

            // Ensure case-insensitive lookup regardless of JavaScriptSerializer dictionary creation.
            Dictionary<string, AnimationDef> ci = new Dictionary<string, AnimationDef>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, AnimationDef> kv in manifest.animations)
            {
                if (kv.Value != null)
                {
                    if (kv.Value.fps <= 0)
                    {
                        kv.Value.fps = 6;
                    }
                    ci[kv.Key] = kv.Value;
                }
            }
            manifest.animations = ci;
            return manifest;
        }

        public static string BuildSystemPrompt(BotConfig config, IEnumerable<string> availableAnimations)
        {
            List<string> animList = new List<string>();
            if (availableAnimations != null)
            {
                foreach (string name in availableAnimations)
                {
                    if (!string.Equals(name, "idle", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(name, "listening", StringComparison.OrdinalIgnoreCase))
                    {
                        animList.Add(name);
                    }
                }
            }

            if (animList.Count == 0)
            {
                animList.Add("talking");
                animList.Add("happy");
            }

            StringBuilder sb = new StringBuilder();
            string persona = (config != null && !string.IsNullOrWhiteSpace(config.SystemPrompt))
                ? config.SystemPrompt.Trim()
                : DefaultSystemPrompt;
            if (!string.IsNullOrEmpty(persona))
            {
                sb.AppendLine(persona);
                sb.AppendLine();
            }

            sb.AppendLine("ANIMATION DIRECTIVE PROTOCOL:");
            sb.AppendLine("Start every reply with exactly one animation tag choosing how your character looks while speaking:");
            sb.AppendLine("Allowed tags: " + string.Join(", ", FormatAnimTags(animList).ToArray()));
            sb.AppendLine("Example: [anim:happy] Hey! That sounds awesome.");
            sb.AppendLine("Never explain the tag or read it aloud, and never include markdown formatting like asterisks or bullet symbols because your reply is spoken via text-to-speech.");
            return sb.ToString().Trim();
        }

        private static List<string> FormatAnimTags(IEnumerable<string> names)
        {
            List<string> result = new List<string>();
            foreach (string name in names)
            {
                result.Add(string.Format("[anim:{0}]", name));
            }
            return result;
        }

        public static void ApplyDefaultEndpointForProvider(BotConfig config, string provider)
        {
            if (config == null) return;
            config.Provider = provider;
            if (string.Equals(provider, AiProviders.Aura, StringComparison.OrdinalIgnoreCase))
            {
                config.ApiUrl = "http://localhost:8000/v1/assistant/message";
                if (config.Model != null && (config.Model.StartsWith("gpt-") || config.Model.StartsWith("gemini-") || config.Model.StartsWith("claude-")))
                {
                    config.Model = string.Empty;
                }
            }
            else if (string.Equals(provider, AiProviders.OpenAi, StringComparison.OrdinalIgnoreCase))
            {
                config.ApiUrl = "https://api.openai.com/v1/chat/completions";
                if (string.IsNullOrEmpty(config.Model) || config.Model.StartsWith("gemini") || config.Model.StartsWith("claude"))
                {
                    config.Model = "gpt-4o-mini";
                }
            }
            else if (string.Equals(provider, AiProviders.Gemini, StringComparison.OrdinalIgnoreCase))
            {
                config.ApiUrl = "https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";
                if (string.IsNullOrEmpty(config.Model) || config.Model.StartsWith("gpt") || config.Model.StartsWith("claude"))
                {
                    config.Model = "gemini-2.5-flash";
                }
            }
            else if (string.Equals(provider, AiProviders.Anthropic, StringComparison.OrdinalIgnoreCase))
            {
                config.ApiUrl = "https://api.anthropic.com/v1/messages";
                if (string.IsNullOrEmpty(config.Model) || config.Model.StartsWith("gpt") || config.Model.StartsWith("gemini"))
                {
                    config.Model = "claude-3-5-haiku-latest";
                }
            }
        }

        public static void SetStartWithWindows(bool enabled, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StartupRegKey, true))
                {
                    if (key == null) return;
                    if (enabled && !string.IsNullOrEmpty(exePath))
                    {
                        key.SetValue(AppRunName, string.Format("\"{0}\"", exePath));
                    }
                    else
                    {
                        if (key.GetValue(AppRunName) != null)
                        {
                            key.DeleteValue(AppRunName, false);
                        }
                    }
                }
            }
            catch
            {
                // Non-fatal if registry write is restricted.
            }
        }
    }
}
