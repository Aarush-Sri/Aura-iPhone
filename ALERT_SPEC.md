# AURA Alert & Notification Client Spec

## 1. Base URL & Auth
- **REST Base URL:** `http://<HOST>:<PORT>` (default local: `http://localhost:8000`)
- **WebSocket URL:** `ws://<HOST>:<PORT>/v1/alerts/ws` (`wss://` in HTTPS deployments)
- **Auth:**
  - REST: `Authorization: Bearer <AURA_API_KEY>`
  - WebSocket: `Authorization: Bearer <AURA_API_KEY>` OR query param `?token=<AURA_API_KEY>`
- **Required Scopes:**
  - `assistant` — WebSocket stream, list, test, ack, dismiss, snooze, action log
  - `admin` — approve (`POST /v1/alerts/{alert_id}/approve`)
- Unauthorized WebSocket connections close with code `1008`.

---

## 2. Live Stream (`WS /v1/alerts/ws`)
Open a persistent WebSocket on app startup. Reconnect with exponential backoff (e.g. `1s → 2s → 4s → max 30s`) on disconnect.

### Incoming Frame Format

Live alert:
```json
{
  "type": "alert",
  "alert": {
    "alert_id": "alrt_a1b2c3d4e5f6",
    "source": "gmail",
    "item_key": "gmail:18f2a9c",
    "priority": "high",
    "kind": "alert",
    "title": "Client meeting moved to 2 PM",
    "body": "The client rescheduled today's sync from 3 PM to 2 PM.",
    "reason": "Time-sensitive schedule change",
    "suggested_actions": [
      {
        "skill": "google.calendar_events",
        "label": "Check Calendar",
        "arguments": {}
      }
    ],
    "status": "pending",
    "created_at": "2026-12-25T17:58:00+00:00",
    "delivered_at": null,
    "snoozed_until": null
  }
}
```

Missed alert replayed right after connecting:
```json
{
  "type": "alert",
  "replayed": true,
  "alert": { "...same AlertRecord with status: \"delivered\"..." }
}
```

### Field Reference (`AlertRecord`)
- `alert_id`: unique ID (`alrt_*` for alerts, `dgst_*` for scheduled digest bundles)
- `source`: origin (`"gmail"`, `"calendar"`, `"drive"`, `"ble_ac"`, `"proactive"`, `"test"`, or workspace ID)
- `item_key`: source dedup key (`string | null`)
- `priority`: `"low" | "normal" | "high" | "urgent"`
- `kind`: `"alert" | "digest"`
- `title`: short headline
- `body`: concise summary (may contain `\n` bullet lines for digest bundles)
- `reason`: why AURA triggered this alert
- `suggested_actions`: `Array<{ skill, label, arguments }>` (may be empty `[]`)
- `status`: `"pending" | "delivered" | "acknowledged" | "dismissed" | "snoozed"`
- `created_at` / `delivered_at` / `snoozed_until`: ISO-8601 UTC timestamps (`null` if unset)

### Recommended Client Handling
1. Deduplicate by `alert.alert_id` (upsert into local inbox list).
2. On live frames (`replayed` not `true`):
   - Trigger OS notification (`title`, `body`, tag = `alert_id`).
   - Optionally highlight urgent/high (`priority === "urgent" || "high"`).
   - Optionally speak `title + body` via local OS TTS if voice alerts are enabled in the desktop app.
3. On replayed frames (`replayed === true`):
   - Add to inbox silently or show a single grouped summary so reconnects don't spam OS toasts.

---

## 3. REST Endpoints

| Method | Path | Scope | Body / Query | Response |
|---|---|---|---|---|
| `GET` | `/v1/alerts` | `assistant` | Query: `status?`, `priority?`, `kind?`, `limit?` (`1–200`, default `50`) | `{ "alerts": AlertRecord[], "total": number }` |
| `POST` | `/v1/alerts/test` | `assistant` | Optional `{ "title"?, "body"?, "priority"? }` | `AlertRecord` |
| `POST` | `/v1/alerts/{alert_id}/ack` | `assistant` | — | `AlertRecord` (`status: "acknowledged"`) |
| `POST` | `/v1/alerts/{alert_id}/dismiss` | `assistant` | — | `AlertRecord` (`status: "dismissed"`) |
| `POST` | `/v1/alerts/{alert_id}/snooze` | `assistant` | Optional `{ "minutes": 1–10080 }` *(row truncated in pasted spec; path/field inferred)* | `AlertRecord` (`status: "snoozed"`) |
| `POST` | `/v1/alerts/{alert_id}/approve` | `admin` | `{ "action_index": 0 }` | `{ "alert": AlertRecord, "action": ActionLogRecord }` |
| `GET` | `/v1/actions/log` | `assistant` | Query: `limit?` (`1–200`, default `50`) | `{ "actions": ActionLogRecord[], "total": number }` |

### `ActionLogRecord`
```json
{
  "action_id": "act_1234567890ab",
  "alert_id": "alrt_a1b2c3d4e5f6",
  "skill": "google.calendar_events",
  "arguments": {},
  "policy": "approved",
  "success": true,
  "result": {},
  "error": null,
  "created_at": "2026-12-25T17:59:00+00:00"
}
```

### Error Codes
- `401` / `403`: missing/invalid Bearer token or insufficient scope (`approve` requires `admin`)
- `404`: `alert_id` not found
- `400`: invalid `action_index`, no `suggested_actions`, or action executor unavailable

---

## 4. Quick End-to-End Smoke Test

1. Connect desktop app to `ws://localhost:8000/v1/alerts/ws?token=<AURA_API_KEY>`.
2. Run:
   ```bash
   curl -X POST http://localhost:8000/v1/alerts/test \
     -H "Authorization: Bearer <AURA_API_KEY>" \
     -H "Content-Type: application/json" \
     -d '{"title":"Desktop Test","body":"Connected successfully","priority":"high"}'
   ```
3. Verify the WebSocket receives `{"type":"alert","alert":{...}}` and the desktop OS notification appears.
4. Click **Acknowledge** → verify `POST /v1/alerts/<alert_id>/ack` returns `status: "acknowledged"`.

---

> Source of truth: `aura/main.py`, `aura/schemas.py`, `aura/engines/action.py`.
> Note: `AURA_PROACTIVE_ENABLED` defaults to `false`, so automatic background alerts only fire once it's enabled (though `POST /v1/alerts/test` always works immediately).
