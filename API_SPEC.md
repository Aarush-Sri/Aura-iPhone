# AURA Cloud API — External Integration Spec

Use this specification to connect any external app (Windows client, iOS/Siri Shortcuts, web frontend, automation script, or other AI agents) to AURA.

> Machine-readable OpenAPI 3.1 schema:
> - Live endpoint: `GET /openapi.json`
> - Interactive docs: `GET /docs` (Swagger UI) and `GET /redoc`
> - Exported file in repo: [`openapi.json`](./openapi.json)

---

## 1. Base URL & Authentication

- **Local Base URL:** `http://localhost:8000`
- **Cloud Base URL:** `https://<your-deployed-host>`
- **Authentication:** HTTP Bearer Token (required on all `/v1/*` endpoints)
  ```http
  Authorization: Bearer <YOUR_AURA_API_KEY>
  ```
- **Scopes:**
  - `assistant` — required for `/v1/assistant/status` and `/v1/assistant/message`
  - `memory` — required for `/v1/memory`
  - `admin` — grants all scopes

---

## 2. Endpoints

### `GET /health`
Unauthenticated liveness probe.

**Response `200 OK`:**
```json
{
  "status": "ok",
  "service": "aura-cloud",
  "version": "0.1.0"
}
```

---

### `GET /v1/assistant/status`
Returns server status, configured AI providers/models, health, and active session count.

**Headers:** `Authorization: Bearer <token>` (scope: `assistant`)

**Response `200 OK`:**
```json
{
  "status": "ok",
  "service": "aura-cloud",
  "version": "0.1.0",
  "environment": "development",
  "providers": [
    {
      "name": "groq",
      "model": "openai/gpt-oss-120b",
      "configured": true,
      "healthy": true,
      "last_error": null
    }
  ],
  "memory_sessions": 3,
  "timestamp": "2026-11-30T06:50:00Z"
}
```

---

### `POST /v1/assistant/message`
Universal endpoint for both natural-language chat and structured app/device commands.

**Headers:**
```http
Authorization: Bearer <token>
Content-Type: application/json
```

**Request Body (`application/json`):**

| Field | Type | Required | Default | Description |
|---|---|---|---|---|
| `message` | `string \| null` | Conditional* | `null` | Natural-language prompt (or `/command args` shorthand). |
| `command` | `string \| null` | Conditional* | `null` | Structured command name (e.g. `"ac.set"`, `"notes.create"`). |
| `arguments` | `object` | No | `{}` | JSON parameters for `command`. |
| `session_id` | `string \| null` | No | auto-generated | Pass back the previous `session_id` to continue conversation memory. |
| `source` | `string` | No | `"api"` | Calling app identifier (e.g. `"windows"`, `"ios"`, `"siri"`, `"myapp"`). |
| `preferred_provider` | `string \| null` | No | `null` | Force a specific provider or model (e.g. `"groq"`, `"gemini"`, `"openrouter"`, `"ollama"`, `"ollama/qwen3.5:latest"`, `"phi4-mini:latest"`, `"minimax-m3.1-flash:cloud"`, `"llama3.2:1b"`). |
| `complexity` | `"auto" \| "simple" \| "standard" \| "complex"` | No | `"auto"` | Hint for automatic tier routing. |
| `context` | `object` | No | `{}` | Extra runtime context from the client app. |

*\*At least one of `message` or `command` must be non-empty.*

**Response `200 OK`:**
```json
{
  "request_id": "req_a1b2c3d4e5f6",
  "session_id": "sess_1234567890ab",
  "reply": "Hello! How can I assist you today?",
  "provider": "groq",
  "model": "openai/gpt-oss-120b",
  "complexity": "simple",
  "parsed_command": {
    "type": "natural_language",
    "command": null,
    "arguments": {}
  },
  "fallback_used": false,
  "latency_ms": 420,
  "created_at": "2026-11-30T06:50:01Z"
}
```

---

