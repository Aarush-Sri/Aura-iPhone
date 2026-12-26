using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DesktopBot
{
    public sealed class AuraVoiceEvent
    {
        public string Type { get; set; }
        public string Text { get; set; }
        public string ToolName { get; set; }
        public string Error { get; set; }
        public string SessionId { get; set; }

        public AuraVoiceEvent()
        {
            Type = string.Empty;
            Text = string.Empty;
            ToolName = string.Empty;
            Error = string.Empty;
            SessionId = string.Empty;
        }
    }

    public sealed class AuraVoiceClient : IDisposable
    {
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        private ClientWebSocket _ws;
        private CancellationTokenSource _sessionCts;
        private volatile bool _isReady;
        private volatile bool _isConnected;
        private volatile bool _disposed;

        public event Action Ready;
        public event Action<byte[]> AudioChunkReceived;
        public event Action<string> TranscriptPartial;
        public event Action<string> TranscriptFinal;
        public event Action<string> TextDelta;
        public event Action<string> ToolCallStarted;
        public event Action<string> ReplyDone;
        public event Action Interrupted;
        public event Action<string> ErrorOccurred;
        public event Action Disconnected;

        public bool IsConnected { get { return _isConnected && _ws != null && _ws.State == WebSocketState.Open; } }
        public bool IsReady { get { return IsConnected && _isReady; } }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 2 * 1024 * 1024;
            return s;
        }

        public static string BuildVoiceWsUrl(string apiUrl, string token)
        {
            string raw = (apiUrl ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(raw))
            {
                raw = "http://localhost:8000";
            }

            Uri parsed;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out parsed))
            {
                parsed = new Uri("http://localhost:8000");
            }

            string wsScheme;
            if (string.Equals(parsed.Scheme, "https", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(parsed.Scheme, "wss", StringComparison.OrdinalIgnoreCase))
            {
                wsScheme = "wss";
            }
            else
            {
                wsScheme = "ws";
            }

            string authority = parsed.IsDefaultPort
                ? parsed.Host
                : (parsed.Host + ":" + parsed.Port);

            string url = wsScheme + "://" + authority + "/v1/voice/ws";
            if (!string.IsNullOrEmpty(token))
            {
                url += "?token=" + Uri.EscapeDataString(token.Trim());
            }
            return url;
        }

        public static AuraVoiceEvent ParseVoiceEvent(string json)
        {
            AuraVoiceEvent ev = new AuraVoiceEvent();
            if (string.IsNullOrWhiteSpace(json)) return ev;

            Dictionary<string, object> root = CreateSerializer().DeserializeObject(json.Trim()) as Dictionary<string, object>;
            if (root == null) return ev;

            ev.Type = GetString(root, "type").ToLowerInvariant();
            ev.SessionId = GetString(root, "session_id");
            ev.ToolName = FirstNonEmpty(GetString(root, "name"), GetString(root, "tool"), GetString(root, "skill"));
            ev.Error = FirstNonEmpty(GetString(root, "error"), GetString(root, "detail"));

            string textVal = FirstNonEmpty(
                GetString(root, "text"),
                GetString(root, "delta"),
                GetString(root, "transcript"),
                GetString(root, "reply"),
                GetString(root, "message"));
            ev.Text = textVal;

            if (ev.Type == "error" && string.IsNullOrEmpty(ev.Error))
            {
                ev.Error = textVal;
            }
            return ev;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict.TryGetValue(key, out val) && val != null)
            {
                return val.ToString();
            }
            return string.Empty;
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (string v in values)
            {
                if (!string.IsNullOrEmpty(v)) return v;
            }
            return string.Empty;
        }

        public async Task ConnectAsync(BotConfig config, CancellationToken externalCt)
        {
            if (_disposed) throw new ObjectDisposedException("AuraVoiceClient");
            if (IsConnected) return;

            string token = CloudAiClient.ResolveApiKey(config);
            if (string.IsNullOrEmpty(token))
            {
                throw new InvalidOperationException("AURA_API_KEY is missing in .env.");
            }

            string wsUrl = BuildVoiceWsUrl(config != null ? config.ApiUrl : string.Empty, token);
            await DisconnectAsync().ConfigureAwait(false);

            ClientWebSocket ws = new ClientWebSocket();
            ws.Options.SetRequestHeader("Authorization", "Bearer " + token);
            ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);

            CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
            _ws = ws;
            _sessionCts = cts;
            _isReady = false;

            try
            {
                await ws.ConnectAsync(new Uri(wsUrl), cts.Token).ConfigureAwait(false);
                _isConnected = true;
                Task unused = ReceiveLoopAsync(ws, cts.Token);
            }
            catch (Exception ex)
            {
                _isConnected = false;
                _isReady = false;
                try { ws.Dispose(); } catch { }
                if (ReferenceEquals(_ws, ws)) _ws = null;
                throw new InvalidOperationException("Voice WebSocket failed (" + wsUrl.Split('?')[0] + "): " + ex.Message, ex);
            }
        }

        private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
        {
            byte[] buffer = new byte[16384];
            try
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
                    {
                        ms.SetLength(0);
                        WebSocketReceiveResult result;
                        do
                        {
                            result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                            if (result.MessageType == WebSocketMessageType.Close)
                            {
                                return;
                            }
                            if (result.Count > 0)
                            {
                                ms.Write(buffer, 0, result.Count);
                            }
                        }
                        while (!result.EndOfMessage);

                        if (result.MessageType == WebSocketMessageType.Binary)
                        {
                            if (ms.Length > 0 && AudioChunkReceived != null)
                            {
                                AudioChunkReceived(ms.ToArray());
                            }
                        }
                        else if (result.MessageType == WebSocketMessageType.Text)
                        {
                            string json = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                            DispatchEvent(ParseVoiceEvent(json));
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested && !_disposed && ErrorOccurred != null)
                {
                    ErrorOccurred("Voice stream error: " + ex.Message);
                }
            }
            finally
            {
                if (ReferenceEquals(_ws, ws))
                {
                    _isConnected = false;
                    _isReady = false;
                    try { ws.Dispose(); } catch { }
                    _ws = null;
                    if (Disconnected != null) Disconnected();
                }
            }
        }

        private void DispatchEvent(AuraVoiceEvent ev)
        {
            switch (ev.Type)
            {
                case "ready":
                    _isReady = true;
                    if (Ready != null) Ready();
                    break;
                case "transcript_partial":
                    if (TranscriptPartial != null) TranscriptPartial(ev.Text);
                    break;
                case "transcript_final":
                    if (TranscriptFinal != null) TranscriptFinal(ev.Text);
                    break;
                case "text_delta":
                    if (TextDelta != null) TextDelta(ev.Text);
                    break;
                case "tool_call":
                    if (ToolCallStarted != null) ToolCallStarted(string.IsNullOrEmpty(ev.ToolName) ? ev.Text : ev.ToolName);
                    break;
                case "reply_done":
                    if (ReplyDone != null) ReplyDone(ev.Text);
                    break;
                case "interrupted":
                    if (Interrupted != null) Interrupted();
                    break;
                case "error":
                    if (ErrorOccurred != null) ErrorOccurred(string.IsNullOrEmpty(ev.Error) ? "Voice API error." : ev.Error);
                    break;
            }
        }

        public void SendAudioChunkFireAndForget(byte[] pcmBytes)
        {
            if (!_isReady || !IsConnected || pcmBytes == null || pcmBytes.Length == 0) return;
            ClientWebSocket ws = _ws;
            CancellationTokenSource cts = _sessionCts;
            if (ws == null || cts == null || cts.IsCancellationRequested) return;

            Task unused = SendRawAsync(ws, pcmBytes, WebSocketMessageType.Binary, cts.Token);
        }

        public Task SendCommitAsync()
        {
            return SendJsonControlAsync("{\"type\":\"commit\"}");
        }

        public Task SendInterruptAsync()
        {
            return SendJsonControlAsync("{\"type\":\"interrupt\"}");
        }

        private Task SendJsonControlAsync(string json)
        {
            ClientWebSocket ws = _ws;
            CancellationTokenSource cts = _sessionCts;
            if (ws == null || ws.State != WebSocketState.Open || cts == null || cts.IsCancellationRequested)
            {
                return Task.FromResult(0);
            }
            byte[] payload = Encoding.UTF8.GetBytes(json);
            return SendRawAsync(ws, payload, WebSocketMessageType.Text, cts.Token);
        }

        private async Task SendRawAsync(ClientWebSocket ws, byte[] bytes, WebSocketMessageType type, CancellationToken ct)
        {
            bool locked = false;
            try
            {
                await _sendLock.WaitAsync(ct).ConfigureAwait(false);
                locked = true;
                if (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    await ws.SendAsync(new ArraySegment<byte>(bytes), type, true, ct).ConfigureAwait(false);
                }
            }
            catch
            {
                // Ignore transient send races during close/interrupt.
            }
            finally
            {
                if (locked)
                {
                    try { _sendLock.Release(); } catch { }
                }
            }
        }

        public async Task DisconnectAsync()
        {
            _isReady = false;
            _isConnected = false;

            CancellationTokenSource cts = _sessionCts;
            _sessionCts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
                cts.Dispose();
            }

            ClientWebSocket ws = _ws;
            _ws = null;
            if (ws != null)
            {
                try
                {
                    if (ws.State == WebSocketState.Open)
                    {
                        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "client_stop", CancellationToken.None).ConfigureAwait(false);
                    }
                }
                catch { }
                try { ws.Dispose(); } catch { }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _isReady = false;
            _isConnected = false;
            if (_sessionCts != null)
            {
                try { _sessionCts.Cancel(); } catch { }
                _sessionCts.Dispose();
                _sessionCts = null;
            }
            if (_ws != null)
            {
                try { _ws.Dispose(); } catch { }
                _ws = null;
            }
            _sendLock.Dispose();
        }
    }
}
