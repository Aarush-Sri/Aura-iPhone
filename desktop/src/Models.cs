using System;
using System.Collections.Generic;

namespace DesktopBot
{
    public enum BotState
    {
        Idle,
        Listening,
        Thinking,
        Talking
    }

    public static class AiProviders
    {
        public const string Aura = "aura";
        public const string OpenAi = "openai";
        public const string Gemini = "gemini";
        public const string Anthropic = "anthropic";
        public const string Custom = "custom";
    }

    public class AnimationDef
    {
        public int row { get; set; }
        public int frames { get; set; }
        public int[] frameSequence { get; set; }
        public double fps { get; set; }
        public bool loop { get; set; }
        public string description { get; set; }

        public AnimationDef()
        {
            fps = 6;
            loop = true;
            description = string.Empty;
        }
    }

    public class SpriteManifest
    {
        public string sheetPath { get; set; }
        public int cellWidth { get; set; }
        public int cellHeight { get; set; }
        public int columns { get; set; }
        public int rows { get; set; }
        public double defaultScale { get; set; }
        public Dictionary<string, AnimationDef> animations { get; set; }

        public SpriteManifest()
        {
            sheetPath = "..\\ANI\\hoodie_bot_sprite_sheet.png";
            cellWidth = 424;
            cellHeight = 380;
            columns = 6;
            rows = 6;
            defaultScale = 0.42;
            animations = new Dictionary<string, AnimationDef>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public class BotConfig
    {
        public string Provider { get; set; }
        public string ApiUrl { get; set; }
        public string ApiKey { get; set; }
        public string Model { get; set; }
        public string SystemPrompt { get; set; }
        public bool AlwaysOnTop { get; set; }
        public bool ShowInTaskbar { get; set; }
        public bool ShowSubtitles { get; set; }
        public double Scale { get; set; }
        public double WindowLeft { get; set; }
        public double WindowTop { get; set; }
        public int HotkeyModifiers { get; set; }
        public int HotkeyVirtualKey { get; set; }
        public int TypeHotkeyModifiers { get; set; }
        public int TypeHotkeyVirtualKey { get; set; }
        public int MaxHistoryMessages { get; set; }
        public bool StartWithWindows { get; set; }
        public int IdleSleepSeconds { get; set; }
        public bool AlertsEnabled { get; set; }

        public BotConfig()
        {
            Provider = AiProviders.Aura;
            ApiUrl = "http://localhost:8000/v1/assistant/message";
            ApiKey = string.Empty;
            Model = string.Empty;
            SystemPrompt = ConfigStore.DefaultSystemPrompt;
            AlwaysOnTop = true;
            ShowInTaskbar = false;
            ShowSubtitles = true;
            Scale = 0.24;
            WindowLeft = -1;
            WindowTop = -1;
            HotkeyModifiers = 1; // MOD_ALT
            HotkeyVirtualKey = 0x56; // 'V'
            TypeHotkeyModifiers = 1; // MOD_ALT
            TypeHotkeyVirtualKey = 0x42; // 'B' (Typing)
            MaxHistoryMessages = 12;
            StartWithWindows = false;
            IdleSleepSeconds = 120;
            AlertsEnabled = true;
        }
    }

    public class ChatTurn
    {
        public string Role { get; set; }
        public string Content { get; set; }

        public ChatTurn()
        {
            Role = string.Empty;
            Content = string.Empty;
        }

        public ChatTurn(string role, string content)
        {
            Role = role;
            Content = content;
        }
    }

    public class ParsedReply
    {
        public string Animation { get; set; }
        public string SpokenText { get; set; }
        public string RawText { get; set; }

        public ParsedReply(string animation, string spokenText, string rawText)
        {
            Animation = animation;
            SpokenText = spokenText;
            RawText = rawText;
        }
    }
}