### `GET /v1/memory`
Retrieve persisted conversation history.

**Headers:** `Authorization: Bearer <token>` (scope: `memory`)

**Query Parameters:**
- `session_id` (`string`, optional) — filter to one conversation
- `limit` (`integer`, default `50`, range `1..200`) — max entries returned

**Response `200 OK`:**
```json
{
  "session_id": "sess_1234567890ab",
  "entries": [
    {
      "id": 1,
      "session_id": "sess_1234567890ab",
      "role": "user",
      "content": "Hello",
      "source": "windows",
      "provider": null,
      "model": null,
      "metadata": {},
      "created_at": "2026-11-30T06:50:00Z"
    }
  ],
  "total": 1
}
```

---

### Manager, Skills, OpenAPI Importer, Devices & WebSocket

| Endpoint | Scope | Purpose |
|---|---|---|
| `WS /v1/assistant/ws` | `assistant` | Real-time WebSocket (`Authorization: Bearer <token>` header or `?token=<token>`) |
| `POST /v1/providers/reset` | `admin` | Clear circuit-breaker cooldowns (`?provider=<name>` optional) |
| `GET /v1/skills` | `assistant` | List built-in (`system.health`, `system.time`, `memory.search`, `api.send`, `device.send`), custom Python (`aura/skills/custom.py`), HTTP, local, and OpenAPI-imported skills |
| `POST /v1/skills/register` | `admin` | Register a dynamic HTTP/webhook or local skill |
| `POST /v1/skills/{skill}/execute` | `assistant` | Execute a skill with JSON `arguments` (`confirmed: true` if `requires_confirmation` is enabled) |
| `POST /v1/integrations/import` | `admin` | Import an OpenAPI JSON spec (`spec` or `spec_url`) into callable AURA skills |
| `GET /v1/devices` | `assistant` | List registered local bridge / hardware devices |
| `POST /v1/devices/register` | `admin` | Register or refresh a device heartbeat |
| `POST /v1/devices/command` | `assistant` | Queue a command for a registered device |
| `GET /v1/devices/{device_id}/commands` | `assistant` | Poll queued or recent commands (`?status=queued` optional) |
| `POST /v1/devices/commands/{command_id}/ack` | `assistant` | Acknowledge completion/failure of a device command |

---

## 3. Error Codes

| HTTP Status | Meaning |
|---|---|
| `400` | Unknown or unconfigured `preferred_provider` |
| `401` | Missing or invalid Bearer token |
| `403` | Token valid, but missing required scope (`assistant` or `memory`) |
| `422` | Validation error (e.g., both `message` and `command` missing/blank) |
| `502` | All configured AI providers failed |
| `503` | Server `AURA_API_KEYS` is not configured |

---

## 4. Quick Client Snippets

### Python (`httpx` / `requests`)
```python
import requests

resp = requests.post(
    "http://localhost:8000/v1/assistant/message",
    headers={"Authorization": "Bearer dev-aura-key"},
    json={
        "message": "Summarize my unread tasks",
        "source": "external-python-app",
        # Optional: "preferred_provider": "qwen3.5:latest",
    },
    timeout=60,
)
resp.raise_for_status()
data = resp.json()
print(data["reply"], data["session_id"])
```

### JavaScript / TypeScript (`fetch`)
```javascript
const res = await fetch("http://localhost:8000/v1/assistant/message", {
  method: "POST",
  headers: {
    "Authorization": "Bearer dev-aura-key",
    "Content-Type": "application/json",
  },
  body: JSON.stringify({
    message: "Hello AURA",
    source: "web-app",
  }),
});
const data = await res.json();
console.log(data.reply);
```

### Structured Command Example (`curl`)
```bash
curl -X POST http://localhost:8000/v1/assistant/message \
  -H "Authorization: Bearer dev-aura-key" \
  -H "Content-Type: application/json" \
  -d '{
    "command": "ac.set",
    "arguments": {"temperature": 22},
    "source": "smart-home"
  }'
```
