using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DesktopBot
{
    public class CloudAiClient : IDisposable
    {
        private readonly HttpClient _http;
        private string _auraSessionId;

        public string AuraSessionId { get { return _auraSessionId; } }

        public void ResetSession()
        {
            _auraSessionId = null;
        }

        static CloudAiClient()
        {
            // Ensure TLS 1.2 is enabled on .NET Framework 4.x for modern Cloud AI HTTPS APIs.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        public CloudAiClient()
        {
            _http = new HttpClient();
            _http.Timeout = TimeSpan.FromSeconds(45);
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 8 * 1024 * 1024;
            return serializer;
        }

        public static string ResolveApiKey(BotConfig config)
        {
            if (config == null) return null;
            if (!string.IsNullOrEmpty(config.ApiKey)) return config.ApiKey.Trim();

            string provider = (config.Provider ?? AiProviders.Aura).Trim().ToLowerInvariant();
            string envVarName = null;
            if (provider == AiProviders.Aura) envVarName = "AURA_API_KEY";
            else if (provider == AiProviders.OpenAi) envVarName = "OPENAI_API_KEY";
            else if (provider == AiProviders.Gemini) envVarName = "GEMINI_API_KEY";
            else if (provider == AiProviders.Anthropic) envVarName = "ANTHROPIC_API_KEY";
            else if (provider == AiProviders.Custom) envVarName = "CUSTOM_API_KEY";

            if (!string.IsNullOrEmpty(envVarName))
            {
                string key = Environment.GetEnvironmentVariable(envVarName);
                if (!string.IsNullOrEmpty(key)) return key.Trim();
            }

            if (provider == AiProviders.Gemini)
            {
                string googleKey = Environment.GetEnvironmentVariable("GOOGLE_API_KEY");
                if (!string.IsNullOrEmpty(googleKey)) return googleKey.Trim();
            }

            string genericKey = Environment.GetEnvironmentVariable("AI_API_KEY");
            return string.IsNullOrEmpty(genericKey) ? null : genericKey.Trim();
        }

        public async Task<string> SendMessageAsync(
            BotConfig config,
            IList<ChatTurn> history,
            string userMessage,
            string systemPrompt,
            CancellationToken cancellationToken)
        {
            if (config == null) throw new ArgumentNullException("config");
            if (string.IsNullOrEmpty(config.ApiUrl))
            {
                throw new InvalidOperationException("API URL is not configured in the system configuration.");
            }
            string apiKey = ResolveApiKey(config);
            if (string.IsNullOrEmpty(apiKey) &&
                !string.Equals(config.Provider, AiProviders.Custom, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("API key is missing. Add your provider key to the .env file and restart.");
            }

            string provider = (config.Provider ?? AiProviders.Aura).ToLowerInvariant();
            string url = config.ApiUrl.Trim();
            if (provider == AiProviders.Aura)
            {
                url = NormalizeAuraMessageUrl(url);
            }
            else if (url.Contains("{model}"))
            {
                url = url.Replace("{model}", Uri.EscapeDataString(config.Model ?? string.Empty));
            }

            string payloadJson;
            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, url))
            {
                if (provider == AiProviders.Aura)
                {
                    string outgoingMessage = userMessage ?? string.Empty;
                    if (string.IsNullOrEmpty(_auraSessionId) && !string.IsNullOrEmpty(systemPrompt))
                    {
                        outgoingMessage = "[Client Persona & Animation Guide: " + systemPrompt.Replace("\r", " ").Replace("\n", " ") + "]\n\n" + outgoingMessage;
                    }
                    string preferred = config.Model;
                    if (!string.IsNullOrEmpty(preferred) &&
                        !string.IsNullOrEmpty(apiKey) &&
                        string.Equals(preferred.Trim(), apiKey, StringComparison.OrdinalIgnoreCase))
                    {
                        preferred = string.Empty;
                    }
                    payloadJson = BuildAuraRequestJson(
                        outgoingMessage,
                        _auraSessionId,
                        preferred,
                        systemPrompt);
                    if (!string.IsNullOrEmpty(apiKey))
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    }
                }
                else if (provider == AiProviders.Gemini)
                {
                    payloadJson = BuildGeminiRequestJson(systemPrompt, history, userMessage);
                    if (!string.IsNullOrEmpty(apiKey))
                    {
                        request.Headers.Add("x-goog-api-key", apiKey);
                    }
                }
                else if (provider == AiProviders.Anthropic)
                {
                    payloadJson = BuildAnthropicRequestJson(config.Model, systemPrompt, history, userMessage);
                    if (!string.IsNullOrEmpty(apiKey))
                    {
                        request.Headers.Add("x-api-key", apiKey);
                    }
                    request.Headers.Add("anthropic-version", "2023-06-01");
                }
                else if (provider == AiProviders.Custom)
                {
                    payloadJson = BuildCustomRequestJson(config.Model, systemPrompt, history, userMessage);
                    if (!string.IsNullOrEmpty(apiKey))
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    }
                }
                else
                {
                    payloadJson = BuildOpenAiRequestJson(config.Model, systemPrompt, history, userMessage);
                    if (!string.IsNullOrEmpty(apiKey))
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    }
                }

                request.Content = new StringContent(payloadJson, Encoding.UTF8, "application/json");

                HttpResponseMessage response;
                try
                {
                    response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                }
                catch (HttpRequestException ex)
                {
                    throw new HttpRequestException(FormatConnectionError(url, ex), ex);
                }

                using (response)
                {
                    byte[] rawBytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    string body = Encoding.UTF8.GetString(rawBytes);
                    if (!response.IsSuccessStatusCode)
                    {
                        string snippet = body.Length > 260 ? body.Substring(0, 260) + "..." : body;
                        throw new HttpRequestException(string.Format(
                            "Cloud API returned {0} ({1}): {2}",
                            (int)response.StatusCode,
                            response.ReasonPhrase,
                            snippet));
                    }

                    string parsedReply;
                    if (provider == AiProviders.Aura)
                    {
                        string nextSession;
                        parsedReply = ParseAuraResponseJson(body, out nextSession);
                        if (!string.IsNullOrEmpty(nextSession))
                        {
                            _auraSessionId = nextSession;
                        }
                    }
                    else if (provider == AiProviders.Gemini) parsedReply = ParseGeminiResponseJson(body);
                    else if (provider == AiProviders.Anthropic) parsedReply = ParseAnthropicResponseJson(body);
                    else if (provider == AiProviders.Custom) parsedReply = ParseCustomResponseJson(body);
                    else parsedReply = ParseOpenAiResponseJson(body);

                    return NormalizeSpeechText(parsedReply);
                }
            }
        }

        public static string FormatConnectionError(string url, Exception ex)
        {
            Exception leaf = ex;
            while (leaf != null && leaf.InnerException != null)
            {
                leaf = leaf.InnerException;
            }
            string detail = leaf != null ? leaf.Message : "Connection failed.";
            return string.Format("Cannot reach AI API ({0}): {1}", url ?? string.Empty, detail);
        }

        public static string NormalizeSpeechText(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text
                .Replace('\u202F', ' ')
                .Replace('\u00A0', ' ')
                .Replace('\u2011', '-')
                .Replace('\u2013', '-')
                .Replace('\u2014', '-')
                .Replace('\u2018', '\'')
                .Replace('\u2019', '\'')
                .Replace('\u201C', '"')
                .Replace('\u201D', '"');
        }

        public static string NormalizeAuraMessageUrl(string url)
        {
            string trimmed = (url ?? string.Empty).Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(trimmed))
            {
                return "http://localhost:8000/v1/assistant/message";
            }
            if (trimmed.EndsWith("/v1/assistant/message", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }
            return trimmed + "/v1/assistant/message";
        }

        public static string BuildAuraRequestJson(
            string message,
            string sessionId,
            string preferredProvider,
            string systemPrompt)
        {
            Dictionary<string, object> context = new Dictionary<string, object>();
            context["client"] = "hoodiebot-windows";
            if (!string.IsNullOrEmpty(systemPrompt))
            {
                context["instructions"] = systemPrompt;
            }

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["message"] = message ?? string.Empty;
            payload["source"] = "windows";
            payload["complexity"] = "auto";
            payload["context"] = context;
            if (!string.IsNullOrEmpty(sessionId))
            {
                payload["session_id"] = sessionId;
            }
            if (!string.IsNullOrEmpty(preferredProvider))
            {
                payload["preferred_provider"] = preferredProvider.Trim();
            }

            return CreateSerializer().Serialize(payload);
        }

        public static string ParseAuraResponseJson(string json, out string sessionId)
        {
            sessionId = null;
            Dictionary<string, object> root = CreateSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new InvalidOperationException("Invalid AURA JSON response.");

            object sidObj;
            if (root.TryGetValue("session_id", out sidObj) && sidObj != null)
            {
                sessionId = sidObj.ToString();
            }

            object replyObj;
            if (root.TryGetValue("reply", out replyObj) && replyObj != null)
            {
                return replyObj.ToString().Trim();
            }

            throw new InvalidOperationException("AURA response did not contain 'reply'.");
        }

        public static string BuildOpenAiRequestJson(string model, string systemPrompt, IList<ChatTurn> history, string userMessage)
        {
            List<Dictionary<string, object>> messages = new List<Dictionary<string, object>>();
            if (!string.IsNullOrEmpty(systemPrompt))
            {
                Dictionary<string, object> sys = new Dictionary<string, object>();
                sys["role"] = "system";
                sys["content"] = systemPrompt;
                messages.Add(sys);
            }
            if (history != null)
            {
                foreach (ChatTurn turn in history)
                {
                    Dictionary<string, object> m = new Dictionary<string, object>();
                    m["role"] = turn.Role;
                    m["content"] = turn.Content;
                    messages.Add(m);
                }
            }
            Dictionary<string, object> usr = new Dictionary<string, object>();
            usr["role"] = "user";
            usr["content"] = userMessage ?? string.Empty;
            messages.Add(usr);

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["model"] = string.IsNullOrEmpty(model) ? "gpt-4o-mini" : model;
            payload["messages"] = messages;
            payload["temperature"] = 0.7;
            return CreateSerializer().Serialize(payload);
        }

        public static string ParseOpenAiResponseJson(string json)
        {
            Dictionary<string, object> root = CreateSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new InvalidOperationException("Invalid OpenAI JSON response.");

            object choicesObj;
            if (root.TryGetValue("choices", out choicesObj))
            {
                object[] choices = choicesObj as object[];
                if (choices != null && choices.Length > 0)
                {
                    Dictionary<string, object> first = choices[0] as Dictionary<string, object>;
                    if (first != null && first.ContainsKey("message"))
                    {
                        Dictionary<string, object> msg = first["message"] as Dictionary<string, object>;
                        if (msg != null && msg.ContainsKey("content") && msg["content"] != null)
                        {
                            return msg["content"].ToString().Trim();
                        }
                    }
                }
            }
            throw new InvalidOperationException("OpenAI response did not contain choices[0].message.content.");
        }

        public static string BuildGeminiRequestJson(string systemPrompt, IList<ChatTurn> history, string userMessage)
        {
            List<Dictionary<string, object>> contents = new List<Dictionary<string, object>>();
            if (history != null)
            {
                foreach (ChatTurn turn in history)
                {
                    string geminiRole = string.Equals(turn.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "model" : "user";
                    contents.Add(MakeGeminiContent(geminiRole, turn.Content));
                }
            }
            contents.Add(MakeGeminiContent("user", userMessage ?? string.Empty));

            Dictionary<string, object> payload = new Dictionary<string, object>();
            if (!string.IsNullOrEmpty(systemPrompt))
            {
                Dictionary<string, object> sysPart = new Dictionary<string, object>();
                sysPart["text"] = systemPrompt;
                Dictionary<string, object> sysInst = new Dictionary<string, object>();
                sysInst["parts"] = new object[] { sysPart };
                payload["systemInstruction"] = sysInst;
            }
            payload["contents"] = contents;
            return CreateSerializer().Serialize(payload);
        }

        private static Dictionary<string, object> MakeGeminiContent(string role, string text)
        {
            Dictionary<string, object> part = new Dictionary<string, object>();
            part["text"] = text ?? string.Empty;
            Dictionary<string, object> entry = new Dictionary<string, object>();
            entry["role"] = role;
            entry["parts"] = new object[] { part };
            return entry;
        }

        public static string ParseGeminiResponseJson(string json)
        {
            Dictionary<string, object> root = CreateSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new InvalidOperationException("Invalid Gemini JSON response.");

            object candidatesObj;
            if (root.TryGetValue("candidates", out candidatesObj))
            {
                object[] candidates = candidatesObj as object[];
                if (candidates != null && candidates.Length > 0)
                {
                    Dictionary<string, object> first = candidates[0] as Dictionary<string, object>;
                    if (first != null && first.ContainsKey("content"))
                    {
                        Dictionary<string, object> content = first["content"] as Dictionary<string, object>;
                        if (content != null && content.ContainsKey("parts"))
                        {
                            object[] parts = content["parts"] as object[];
                            if (parts != null && parts.Length > 0)
                            {
                                StringBuilder sb = new StringBuilder();
                                foreach (object partObj in parts)
                                {
                                    Dictionary<string, object> part = partObj as Dictionary<string, object>;
                                    if (part != null && part.ContainsKey("text") && part["text"] != null)
                                    {
                                        sb.Append(part["text"].ToString());
                                    }
                                }
                                string text = sb.ToString().Trim();
                                if (!string.IsNullOrEmpty(text)) return text;
                            }
                        }
                    }
                }
            }
            throw new InvalidOperationException("Gemini response did not contain candidates[0].content.parts.");
        }

        public static string BuildAnthropicRequestJson(string model, string systemPrompt, IList<ChatTurn> history, string userMessage)
        {
            List<Dictionary<string, object>> messages = new List<Dictionary<string, object>>();
            if (history != null)
            {
                foreach (ChatTurn turn in history)
                {
                    Dictionary<string, object> m = new Dictionary<string, object>();
                    m["role"] = string.Equals(turn.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user";
                    m["content"] = turn.Content;
                    messages.Add(m);
                }
            }
            Dictionary<string, object> usr = new Dictionary<string, object>();
            usr["role"] = "user";
            usr["content"] = userMessage ?? string.Empty;
            messages.Add(usr);

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["model"] = string.IsNullOrEmpty(model) ? "claude-3-5-haiku-latest" : model;
            payload["max_tokens"] = 512;
            if (!string.IsNullOrEmpty(systemPrompt))
            {
                payload["system"] = systemPrompt;
            }
            payload["messages"] = messages;
            return CreateSerializer().Serialize(payload);
        }

        public static string ParseAnthropicResponseJson(string json)
        {
            Dictionary<string, object> root = CreateSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new InvalidOperationException("Invalid Anthropic JSON response.");

            object contentObj;
            if (root.TryGetValue("content", out contentObj))
            {
                object[] blocks = contentObj as object[];
                if (blocks != null)
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (object blockObj in blocks)
                    {
                        Dictionary<string, object> block = blockObj as Dictionary<string, object>;
                        if (block != null && block.ContainsKey("text") && block["text"] != null)
                        {
                            sb.Append(block["text"].ToString());
                        }
                    }
                    string text = sb.ToString().Trim();
                    if (!string.IsNullOrEmpty(text)) return text;
                }
            }
            throw new InvalidOperationException("Anthropic response did not contain content[].text.");
        }

        public static string BuildCustomRequestJson(string model, string systemPrompt, IList<ChatTurn> history, string userMessage)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["model"] = model ?? string.Empty;
            payload["system"] = systemPrompt ?? string.Empty;
            payload["message"] = userMessage ?? string.Empty;
            List<Dictionary<string, object>> turns = new List<Dictionary<string, object>>();
            if (history != null)
            {
                foreach (ChatTurn turn in history)
                {
                    Dictionary<string, object> t = new Dictionary<string, object>();
                    t["role"] = turn.Role;
                    t["content"] = turn.Content;
                    turns.Add(t);
                }
            }
            payload["history"] = turns;
            return CreateSerializer().Serialize(payload);
        }

        public static string ParseCustomResponseJson(string body)
        {
            if (string.IsNullOrEmpty(body)) return string.Empty;
            string trimmed = body.Trim();
            if (!trimmed.StartsWith("{"))
            {
                return trimmed;
            }

            Dictionary<string, object> root = CreateSerializer().DeserializeObject(trimmed) as Dictionary<string, object>;
            if (root == null) return trimmed;

            string[] keys = new string[] { "reply", "text", "response", "message", "content", "output" };
            foreach (string key in keys)
            {
                object val;
                if (root.TryGetValue(key, out val) && val is string)
                {
                    return ((string)val).Trim();
                }
            }

            if (root.ContainsKey("choices")) return ParseOpenAiResponseJson(trimmed);
            if (root.ContainsKey("candidates")) return ParseGeminiResponseJson(trimmed);
            return trimmed;
        }

        public void Dispose()
        {
            _http.Dispose();
        }
    }
}
