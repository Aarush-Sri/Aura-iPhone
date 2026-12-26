using System;
using System.Collections.Generic;
using System.IO;
using DesktopBot;

namespace DesktopBot.Tests
{
    internal static class BotUnitTests
    {
        private static int _passed;
        private static int _failed;

        private static void AssertTrue(bool condition, string name)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name);
            }
        }

        private static void AssertEqual(string expected, string actual, string name)
        {
            if (string.Equals(expected, actual, StringComparison.Ordinal))
            {
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine(string.Format("[FAIL] {0} | Expected: '{1}' | Actual: '{2}'", name, expected, actual));
            }
        }

        private static void AssertEqualInt(int expected, int actual, string name)
        {
            if (expected == actual)
            {
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine(string.Format("[FAIL] {0} | Expected: {1} | Actual: {2}", name, expected, actual));
            }
        }

        public static int Main(string[] args)
        {
            try
            {
                TestDirectiveParser();
                TestSpriteGridMath();
                TestConfigAndManifest();
                TestCloudAiJsonBuildersAndParsers();
                TestHotkeysAndEnvHelpers();
                TestAuraVoiceHelpers();
                TestAuraAlertHelpers();
                TestUiThemeHelpers();
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] Unhandled exception: " + ex);
            }

            Console.WriteLine();
            Console.WriteLine(string.Format("Summary: {0} passed, {1} failed", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void TestDirectiveParser()
        {
            string[] known = new string[] { "idle", "listening", "thinking", "talking", "happy", "surprised", "sleepy", "annoyed" };

            ParsedReply p1 = DirectiveParser.Parse("[anim:happy] Hey there! Great to see you.", known, "talking");
            AssertEqual("happy", p1.Animation, "DirectiveParser exact tag match");
            AssertEqual("Hey there! Great to see you.", p1.SpokenText, "DirectiveParser strips leading tag");

            ParsedReply p2 = DirectiveParser.Parse("[MOOD:Confused] Wait, what did you mean?", known, "talking");
            AssertEqual("annoyed", p2.Animation, "DirectiveParser alias resolution case-insensitive");
            AssertEqual("Wait, what did you mean?", p2.SpokenText, "DirectiveParser strips mood alias tag");

            ParsedReply p3 = DirectiveParser.Parse("[anim:unknown_xyz] Hello [anim:surprised] world!", known, "talking");
            AssertEqual("surprised", p3.Animation, "DirectiveParser skips unknown tag and picks valid tag");
            AssertEqual("Hello world!", p3.SpokenText, "DirectiveParser strips all tags and collapses spaces");

            ParsedReply p4 = DirectiveParser.Parse("Just plain text without tags.", known, "talking");
            AssertEqual("talking", p4.Animation, "DirectiveParser falls back to default when no tag present");
            AssertEqual("Just plain text without tags.", p4.SpokenText, "DirectiveParser keeps plain text intact");

            ParsedReply pToneHappy = DirectiveParser.Parse("AC set to 22!", known, "talking");
            AssertEqual("happy", pToneHappy.Animation, "DirectiveParser infers happy from exclamation");

            ParsedReply pToneAnnoyed = DirectiveParser.Parse("Sorry, I couldn't reach that server.", known, "talking");
            AssertEqual("annoyed", pToneAnnoyed.Animation, "DirectiveParser infers annoyed from error wording");

            ParsedReply pToneThink = DirectiveParser.Parse("Which room should I set?", known, "talking");
            AssertEqual("thinking", pToneThink.Animation, "DirectiveParser infers thinking from question");

            ParsedReply p5 = DirectiveParser.Parse(string.Empty, known, "talking");
            AssertEqual("talking", p5.Animation, "DirectiveParser handles empty reply");
            AssertEqual(string.Empty, p5.SpokenText, "DirectiveParser empty spoken text");

            AssertEqual("Short text", DirectiveParser.TruncateDisplayText("Short text", 50), "TruncateDisplayText preserves short text");
            string longText = "This is a much longer response from the assistant that should be cut cleanly at a word boundary.";
            string truncated = DirectiveParser.TruncateDisplayText(longText, 45);
            AssertTrue(truncated.Length <= 45 && truncated.EndsWith("..."), "TruncateDisplayText cuts cleanly with ellipsis");

            ParsedReply pMd = DirectiveParser.Parse("[anim:happy] **Hello!** Run `build.ps1` via [Docs](https://example.com).", known, "talking");
            AssertEqual("Hello! Run build.ps1 via Docs.", pMd.SpokenText, "DirectiveParser.Parse strips markdown for TTS speech");

            string formattedDisplay = DirectiveParser.FormatForDisplay("[anim:happy] # Status\n\n- **First** item\n- `second` item\n\n\n\nDone!");
            AssertEqual("**Status**\n\n• **First** item\n• `second` item\n\nDone!", formattedDisplay, "FormatForDisplay preserves structure and converts bullets/headings");

            string clipboardText = DirectiveParser.FormatForClipboard("[anim:happy] # Status\n\n- **First** *item*\n- `second` [Docs](https://example.com)");
            AssertEqual("Status\n\n• First item\n• second Docs", clipboardText, "FormatForClipboard strips markdown syntax cleanly");

            string stripped = DirectiveParser.StripControlTags("[anim:happy] Line 1\r\n  - nested");
            AssertEqual(" Line 1\n  - nested", stripped, "StripControlTags preserves indentation and normalizes newlines");
        }

        private static void TestSpriteGridMath()
        {
            SpriteManifest manifest = new SpriteManifest();
            manifest.cellWidth = 424;
            manifest.cellHeight = 380;
            manifest.columns = 6;
            manifest.rows = 6;

            AnimationDef idle = new AnimationDef();
            idle.row = 2;
            idle.frames = 4;
            idle.frameSequence = new int[] { 0, 1, 2, 3 };

            SpriteRect r0 = SpriteEngine.ComputeFrameRect(manifest, idle, 0);
            AssertEqualInt(0, r0.X, "SpriteRect row 2 col 0 X");
            AssertEqualInt(760, r0.Y, "SpriteRect row 2 col 0 Y");
            AssertEqualInt(424, r0.Width, "SpriteRect width");
            AssertEqualInt(380, r0.Height, "SpriteRect height");

            SpriteRect r3 = SpriteEngine.ComputeFrameRect(manifest, idle, 3);
            AssertEqualInt(1272, r3.X, "SpriteRect row 2 col 3 X");
            AssertEqualInt(760, r3.Y, "SpriteRect row 2 col 3 Y");

            SpriteRect rWrap = SpriteEngine.ComputeFrameRect(manifest, idle, 4);
            AssertEqualInt(0, rWrap.X, "SpriteRect wraps sequence index");

            AssertEqualInt(0, SpriteEngine.MapVisemeToMouthFrame(0), "Viseme 0 maps to closed mouth");
            AssertEqualInt(1, SpriteEngine.MapVisemeToMouthFrame(1), "Viseme 1 maps to wide open mouth");
            AssertEqualInt(3, SpriteEngine.MapVisemeToMouthFrame(4), "Viseme 4 maps to tall mouth");
            AssertEqualInt(2, SpriteEngine.MapVisemeToMouthFrame(16), "Viseme 16 maps to mid mouth");
        }

        private static string FindManifestPath()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 5 && !string.IsNullOrEmpty(dir); i++)
            {
                string candidate = Path.Combine(dir, "sprites.json");
                if (File.Exists(candidate)) return candidate;
                DirectoryInfo parent = Directory.GetParent(dir.TrimEnd(Path.DirectorySeparatorChar));
                dir = parent != null ? parent.FullName : null;
            }
            return Path.Combine(Directory.GetCurrentDirectory(), "sprites.json");
        }

        private static void TestConfigAndManifest()
        {
            string manifestPath = FindManifestPath();

            SpriteManifest manifest = ConfigStore.LoadSpriteManifest(manifestPath);
            AssertEqualInt(424, manifest.cellWidth, "Workspace sprites.json cellWidth");
            AssertEqualInt(380, manifest.cellHeight, "Workspace sprites.json cellHeight");
            AssertTrue(manifest.animations.ContainsKey("idle"), "Workspace sprites.json has idle");
            AssertTrue(manifest.animations.ContainsKey("talking"), "Workspace sprites.json has talking");
            AssertTrue(manifest.animations.ContainsKey("thinking"), "Workspace sprites.json has thinking");
            AssertTrue(manifest.animations.ContainsKey("happy"), "Workspace sprites.json has happy");
            AssertTrue(manifest.animations.ContainsKey("sleepy"), "Workspace sprites.json has sleepy");
            AssertTrue(manifest.animations.ContainsKey("annoyed"), "Workspace sprites.json has annoyed");

            string tempConfig = Path.Combine(Path.GetTempPath(), "hoodiebot_test_cfg_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                BotConfig cfg = new BotConfig();
                cfg.Provider = AiProviders.Gemini;
                ConfigStore.ApplyDefaultEndpointForProvider(cfg, AiProviders.Gemini);
                cfg.ApiKey = "test-key";
                cfg.Scale = 0.55;
                ConfigStore.SaveConfig(tempConfig, cfg);

                BotConfig loaded = ConfigStore.LoadConfig(tempConfig);
                AssertEqual(AiProviders.Gemini, loaded.Provider, "ConfigStore roundtrip Provider");
                AssertEqual("test-key", loaded.ApiKey, "ConfigStore roundtrip ApiKey");
                AssertTrue(Math.Abs(loaded.Scale - 0.55) < 0.001, "ConfigStore roundtrip Scale");

                string sysPrompt = ConfigStore.BuildSystemPrompt(loaded, manifest.animations.Keys);
                AssertTrue(sysPrompt.Contains("[anim:happy]"), "BuildSystemPrompt lists happy tag");
                AssertTrue(!sysPrompt.Contains("[anim:idle]"), "BuildSystemPrompt omits idle tag");

                loaded.SystemPrompt = string.Empty;
                string fallbackSysPrompt = ConfigStore.BuildSystemPrompt(loaded, manifest.animations.Keys);
                AssertTrue(fallbackSysPrompt.Contains("Jolly"), "BuildSystemPrompt falls back to Jolly DefaultSystemPrompt when empty");
            }
            finally
            {
                if (File.Exists(tempConfig)) File.Delete(tempConfig);
            }
        }

        private static void TestCloudAiJsonBuildersAndParsers()
        {
            List<ChatTurn> history = new List<ChatTurn>();
            history.Add(new ChatTurn("user", "Hi"));
            history.Add(new ChatTurn("assistant", "[anim:happy] Hello!"));

            string openAiReq = CloudAiClient.BuildOpenAiRequestJson("gpt-4o-mini", "Sys", history, "How are you?");
            AssertTrue(openAiReq.Contains("\"model\":\"gpt-4o-mini\""), "OpenAI request includes model");
            AssertTrue(openAiReq.Contains("How are you?"), "OpenAI request includes user message");

            string openAiResp = "{\"choices\":[{\"message\":{\"content\":\"[anim:happy] Doing great!\"}}]}";
            AssertEqual("[anim:happy] Doing great!", CloudAiClient.ParseOpenAiResponseJson(openAiResp), "OpenAI response parser");

            string geminiReq = CloudAiClient.BuildGeminiRequestJson("Sys", history, "Ping");
            AssertTrue(geminiReq.Contains("\"systemInstruction\""), "Gemini request includes systemInstruction");
            AssertTrue(geminiReq.Contains("\"role\":\"model\""), "Gemini maps assistant role to model");

            string geminiResp = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"[anim:talking] Pong!\"}]}}]}";
            AssertEqual("[anim:talking] Pong!", CloudAiClient.ParseGeminiResponseJson(geminiResp), "Gemini response parser");

            string anthropicReq = CloudAiClient.BuildAnthropicRequestJson("claude-3-5-haiku-latest", "Sys", history, "Hey");
            AssertTrue(anthropicReq.Contains("\"system\":\"Sys\""), "Anthropic request includes top-level system");

            string anthropicResp = "{\"content\":[{\"type\":\"text\",\"text\":\"[anim:surprised] Whoa!\"}]}";
            AssertEqual("[anim:surprised] Whoa!", CloudAiClient.ParseAnthropicResponseJson(anthropicResp), "Anthropic response parser");

            string customReq = CloudAiClient.BuildCustomRequestJson("custom-1", "Sys", history, "Test");
            AssertTrue(customReq.Contains("\"message\":\"Test\""), "Custom request includes message");
            string customResp = "{\"reply\":\"[anim:sleepy] Yawn\"}";
            AssertEqual("[anim:sleepy] Yawn", CloudAiClient.ParseCustomResponseJson(customResp), "Custom JSON response parser");
            AssertEqual("Plain reply", CloudAiClient.ParseCustomResponseJson("Plain reply"), "Custom plain text response parser");

            AssertEqual("http://localhost:8000/v1/assistant/message", CloudAiClient.NormalizeAuraMessageUrl("http://localhost:8000"), "AURA URL appends message path");
            AssertEqual("https://aura.example.com/v1/assistant/message", CloudAiClient.NormalizeAuraMessageUrl("https://aura.example.com/v1/assistant/message/"), "AURA URL preserves full endpoint");

            string auraReq = CloudAiClient.BuildAuraRequestJson("Hello AURA", "sess_abc", "groq", "Sys");
            AssertTrue(auraReq.Contains("\"message\":\"Hello AURA\""), "AURA request includes message");
            AssertTrue(auraReq.Contains("\"session_id\":\"sess_abc\""), "AURA request includes session_id");
            AssertTrue(auraReq.Contains("\"preferred_provider\":\"groq\""), "AURA request includes preferred_provider");
            AssertTrue(auraReq.Contains("\"source\":\"windows\""), "AURA request includes source=windows");

            string auraResp = "{\"request_id\":\"req_1\",\"session_id\":\"sess_xyz\",\"reply\":\"[anim:happy] Hi there!\"}";
            string parsedSid;
            AssertEqual("[anim:happy] Hi there!", CloudAiClient.ParseAuraResponseJson(auraResp, out parsedSid), "AURA response extracts reply");
            AssertEqual("sess_xyz", parsedSid, "AURA response extracts session_id");

            string normalized = CloudAiClient.NormalizeSpeechText("Time is\u202F2026\u201111\u201130\u202F14:06");
            AssertEqual("Time is 2026-11-30 14:06", normalized, "NormalizeSpeechText replaces narrow spaces and non-breaking hyphens");

            Exception inner = new InvalidOperationException("Connection refused 127.0.0.1:8000");
            Exception outer = new Exception("An error occurred while sending the request.", inner);
            string formattedErr = CloudAiClient.FormatConnectionError("http://localhost:8000/v1/assistant/message", outer);
            AssertTrue(formattedErr.Contains("http://localhost:8000/v1/assistant/message") && formattedErr.Contains("Connection refused"), "FormatConnectionError surfaces URL and inner exception");
        }

        private static void TestHotkeysAndEnvHelpers()
        {
            BotConfig defaultCfg = new BotConfig();
            AssertEqual("Alt+B", GlobalHotkey.FormatHotkey(defaultCfg.TypeHotkeyModifiers, defaultCfg.TypeHotkeyVirtualKey), "Typing hotkey defaults to Alt+B");
            AssertTrue(!GlobalHotkey.IsHotkeyHeld(1, 0), "IsHotkeyHeld returns false for invalid vk");

            string tempEnv = Path.Combine(Path.GetTempPath(), "hoodiebot_test_env_" + Guid.NewGuid().ToString("N") + ".env");
            string testVarName = "HOODIEBOT_TEST_ENV_" + Guid.NewGuid().ToString("N");
            string prevAura = Environment.GetEnvironmentVariable("AURA_API_KEY");
            string prevOpenAi = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            string prevGemini = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            string prevAi = Environment.GetEnvironmentVariable("AI_API_KEY");
            try
            {
                File.WriteAllText(tempEnv, "# comment\n" + testVarName + "=\"dummy_value_123\"\n");
                int loadedCount = DotEnvLoader.LoadFile(tempEnv);
                AssertEqualInt(1, loadedCount, "DotEnvLoader loads variable from temp .env");
                AssertEqual("dummy_value_123", Environment.GetEnvironmentVariable(testVarName), "DotEnvLoader strips quotes and sets env var");

                Environment.SetEnvironmentVariable("AURA_API_KEY", "aura_env_123");
                Environment.SetEnvironmentVariable("OPENAI_API_KEY", "openai_env_456");
                Environment.SetEnvironmentVariable("GEMINI_API_KEY", "gemini_env_789");
                Environment.SetEnvironmentVariable("AI_API_KEY", "generic_ai_000");

                BotConfig aiEnvCfg = new BotConfig();
                aiEnvCfg.ApiKey = string.Empty;
                aiEnvCfg.Provider = AiProviders.Aura;
                AssertEqual("aura_env_123", CloudAiClient.ResolveApiKey(aiEnvCfg), "ResolveApiKey reads AURA_API_KEY from env");
                aiEnvCfg.Provider = AiProviders.OpenAi;
                AssertEqual("openai_env_456", CloudAiClient.ResolveApiKey(aiEnvCfg), "ResolveApiKey reads OPENAI_API_KEY from env");
                aiEnvCfg.Provider = AiProviders.Gemini;
                AssertEqual("gemini_env_789", CloudAiClient.ResolveApiKey(aiEnvCfg), "ResolveApiKey reads GEMINI_API_KEY from env");
                aiEnvCfg.Provider = AiProviders.Anthropic;
                AssertEqual("generic_ai_000", CloudAiClient.ResolveApiKey(aiEnvCfg), "ResolveApiKey falls back to AI_API_KEY from env");
            }
            finally
            {
                Environment.SetEnvironmentVariable(testVarName, null);
                Environment.SetEnvironmentVariable("AURA_API_KEY", prevAura);
                Environment.SetEnvironmentVariable("OPENAI_API_KEY", prevOpenAi);
                Environment.SetEnvironmentVariable("GEMINI_API_KEY", prevGemini);
                Environment.SetEnvironmentVariable("AI_API_KEY", prevAi);
                if (File.Exists(tempEnv)) File.Delete(tempEnv);
            }
        }

        private static void TestAuraVoiceHelpers()
        {
            AssertEqual(
                "ws://localhost:8000/v1/voice/ws?token=abc%20123",
                AuraVoiceClient.BuildVoiceWsUrl("http://localhost:8000/v1/assistant/message", "abc 123"),
                "BuildVoiceWsUrl converts http URL with port and escapes token");
            AssertEqual(
                "wss://aura.example.com/v1/voice/ws?token=secret",
                AuraVoiceClient.BuildVoiceWsUrl("https://aura.example.com/v1/assistant/message/", "secret"),
                "BuildVoiceWsUrl converts https URL to wss without default port");

            AuraVoiceEvent evReady = AuraVoiceClient.ParseVoiceEvent("{\"type\":\"ready\",\"session_id\":\"sess_1\"}");
            AssertEqual("ready", evReady.Type, "ParseVoiceEvent ready type");
            AssertEqual("sess_1", evReady.SessionId, "ParseVoiceEvent ready session_id");

            AuraVoiceEvent evPartial = AuraVoiceClient.ParseVoiceEvent("{\"type\":\"transcript_partial\",\"text\":\"hello\"}");
            AssertEqual("transcript_partial", evPartial.Type, "ParseVoiceEvent partial type");
            AssertEqual("hello", evPartial.Text, "ParseVoiceEvent partial text");

            AuraVoiceEvent evDelta = AuraVoiceClient.ParseVoiceEvent("{\"type\":\"text_delta\",\"delta\":\" world\"}");
            AssertEqual("text_delta", evDelta.Type, "ParseVoiceEvent delta type");
            AssertEqual(" world", evDelta.Text, "ParseVoiceEvent delta text");

            AuraVoiceEvent evTool = AuraVoiceClient.ParseVoiceEvent("{\"type\":\"tool_call\",\"name\":\"ac.set\"}");
            AssertEqual("tool_call", evTool.Type, "ParseVoiceEvent tool_call type");
            AssertEqual("ac.set", evTool.ToolName, "ParseVoiceEvent tool_call name");

            AuraVoiceEvent evErr = AuraVoiceClient.ParseVoiceEvent("{\"type\":\"error\",\"error\":\"boom\"}");
            AssertEqual("error", evErr.Type, "ParseVoiceEvent error type");
            AssertEqual("boom", evErr.Error, "ParseVoiceEvent error detail");

            var fmt16 = WinMmNative.CreatePcmFormat(16000, 1, 16);
            AssertEqualInt(32000, (int)fmt16.nAvgBytesPerSec, "PCM 16kHz mono 16-bit byte rate");
            AssertEqualInt(2, fmt16.nBlockAlign, "PCM mono 16-bit block align");

            var fmt24 = WinMmNative.CreatePcmFormat(24000, 1, 16);
            AssertEqualInt(48000, (int)fmt24.nAvgBytesPerSec, "PCM 24kHz mono 16-bit byte rate");

            byte[] silence = new byte[64];
            AssertEqualInt(0, WinMmNative.ComputeLevelPercent16Bit(silence, silence.Length), "ComputeLevelPercent16Bit silence is 0");

            byte[] loud = new byte[] { 0x00, 0x40, 0x00, 0xC0 }; // +16384, -16384
            AssertEqualInt(100, WinMmNative.ComputeLevelPercent16Bit(loud, loud.Length), "ComputeLevelPercent16Bit loud clamps to 100");
        }

        private static void TestAuraAlertHelpers()
        {
            AssertEqual(
                "ws://localhost:8000/v1/alerts/ws?token=abc%20123",
                AuraAlertClient.BuildAlertsWsUrl("http://localhost:8000/v1/assistant/message", "abc 123"),
                "BuildAlertsWsUrl converts http URL with port and escapes token");
            AssertEqual(
                "wss://aura.example.com/v1/alerts/ws?token=secret",
                AuraAlertClient.BuildAlertsWsUrl("https://aura.example.com/v1/assistant/message/", "secret"),
                "BuildAlertsWsUrl converts https URL to wss without default port");
            AssertEqual(
                "http://localhost:8000",
                AuraAlertClient.BuildHttpBaseUrl("http://localhost:8000/v1/assistant/message"),
                "BuildHttpBaseUrl strips assistant message path");
            AssertEqual(
                "http://localhost:8000",
                AuraAlertClient.BuildHttpBaseUrl(string.Empty),
                "BuildHttpBaseUrl defaults empty to localhost:8000");

            AssertEqualInt(1000, AuraAlertClient.ComputeBackoffDelayMs(0), "Alert backoff attempt 0 is 1s");
            AssertEqualInt(2000, AuraAlertClient.ComputeBackoffDelayMs(1), "Alert backoff attempt 1 is 2s");
            AssertEqualInt(4000, AuraAlertClient.ComputeBackoffDelayMs(2), "Alert backoff attempt 2 is 4s");
            AssertEqualInt(30000, AuraAlertClient.ComputeBackoffDelayMs(10), "Alert backoff caps at 30s");

            string liveJson =
                "{\"type\":\"alert\",\"alert\":{" +
                "\"alert_id\":\"alrt_a1b2c3d4e5f6\"," +
                "\"source\":\"gmail\"," +
                "\"item_key\":\"gmail:18f2a9c\"," +
                "\"priority\":\"high\"," +
                "\"kind\":\"alert\"," +
                "\"title\":\"Client meeting moved to 2 PM\"," +
                "\"body\":\"Rescheduled today's sync.\"," +
                "\"reason\":\"Time-sensitive schedule change\"," +
                "\"suggested_actions\":[{\"skill\":\"google.calendar_events\",\"label\":\"Check Calendar\",\"arguments\":{}}]," +
                "\"status\":\"pending\"," +
                "\"created_at\":\"2026-12-25T17:58:00+00:00\"," +
                "\"delivered_at\":null," +
                "\"snoozed_until\":null}}";

            AlertFrame liveFrame = AuraAlertClient.ParseAlertFrame(liveJson);
            AssertEqual("alert", liveFrame.Type, "ParseAlertFrame live type");
            AssertTrue(!liveFrame.Replayed, "ParseAlertFrame live replayed is false");
            AssertTrue(liveFrame.Alert != null, "ParseAlertFrame live alert present");
            AssertEqual("alrt_a1b2c3d4e5f6", liveFrame.Alert.AlertId, "ParseAlertFrame alert_id");
            AssertEqual("gmail", liveFrame.Alert.Source, "ParseAlertFrame source");
            AssertTrue(liveFrame.Alert.IsHighPriority && !liveFrame.Alert.IsUrgent, "ParseAlertFrame high priority flags");
            AssertEqualInt(1, liveFrame.Alert.SuggestedActions.Count, "ParseAlertFrame suggested_actions count");
            AssertEqual("Check Calendar", liveFrame.Alert.SuggestedActions[0].Label, "ParseAlertFrame action label");

            string replayJson =
                "{\"type\":\"alert\",\"replayed\":true,\"alert\":{" +
                "\"alert_id\":\"dgst_001\",\"source\":\"proactive\",\"priority\":\"normal\",\"kind\":\"digest\"," +
                "\"title\":\"Morning Digest\",\"body\":\"- Item 1\\n- Item 2\",\"status\":\"delivered\"}}";

            AlertFrame replayFrame = AuraAlertClient.ParseAlertFrame(replayJson);
            AssertTrue(replayFrame.Replayed, "ParseAlertFrame replayed flag true");
            AssertTrue(replayFrame.Alert != null && replayFrame.Alert.IsDigest, "ParseAlertFrame digest kind");

            AlertFrame badFrame = AuraAlertClient.ParseAlertFrame("{not valid json");
            AssertTrue(badFrame.Alert == null, "ParseAlertFrame ignores malformed JSON");

            string listJson = "{\"alerts\":[" +
                "{\"alert_id\":\"alrt_1\",\"title\":\"One\",\"status\":\"pending\"}," +
                "{\"alert_id\":\"alrt_2\",\"title\":\"Two\",\"status\":\"acknowledged\"}" +
                "],\"total\":2}";
            List<AlertRecord> list = AuraAlertClient.ParseAlertsListJson(listJson);
            AssertEqualInt(2, list.Count, "ParseAlertsListJson count");
            AssertEqual("alrt_1", list[0].AlertId, "ParseAlertsListJson first id");

            string approveJson = "{\"alert\":{\"alert_id\":\"alrt_1\",\"status\":\"acknowledged\"}," +
                "\"action\":{\"action_id\":\"act_1\",\"alert_id\":\"alrt_1\",\"skill\":\"google.calendar_events\",\"policy\":\"approved\",\"success\":true}}";
            AlertApproveResult approved = AuraAlertClient.ParseApproveResultJson(approveJson);
            AssertTrue(approved.Alert != null && approved.Alert.Status == "acknowledged", "ParseApproveResultJson alert status");
            AssertTrue(approved.Action != null && approved.Action.Success && approved.Action.ActionId == "act_1", "ParseApproveResultJson action log");

            using (AuraAlertClient client = new AuraAlertClient())
            {
                int liveCount = 0;
                int replayCount = 0;
                int updateCount = 0;
                client.LiveAlertReceived += delegate { liveCount++; };
                client.ReplayedAlertReceived += delegate { replayCount++; };
                client.AlertUpdated += delegate { updateCount++; };

                client.HandleIncomingFrame(liveJson);
                client.HandleIncomingFrame(liveJson); // duplicate must NOT re-notify live
                client.HandleIncomingFrame(replayJson);

                AssertEqualInt(1, liveCount, "HandleIncomingFrame fires LiveAlertReceived once per alert_id");
                AssertEqualInt(1, replayCount, "HandleIncomingFrame fires ReplayedAlertReceived for replayed alert");
                AssertEqualInt(1, updateCount, "HandleIncomingFrame fires AlertUpdated on duplicate");
                AssertEqualInt(2, client.ActiveAlertCount, "ActiveAlertCount counts pending + delivered");

                AlertRecord acked = new AlertRecord { AlertId = "alrt_a1b2c3d4e5f6", Status = "acknowledged", Title = "Done" };
                AssertTrue(!client.UpsertAlert(acked), "UpsertAlert returns false on existing id");
                AssertEqualInt(1, client.ActiveAlertCount, "ActiveAlertCount excludes acknowledged alerts");
            }

            // Test REST sync baseline vs subsequent poll and cross-source dedup
            using (AuraAlertClient syncClient = new AuraAlertClient())
            {
                List<string> liveIds = new List<string>();
                List<string> replayIds = new List<string>();
                List<string> updatedIds = new List<string>();
                syncClient.LiveAlertReceived += delegate(AlertRecord r) { liveIds.Add(r.AlertId); };
                syncClient.ReplayedAlertReceived += delegate(AlertRecord r) { replayIds.Add(r.AlertId); };
                syncClient.AlertUpdated += delegate(AlertRecord r) { updatedIds.Add(r.AlertId + ":" + r.Status); };

                List<AlertRecord> initialBatch = new List<AlertRecord>
                {
                    new AlertRecord { AlertId = "alrt_new_digest", Kind = "digest", Status = "pending", Title = "Test Email" },
                    new AlertRecord { AlertId = "alrt_old_dismissed", Kind = "digest", Status = "dismissed", Title = "Old" }
                };
                int initialNew = syncClient.ProcessSyncedAlerts(initialBatch, true);
                AssertEqualInt(1, initialNew, "Initial sync counts only active new alerts");
                AssertEqualInt(1, replayIds.Count, "Initial sync emits ReplayedAlertReceived");
                AssertEqualInt(0, liveIds.Count, "Initial sync does not spam LiveAlertReceived");

                List<AlertRecord> nextBatch = new List<AlertRecord>
                {
                    new AlertRecord { AlertId = "alrt_brand_new", Kind = "digest", Status = "pending", Title = "Fresh" },
                    new AlertRecord { AlertId = "alrt_new_digest", Kind = "digest", Status = "acknowledged", Title = "Test Email" }
                };
                int nextNew = syncClient.ProcessSyncedAlerts(nextBatch, false);
                AssertEqualInt(1, nextNew, "Subsequent poll detects newly added pending digest");
                AssertEqualInt(1, liveIds.Count, "Subsequent poll emits LiveAlertReceived for new digest");
                AssertEqual("alrt_brand_new", liveIds[0], "Subsequent poll emits right alert_id");
                AssertEqualInt(1, updatedIds.Count, "Subsequent poll emits AlertUpdated on status change");
                AssertEqual("alrt_new_digest:acknowledged", updatedIds[0], "Subsequent poll updates status from server");

                // Same alert arriving later via WebSocket must NOT re-notify live
                syncClient.HandleIncomingFrame("{\"type\":\"alert\",\"alert\":{\"alert_id\":\"alrt_brand_new\",\"status\":\"delivered\",\"title\":\"Fresh\"}}");
                AssertEqualInt(1, liveIds.Count, "WebSocket duplicate of polled alert does not re-notify");
                AssertEqualInt(2, updatedIds.Count, "WebSocket duplicate emits AlertUpdated");
            }

            // Verify legacy config.json without AlertsEnabled defaults to true
            string tempLegacyCfg = Path.Combine(Path.GetTempPath(), "hoodiebot_legacy_cfg_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                File.WriteAllText(tempLegacyCfg, "{\"Provider\":\"aura\",\"ApiUrl\":\"http://localhost:8000/v1/assistant/message\"}");
                BotConfig legacy = ConfigStore.LoadConfig(tempLegacyCfg);
                AssertTrue(legacy.AlertsEnabled, "Legacy config without AlertsEnabled defaults to true");
            }
            finally
            {
                if (File.Exists(tempLegacyCfg)) File.Delete(tempLegacyCfg);
            }
        }

        private static void TestUiThemeHelpers()
        {
            // Damp should approach target monotonically and snap when within epsilon
            double v1 = UiTheme.Damp(100.0, 200.0, 26.0, 0.016);
            AssertTrue(v1 > 130.0 && v1 < 200.0, "UiTheme.Damp moves quickly toward target in one 60Hz frame");

            double vSnap = UiTheme.Damp(199.9, 200.0, 26.0, 0.016);
            AssertTrue(vSnap == 200.0, "UiTheme.Damp snaps cleanly to target inside epsilon");

            double vZeroDt = UiTheme.Damp(120.0, 300.0, 26.0, 0.0);
            AssertTrue(vZeroDt == 120.0, "UiTheme.Damp returns current value for zero dt");

            // LerpColor clamping and midpoint
            var a = System.Windows.Media.Color.FromArgb(100, 0, 100, 200);
            var b = System.Windows.Media.Color.FromArgb(200, 100, 200, 250);
            var mid = UiTheme.LerpColor(a, b, 0.5);
            AssertEqualInt(150, mid.A, "UiTheme.LerpColor midpoint A");
            AssertEqualInt(50, mid.R, "UiTheme.LerpColor midpoint R");
            AssertEqualInt(150, mid.G, "UiTheme.LerpColor midpoint G");
            AssertEqualInt(225, mid.B, "UiTheme.LerpColor midpoint B");

            var clampedLow = UiTheme.LerpColor(a, b, -1.0);
            var clampedHigh = UiTheme.LerpColor(a, b, 2.0);
            AssertTrue(clampedLow == a, "UiTheme.LerpColor clamps negative t to a");
            AssertTrue(clampedHigh == b, "UiTheme.LerpColor clamps t > 1 to b");

            AssertTrue(UiTheme.CanvasBrush.IsFrozen, "UiTheme brushes are frozen for zero-overhead rendering");
            AssertTrue(UiTheme.IslandBgBrush.IsFrozen, "UiTheme.IslandBgBrush is frozen");
            AssertTrue(UiTheme.IslandBgGradient.IsFrozen, "UiTheme.IslandBgGradient is frozen");
            AssertTrue(UiTheme.IslandRimGradient.IsFrozen, "UiTheme.IslandRimGradient is frozen");
            AssertTrue(UiTheme.AccentGradient.IsFrozen, "UiTheme.AccentGradient is frozen");

            // SpringStep should move smoothly toward target and eventually settle cleanly
            double sv = 100.0;
            double vel = 0.0;
            bool settled = false;
            for (int i = 0; i < 60; i++)
            {
                settled = UiTheme.SpringStep(ref sv, ref vel, 220.0, 380.0, 26.0, 0.016);
                if (settled) break;
            }
            AssertTrue(settled && sv == 220.0 && vel == 0.0, "UiTheme.SpringStep converges and snaps cleanly to target");
        }
    }
}
