using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DesktopBot
{
    public sealed class AlertSuggestedAction
    {
        public string Skill { get; set; }
        public string Label { get; set; }
        public Dictionary<string, object> Arguments { get; set; }

        public AlertSuggestedAction()
        {
            Skill = string.Empty;
            Label = string.Empty;
            Arguments = new Dictionary<string, object>();
        }
    }

    public sealed class AlertRecord
    {
        public string AlertId { get; set; }
        public string Source { get; set; }
        public string ItemKey { get; set; }
        public string Priority { get; set; }
        public string Kind { get; set; }
        public string Title { get; set; }
        public string Body { get; set; }
        public string Reason { get; set; }
        public List<AlertSuggestedAction> SuggestedActions { get; set; }
        public string Status { get; set; }
        public string CreatedAt { get; set; }
        public string DeliveredAt { get; set; }
        public string SnoozedUntil { get; set; }

        public AlertRecord()
        {
            AlertId = string.Empty;
            Source = string.Empty;
            ItemKey = string.Empty;
            Priority = "normal";
            Kind = "alert";
            Title = string.Empty;
            Body = string.Empty;
            Reason = string.Empty;
            SuggestedActions = new List<AlertSuggestedAction>();
            Status = "pending";
            CreatedAt = string.Empty;
            DeliveredAt = string.Empty;
            SnoozedUntil = string.Empty;
        }

        public bool IsHighPriority
        {
            get
            {
                return string.Equals(Priority, "urgent", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(Priority, "high", StringComparison.OrdinalIgnoreCase);
            }
        }

        public bool IsUrgent
        {
            get { return string.Equals(Priority, "urgent", StringComparison.OrdinalIgnoreCase); }
        }

        public bool IsDigest
        {
            get { return string.Equals(Kind, "digest", StringComparison.OrdinalIgnoreCase); }
        }

        public bool IsActive
        {
            get
            {
                return string.IsNullOrEmpty(Status) ||
                       string.Equals(Status, "pending", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(Status, "delivered", StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    public sealed class AlertFrame
    {
        public string Type { get; set; }
        public bool Replayed { get; set; }
        public AlertRecord Alert { get; set; }

        public AlertFrame()
        {
            Type = string.Empty;
        }
    }

    public sealed class ActionLogRecord
    {
        public string ActionId { get; set; }
        public string AlertId { get; set; }
        public string Skill { get; set; }
        public Dictionary<string, object> Arguments { get; set; }
        public string Policy { get; set; }
        public bool Success { get; set; }
        public object Result { get; set; }
        public string Error { get; set; }
        public string CreatedAt { get; set; }

        public ActionLogRecord()
        {
            ActionId = string.Empty;
            AlertId = string.Empty;
            Skill = string.Empty;
            Arguments = new Dictionary<string, object>();
            Policy = string.Empty;
            Error = string.Empty;
            CreatedAt = string.Empty;
        }
    }

    public sealed class AlertApproveResult
    {
        public AlertRecord Alert { get; set; }
        public ActionLogRecord Action { get; set; }
    }

    public sealed class AuraAlertClient : IDisposable
    {
        private static readonly int[] BackoffStepsMs = new int[] { 1000, 2000, 4000, 8000, 16000, 30000 };
        private const int MaxInboxSize = 200;
        private const int PollIntervalMs = 10000;

        private readonly HttpClient _http;
        private readonly object _inboxLock = new object();
        private readonly List<AlertRecord> _inboxOrder = new List<AlertRecord>();
        private readonly Dictionary<string, AlertRecord> _inboxById = new Dictionary<string, AlertRecord>(StringComparer.Ordinal);
        private readonly object _stateLock = new object();

        private BotConfig _config;
        private CancellationTokenSource _loopCts;
        private volatile bool _isConnected;
        private volatile bool _initialSyncCompleted;
        private volatile string _connectionStatus = "Paused";
        private volatile bool _disposed;

        public event Action<AlertRecord> LiveAlertReceived;
        public event Action<AlertRecord> ReplayedAlertReceived;
        public event Action<AlertRecord> AlertUpdated;
        public event Action<string> ConnectionStateChanged;
        public event Action<string> ErrorOccurred;

        public bool IsConnected { get { return _isConnected; } }
        public string ConnectionStatus { get { return _connectionStatus; } }

        static AuraAlertClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        public AuraAlertClient()
        {
            _http = new HttpClient();
            _http.Timeout = TimeSpan.FromSeconds(20);
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 4 * 1024 * 1024;
            return s;
        }

        public static int ComputeBackoffDelayMs(int attempt)
        {
            if (attempt <= 0) return BackoffStepsMs[0];
            if (attempt >= BackoffStepsMs.Length) return BackoffStepsMs[BackoffStepsMs.Length - 1];
            return BackoffStepsMs[attempt];
        }

        public static string BuildHttpBaseUrl(string apiUrl)
        {
            string raw = (apiUrl ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(raw))
            {
                return "http://localhost:8000";
            }

            Uri parsed;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out parsed))
            {
                return "http://localhost:8000";
            }

            string scheme = string.Equals(parsed.Scheme, "https", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(parsed.Scheme, "wss", StringComparison.OrdinalIgnoreCase)
                ? "https"
                : "http";

            string authority = parsed.IsDefaultPort
                ? parsed.Host
                : (parsed.Host + ":" + parsed.Port);

            return scheme + "://" + authority;
        }

        public static string BuildAlertsWsUrl(string apiUrl, string token)
        {
            string baseUrl = BuildHttpBaseUrl(apiUrl);
            Uri parsed = new Uri(baseUrl);
            string wsScheme = string.Equals(parsed.Scheme, "https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws";
            string authority = parsed.IsDefaultPort
                ? parsed.Host
                : (parsed.Host + ":" + parsed.Port);

            string url = wsScheme + "://" + authority + "/v1/alerts/ws";
            if (!string.IsNullOrEmpty(token))
            {
                url += "?token=" + Uri.EscapeDataString(token.Trim());
            }
            return url;
        }

        public static string ResolveAuraToken(BotConfig config)
        {
            if (config != null &&
                string.Equals(config.Provider, AiProviders.Aura, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(config.ApiKey))
            {
                return config.ApiKey.Trim();
            }

            string envKey = Environment.GetEnvironmentVariable("AURA_API_KEY");
            if (!string.IsNullOrEmpty(envKey))
            {
                return envKey.Trim();
            }

            if (config != null && string.Equals(config.Provider, AiProviders.Aura, StringComparison.OrdinalIgnoreCase))
            {
                string resolved = CloudAiClient.ResolveApiKey(config);
                if (!string.IsNullOrEmpty(resolved)) return resolved;
            }

            return null;
        }

        public static AlertFrame ParseAlertFrame(string json)
        {
            AlertFrame frame = new AlertFrame();
            if (string.IsNullOrWhiteSpace(json)) return frame;

            Dictionary<string, object> root;
            try
            {
                root = CreateSerializer().DeserializeObject(json.Trim()) as Dictionary<string, object>;
            }
            catch
            {
                return frame;
            }
            if (root == null) return frame;

            frame.Type = GetString(root, "type").ToLowerInvariant();
            frame.Replayed = GetBool(root, "replayed");

            object alertObj;
            if (root.TryGetValue("alert", out alertObj))
            {
                Dictionary<string, object> alertDict = alertObj as Dictionary<string, object>;
                if (alertDict != null)
                {
                    frame.Alert = ParseAlertRecord(alertDict);
                }
            }
            return frame;
        }

        public static AlertRecord ParseAlertRecordJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            Dictionary<string, object> root = CreateSerializer().DeserializeObject(json.Trim()) as Dictionary<string, object>;
            if (root == null) return null;
            return ParseAlertRecord(root);
        }

        public static AlertRecord ParseAlertRecord(Dictionary<string, object> dict)
        {
            if (dict == null) return null;

            AlertRecord rec = new AlertRecord();
            rec.AlertId = GetString(dict, "alert_id");
            rec.Source = GetString(dict, "source");
            rec.ItemKey = GetString(dict, "item_key");
            rec.Priority = DefaultIfEmpty(GetString(dict, "priority").ToLowerInvariant(), "normal");
            rec.Kind = DefaultIfEmpty(GetString(dict, "kind").ToLowerInvariant(), "alert");
            rec.Title = GetString(dict, "title");
            rec.Body = GetString(dict, "body");
            rec.Reason = GetString(dict, "reason");
            rec.Status = DefaultIfEmpty(GetString(dict, "status").ToLowerInvariant(), "pending");
            rec.CreatedAt = GetString(dict, "created_at");
            rec.DeliveredAt = GetString(dict, "delivered_at");
            rec.SnoozedUntil = GetString(dict, "snoozed_until");

            object actionsObj;
            if (dict.TryGetValue("suggested_actions", out actionsObj))
            {
                object[] arr = actionsObj as object[];
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        Dictionary<string, object> actDict = arr[i] as Dictionary<string, object>;
                        if (actDict == null) continue;
                        AlertSuggestedAction sa = new AlertSuggestedAction();
                        sa.Skill = GetString(actDict, "skill");
                        sa.Label = DefaultIfEmpty(GetString(actDict, "label"), sa.Skill);
                        object argsObj;
                        if (actDict.TryGetValue("arguments", out argsObj))
                        {
                            Dictionary<string, object> argsDict = argsObj as Dictionary<string, object>;
                            if (argsDict != null) sa.Arguments = argsDict;
                        }
                        rec.SuggestedActions.Add(sa);
                    }
                }
            }

            return rec;
        }

        public static List<AlertRecord> ParseAlertsListJson(string json)
        {
            List<AlertRecord> results = new List<AlertRecord>();
            if (string.IsNullOrWhiteSpace(json)) return results;

            Dictionary<string, object> root = CreateSerializer().DeserializeObject(json.Trim()) as Dictionary<string, object>;
            if (root == null) return results;

            object alertsObj;
            if (root.TryGetValue("alerts", out alertsObj))
            {
                object[] arr = alertsObj as object[];
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                        if (item != null)
                        {
                            AlertRecord rec = ParseAlertRecord(item);
                            if (rec != null && !string.IsNullOrEmpty(rec.AlertId))
                            {
                                results.Add(rec);
                            }
                        }
                    }
                }
            }
            return results;
        }

        public static ActionLogRecord ParseActionLogRecord(Dictionary<string, object> dict)
        {
            if (dict == null) return null;
            ActionLogRecord log = new ActionLogRecord();
            log.ActionId = GetString(dict, "action_id");
            log.AlertId = GetString(dict, "alert_id");
            log.Skill = GetString(dict, "skill");
            log.Policy = GetString(dict, "policy");
            log.Success = GetBool(dict, "success");
            log.Error = GetString(dict, "error");
            log.CreatedAt = GetString(dict, "created_at");

            object argsObj;
            if (dict.TryGetValue("arguments", out argsObj))
            {
                Dictionary<string, object> argsDict = argsObj as Dictionary<string, object>;
                if (argsDict != null) log.Arguments = argsDict;
            }
            object resObj;
            if (dict.TryGetValue("result", out resObj))
            {
                log.Result = resObj;
            }
            return log;
        }

        public static AlertApproveResult ParseApproveResultJson(string json)
        {
            AlertApproveResult result = new AlertApproveResult();
            if (string.IsNullOrWhiteSpace(json)) return result;

            Dictionary<string, object> root = CreateSerializer().DeserializeObject(json.Trim()) as Dictionary<string, object>;
            if (root == null) return result;

            object alertObj;
            if (root.TryGetValue("alert", out alertObj))
            {
                result.Alert = ParseAlertRecord(alertObj as Dictionary<string, object>);
            }
            object actionObj;
            if (root.TryGetValue("action", out actionObj))
            {
                result.Action = ParseActionLogRecord(actionObj as Dictionary<string, object>);
            }
            return result;
        }

        public bool UpsertAlert(AlertRecord alert)
        {
            if (alert == null || string.IsNullOrEmpty(alert.AlertId)) return false;

            lock (_inboxLock)
            {
                AlertRecord existing;
                if (_inboxById.TryGetValue(alert.AlertId, out existing))
                {
                    int idx = _inboxOrder.IndexOf(existing);
                    if (idx >= 0)
                    {
                        _inboxOrder[idx] = alert;
                    }
                    else
                    {
                        _inboxOrder.Insert(0, alert);
                    }
                    _inboxById[alert.AlertId] = alert;
                    return false;
                }

                _inboxById[alert.AlertId] = alert;
                _inboxOrder.Insert(0, alert);
                while (_inboxOrder.Count > MaxInboxSize)
                {
                    AlertRecord oldest = _inboxOrder[_inboxOrder.Count - 1];
                    _inboxOrder.RemoveAt(_inboxOrder.Count - 1);
                    if (oldest != null && !string.IsNullOrEmpty(oldest.AlertId))
                    {
                        _inboxById.Remove(oldest.AlertId);
                    }
                }
                return true;
            }
        }

        public AlertRecord GetAlert(string alertId)
        {
            if (string.IsNullOrEmpty(alertId)) return null;
            lock (_inboxLock)
            {
                AlertRecord rec;
                return _inboxById.TryGetValue(alertId, out rec) ? rec : null;
            }
        }

        public List<AlertRecord> GetActiveAlerts()
        {
            List<AlertRecord> list = new List<AlertRecord>();
            lock (_inboxLock)
            {
                for (int i = 0; i < _inboxOrder.Count; i++)
                {
                    if (_inboxOrder[i].IsActive)
                    {
                        list.Add(_inboxOrder[i]);
                    }
                }
            }
            return list;
        }

        public List<AlertRecord> GetRecentAlerts(int maxCount)
        {
            List<AlertRecord> list = new List<AlertRecord>();
            if (maxCount <= 0) return list;
            lock (_inboxLock)
            {
                int count = Math.Min(maxCount, _inboxOrder.Count);
                for (int i = 0; i < count; i++)
                {
                    list.Add(_inboxOrder[i]);
                }
            }
            return list;
        }

        public int ActiveAlertCount
        {
            get
            {
                int count = 0;
                lock (_inboxLock)
                {
                    for (int i = 0; i < _inboxOrder.Count; i++)
                    {
                        if (_inboxOrder[i].IsActive) count++;
                    }
                }
                return count;
            }
        }

        public void Start(BotConfig config)
        {
            if (_disposed) return;

            CancellationTokenSource oldCts;
            CancellationTokenSource newCts;
            lock (_stateLock)
            {
                _config = config;
                oldCts = _loopCts;
                if (config == null || !config.AlertsEnabled)
                {
                    _loopCts = null;
                    _isConnected = false;
                    SetConnectionStatus("Paused");
                    newCts = null;
                }
                else
                {
                    newCts = new CancellationTokenSource();
                    _loopCts = newCts;
                }
            }

            if (oldCts != null)
            {
                try { oldCts.Cancel(); } catch { }
                try { oldCts.Dispose(); } catch { }
            }

            if (newCts != null)
            {
                _initialSyncCompleted = false;
                Task unusedWs = RunStreamLoopAsync(config, newCts.Token);
                Task unusedPoll = RunPollLoopAsync(config, newCts.Token);
            }
        }

        public void UpdateConfig(BotConfig config)
        {
            Start(config);
        }

        public void Stop()
        {
            CancellationTokenSource cts;
            lock (_stateLock)
            {
                cts = _loopCts;
                _loopCts = null;
                _isConnected = false;
            }
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
                try { cts.Dispose(); } catch { }
            }
            SetConnectionStatus("Paused");
        }

        private void SetConnectionStatus(string status)
        {
            if (string.Equals(_connectionStatus, status, StringComparison.Ordinal)) return;
            _connectionStatus = status;
            if (ConnectionStateChanged != null)
            {
                ConnectionStateChanged(status);
            }
        }

        private async Task RunStreamLoopAsync(BotConfig config, CancellationToken ct)
        {
            int attempt = 0;
            bool unauthorizedNotified = false;

            while (!ct.IsCancellationRequested && !_disposed)
            {
                string token = ResolveAuraToken(config);
                if (string.IsNullOrEmpty(token))
                {
                    _isConnected = false;
                    SetConnectionStatus("Missing AURA_API_KEY");
                    try
                    {
                        await Task.Delay(15000, ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    continue;
                }

                string wsUrl = BuildAlertsWsUrl(config.ApiUrl, token);
                SetConnectionStatus(attempt == 0 ? "Connecting…" : "Reconnecting…");

                bool closeUnauthorized = false;
                bool canceled = false;
                ClientWebSocket ws = null;
                try
                {
                    ws = new ClientWebSocket();
                    ws.Options.SetRequestHeader("Authorization", "Bearer " + token);
                    ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);

                    await ws.ConnectAsync(new Uri(wsUrl), ct).ConfigureAwait(false);
                    _isConnected = true;
                    attempt = 0;
                    unauthorizedNotified = false;
                    SetConnectionStatus("Connected");

                    closeUnauthorized = await ReceiveAlertsAsync(ws, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                }
                catch (Exception ex)
                {
                    if (ex.Message != null && ex.Message.IndexOf("1008", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        closeUnauthorized = true;
                    }
                }
                finally
                {
                    _isConnected = false;
                }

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

                if (canceled || ct.IsCancellationRequested || _disposed) return;

                if (closeUnauthorized)
                {
                    SetConnectionStatus("Unauthorized (1008)");
                    if (!unauthorizedNotified)
                    {
                        unauthorizedNotified = true;
                        if (ErrorOccurred != null)
                        {
                            ErrorOccurred("Alert stream unauthorized (code 1008). Check AURA_API_KEY in .env.");
                        }
                    }
                    try
                    {
                        await Task.Delay(30000, ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    continue;
                }

                int delayMs = ComputeBackoffDelayMs(attempt);
                attempt++;
                SetConnectionStatus("Reconnecting…");
                try
                {
                    await Task.Delay(delayMs, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private async Task<bool> ReceiveAlertsAsync(ClientWebSocket ws, CancellationToken ct)
        {
            byte[] buffer = new byte[16384];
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
                            int code = result.CloseStatus.HasValue ? (int)result.CloseStatus.Value : 0;
                            if (code == 0 && ws.CloseStatus.HasValue)
                            {
                                code = (int)ws.CloseStatus.Value;
                            }
                            return code == 1008;
                        }
                        if (result.Count > 0)
                        {
                            ms.Write(buffer, 0, result.Count);
                        }
                    }
                    while (!result.EndOfMessage);

                    if (result.MessageType == WebSocketMessageType.Text && ms.Length > 0)
                    {
                        string json = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                        HandleIncomingFrame(json);
                    }
                }
            }
            return false;
        }

        internal void HandleIncomingFrame(string json)
        {
            AlertFrame frame = ParseAlertFrame(json);
            if (!string.Equals(frame.Type, "alert", StringComparison.OrdinalIgnoreCase) ||
                frame.Alert == null ||
                string.IsNullOrEmpty(frame.Alert.AlertId))
            {
                return;
            }

            bool isNew = UpsertAlert(frame.Alert);
            if (frame.Replayed)
            {
                if (isNew)
                {
                    if (ReplayedAlertReceived != null)
                    {
                        ReplayedAlertReceived(frame.Alert);
                    }
                }
                else
                {
                    if (AlertUpdated != null)
                    {
                        AlertUpdated(frame.Alert);
                    }
                }
            }
            else
            {
                if (isNew)
                {
                    if (LiveAlertReceived != null)
                    {
                        LiveAlertReceived(frame.Alert);
                    }
                }
                else
                {
                    if (AlertUpdated != null)
                    {
                        AlertUpdated(frame.Alert);
                    }
                }
            }
        }

        public async Task<int> SyncAlertsNowAsync(CancellationToken ct)
        {
            string body = await SendRestAsync(HttpMethod.Get, "/v1/alerts?limit=50", null, ct).ConfigureAwait(false);
            List<AlertRecord> list = ParseAlertsListJson(body);
            bool isInitial = !_initialSyncCompleted;
            _initialSyncCompleted = true;
            return ProcessSyncedAlerts(list, isInitial);
        }

        internal int ProcessSyncedAlerts(IList<AlertRecord> serverAlerts, bool isInitialSync)
        {
            if (serverAlerts == null || serverAlerts.Count == 0) return 0;

            List<AlertRecord> newAlerts = new List<AlertRecord>();
            List<AlertRecord> updatedAlerts = new List<AlertRecord>();

            // Process oldest-to-newest so newest ends up at index 0 of _inboxOrder.
            for (int i = serverAlerts.Count - 1; i >= 0; i--)
            {
                AlertRecord incoming = serverAlerts[i];
                if (incoming == null || string.IsNullOrEmpty(incoming.AlertId)) continue;

                AlertRecord previous = GetAlert(incoming.AlertId);
                string prevStatus = previous != null ? previous.Status : null;
                bool isNew = UpsertAlert(incoming);

                if (isNew)
                {
                    if (incoming.IsActive)
                    {
                        newAlerts.Add(incoming);
                    }
                }
                else if (!string.Equals(prevStatus, incoming.Status, StringComparison.OrdinalIgnoreCase))
                {
                    updatedAlerts.Add(incoming);
                }
            }

            // Deliver updates first, then notify newest-last so UI focuses the newest alert.
            for (int i = 0; i < updatedAlerts.Count; i++)
            {
                if (AlertUpdated != null) AlertUpdated(updatedAlerts[i]);
            }

            for (int i = 0; i < newAlerts.Count; i++)
            {
                if (isInitialSync)
                {
                    if (ReplayedAlertReceived != null) ReplayedAlertReceived(newAlerts[i]);
                }
                else
                {
                    if (LiveAlertReceived != null) LiveAlertReceived(newAlerts[i]);
                }
            }

            return newAlerts.Count;
        }

        private async Task RunPollLoopAsync(BotConfig config, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && !_disposed)
            {
                try
                {
                    string token = ResolveAuraToken(config);
                    if (!string.IsNullOrEmpty(token))
                    {
                        await SyncAlertsNowAsync(ct).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch
                {
                    // Silent retry; WS loop reports connection state/auth errors.
                }

                try
                {
                    await Task.Delay(PollIntervalMs, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        public async Task<List<AlertRecord>> ListAlertsAsync(
            string status,
            string priority,
            string kind,
            int limit,
            CancellationToken ct)
        {
            int clampedLimit = Math.Max(1, Math.Min(200, limit <= 0 ? 50 : limit));
            List<string> queryParts = new List<string>();
            queryParts.Add("limit=" + clampedLimit);
            if (!string.IsNullOrEmpty(status)) queryParts.Add("status=" + Uri.EscapeDataString(status));
            if (!string.IsNullOrEmpty(priority)) queryParts.Add("priority=" + Uri.EscapeDataString(priority));
            if (!string.IsNullOrEmpty(kind)) queryParts.Add("kind=" + Uri.EscapeDataString(kind));

            string body = await SendRestAsync(HttpMethod.Get, "/v1/alerts?" + string.Join("&", queryParts.ToArray()), null, ct).ConfigureAwait(false);
            List<AlertRecord> list = ParseAlertsListJson(body);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                UpsertAlert(list[i]);
            }
            return list;
        }

        public async Task<AlertRecord> SendTestAlertAsync(string title, string body, string priority, CancellationToken ct)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            if (!string.IsNullOrEmpty(title)) payload["title"] = title;
            if (!string.IsNullOrEmpty(body)) payload["body"] = body;
            if (!string.IsNullOrEmpty(priority)) payload["priority"] = priority;

            string json = CreateSerializer().Serialize(payload);
            string resp = await SendRestAsync(HttpMethod.Post, "/v1/alerts/test", json, ct).ConfigureAwait(false);
            AlertRecord rec = ParseAlertRecordJson(resp);
            if (rec != null && !string.IsNullOrEmpty(rec.AlertId))
            {
                UpsertAlert(rec);
                if (AlertUpdated != null) AlertUpdated(rec);
            }
            return rec;
        }

        public async Task<AlertRecord> AcknowledgeAlertAsync(string alertId, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(alertId)) throw new ArgumentException("alertId is required.", "alertId");
            string path = "/v1/alerts/" + Uri.EscapeDataString(alertId) + "/ack";
            string resp = await SendRestAsync(HttpMethod.Post, path, "{}", ct).ConfigureAwait(false);
            return UpdateInboxFromResponse(resp, alertId, "acknowledged");
        }

        public async Task<AlertRecord> DismissAlertAsync(string alertId, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(alertId)) throw new ArgumentException("alertId is required.", "alertId");
            string path = "/v1/alerts/" + Uri.EscapeDataString(alertId) + "/dismiss";
            string resp = await SendRestAsync(HttpMethod.Post, path, "{}", ct).ConfigureAwait(false);
            return UpdateInboxFromResponse(resp, alertId, "dismissed");
        }

        public async Task<AlertRecord> SnoozeAlertAsync(string alertId, int minutes, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(alertId)) throw new ArgumentException("alertId is required.", "alertId");
            int clamped = Math.Max(1, Math.Min(10080, minutes <= 0 ? 30 : minutes));
            string path = "/v1/alerts/" + Uri.EscapeDataString(alertId) + "/snooze";
            string json = CreateSerializer().Serialize(new Dictionary<string, object> { { "minutes", clamped } });
            string resp = await SendRestAsync(HttpMethod.Post, path, json, ct).ConfigureAwait(false);
            return UpdateInboxFromResponse(resp, alertId, "snoozed");
        }

        public async Task<AlertApproveResult> ApproveActionAsync(string alertId, int actionIndex, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(alertId)) throw new ArgumentException("alertId is required.", "alertId");
            string path = "/v1/alerts/" + Uri.EscapeDataString(alertId) + "/approve";
            string json = CreateSerializer().Serialize(new Dictionary<string, object> { { "action_index", actionIndex } });
            string resp = await SendRestAsync(HttpMethod.Post, path, json, ct).ConfigureAwait(false);
            AlertApproveResult result = ParseApproveResultJson(resp);
            if (result.Alert != null && !string.IsNullOrEmpty(result.Alert.AlertId))
            {
                UpsertAlert(result.Alert);
                if (AlertUpdated != null) AlertUpdated(result.Alert);
            }
            return result;
        }

        private AlertRecord UpdateInboxFromResponse(string resp, string alertId, string fallbackStatus)
        {
            AlertRecord rec = ParseAlertRecordJson(resp);
            if (rec != null && !string.IsNullOrEmpty(rec.AlertId))
            {
                UpsertAlert(rec);
                if (AlertUpdated != null) AlertUpdated(rec);
                return rec;
            }

            AlertRecord existing = GetAlert(alertId);
            if (existing != null)
            {
                existing.Status = fallbackStatus;
                if (AlertUpdated != null) AlertUpdated(existing);
            }
            return existing;
        }

        private async Task<string> SendRestAsync(HttpMethod method, string relativePath, string jsonBody, CancellationToken ct)
        {
            BotConfig cfg;
            lock (_stateLock)
            {
                cfg = _config;
            }

            string token = ResolveAuraToken(cfg);
            if (string.IsNullOrEmpty(token))
            {
                throw new InvalidOperationException("AURA_API_KEY is missing in .env.");
            }

            string baseUrl = BuildHttpBaseUrl(cfg != null ? cfg.ApiUrl : string.Empty);
            string url = baseUrl + relativePath;

            using (HttpRequestMessage req = new HttpRequestMessage(method, url))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (jsonBody != null)
                {
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                }

                HttpResponseMessage response;
                try
                {
                    response = await _http.SendAsync(req, ct).ConfigureAwait(false);
                }
                catch (HttpRequestException ex)
                {
                    throw new HttpRequestException(CloudAiClient.FormatConnectionError(url, ex), ex);
                }

                using (response)
                {
                    byte[] raw = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    string body = Encoding.UTF8.GetString(raw);
                    if (!response.IsSuccessStatusCode)
                    {
                        int code = (int)response.StatusCode;
                        if (code == 401)
                        {
                            throw new HttpRequestException("AURA alert auth failed (401). Check AURA_API_KEY.");
                        }
                        if (code == 403)
                        {
                            throw new HttpRequestException("Insufficient scope (403). Approving actions requires an admin token.");
                        }
                        if (code == 404)
                        {
                            throw new HttpRequestException("Alert not found (404).");
                        }
                        string snippet = body.Length > 220 ? body.Substring(0, 220) + "..." : body;
                        throw new HttpRequestException(string.Format("AURA alerts API returned {0}: {1}", code, snippet));
                    }
                    return body;
                }
            }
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

        private static bool GetBool(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict.TryGetValue(key, out val) && val != null)
            {
                if (val is bool) return (bool)val;
                bool parsed;
                if (bool.TryParse(val.ToString(), out parsed)) return parsed;
            }
            return false;
        }

        private static string DefaultIfEmpty(string value, string fallback)
        {
            return string.IsNullOrEmpty(value) ? fallback : value;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
            _http.Dispose();
        }
    }
}
