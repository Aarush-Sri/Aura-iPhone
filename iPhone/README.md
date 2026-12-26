# Jolly for iPhone (iOS 17+)

Native SwiftUI companion app for the **AURA Cloud API**, built with the exact matte-obsidian Dynamic Island design system, animated hoodie-bot sprite, semantic colors, and Markdown renderer from the desktop client.

---

## What's Inside

- **Exact desktop theme parity** (`Shared/JollyTheme.swift`): `#0A0A0C` canvas, `#101013 → #050507` matte obsidian Dynamic Island shell, single-pixel hairline rims, orange listening (`#FF9F0A`), muted zinc thinking (`#A1A1AA`), green talking (`#30D158`), red urgent (`#FF453A`), and the 5-bar reactive waveform.
- **Animated Jolly sprite** (`Jolly/Resources/hoodie_bot_sprite_sheet.png` + `sprites.json`): 6×6 grid (424×380 cells) reacting to `[anim:...]` tags and tone inference (`idle`, `listening`, `thinking`, `talking`, `happy`, `surprised`, `sleepy`, `annoyed`).
- **Always-on wake word in the background** (`Jolly/Services/WakeWordEngine.swift`):
  - Uses on-device `SFSpeechRecognizer` with `UIBackgroundModes = [audio]` so it stays active when you switch apps or lock the screen.
  - Default wake phrase: **`hey jolly`** (customizable in Settings).
  - Automatically rolls recognition tasks every ~48 seconds to work around Apple's ~60s continuous speech-recognition cap.
  - Supports trailing commands out of the box (e.g. *"Hey Jolly, what's on my calendar?"* sends immediately without waiting).
  - Pauses automatically during replies and phone calls, then resumes when finished.
- **Realtime full-duplex voice** (`AuraVoiceClient.swift` + `PcmAudioEngine.swift`): connects to `WS /v1/voice/ws` sending 16 kHz mono Int16 PCM and playing 24 kHz mono Int16 PCM with instant barge-in / interrupt.
- **Universal REST chat & memory** (`AuraChatClient.swift`): `POST /v1/assistant/message`, `GET /v1/assistant/status`, `GET /v1/memory`, `GET /health`. API key is stored securely in the **iOS Keychain**.
- **Proactive alerts** (`AuraAlertClient.swift` + `NotificationManager.swift`): persistent `WS /v1/alerts/ws` stream with exponential backoff (`1s → 2s → 4s → 8s → 16s → 30s`), REST polling fallback, `Acknowledge` / `Snooze 30m` / `Dismiss` buttons directly on iOS notifications, `Approve` suggested actions, test alert trigger, and optional spoken alerts via `AVSpeechSynthesizer`.
- **Dynamic Island Live Activity** (`JollyWidget/`): mirrors Jolly's standby / listening / thinking / talking / alert state directly in the iPhone Dynamic Island and Lock Screen.
- **Siri, Shortcuts & Action Button** (`Jolly/Intents/JollyIntents.swift`): `Start Jolly Voice`, `Ask Jolly`, and `Toggle Jolly Standby` App Intents so you can summon Jolly even if the app was force-quit.

---

## Building & Sideloading

Because iOS apps can only be compiled with Apple's Xcode toolchain on macOS, there are two easy ways to get `Jolly.ipa`:

### Option A — Build on GitHub Actions (No Mac Needed!)
1. Push this repo (or just the `iPhone/` folder with `.github/workflows/build-ipa.yml` placed at repo root `.github/workflows/build-ipa.yml`) to GitHub.
2. Open the **Actions** tab → run **Build iOS IPA** (runs on `macos-15`).
3. Download the **`Jolly-iOS-unsigned-ipa`** artifact containing `Jolly.ipa`.
4. Sideload `Jolly.ipa` using **SideStore**, **AltStore**, **Sideloadly**, or **Feather**.

### Option B — Build Locally on a Mac
```bash
cd iPhone
brew install xcodegen
xcodegen generate
open Jolly.xcodeproj
```
Select your Apple ID team under **Signing & Capabilities** for both `Jolly` and `JollyWidget`, pick your iPhone, and hit **Run** (or archive an `.ipa`).

> **Note for Free Apple ID sideloaders:** Some free-account sideloaders skip app extensions or limit bundle IDs. If your sideloader complains about `JollyWidget`, remove the `JollyWidget` target and `dependencies` entry from `project.yml` and regenerate — the main app handles missing Live Activities gracefully.

---

## First-Run Setup on iPhone

1. Make sure your AURA server is reachable from your iPhone:
   - **Same Wi-Fi:** bind AURA to `0.0.0.0:8000` and use `http://<YOUR_PC_LAN_IP>:8000` (e.g. `http://192.168.1.42:8000`) — `localhost` on iPhone points to the phone itself, not your PC.
   - **Away from home (recommended):** use **Tailscale** or an HTTPS reverse proxy / tunnel (e.g. Cloudflare Tunnel) and paste that URL in Settings.
2. Open **Jolly** → tap the gear icon (**Settings**).
3. Enter your **Server URL** and **API Key** (saved in iOS Keychain), tap **Test Connection**, and hit **Save**.
4. Tap **Standby** on the main screen to start wake-word listening (allow Microphone + Speech Recognition + Notifications when prompted).

---

## Important iOS Background Behavior Notes

- iOS displays the **orange microphone indicator** whenever background wake-word listening is active — that is required by Apple for all third-party apps.
- Background wake-word stays alive while you switch apps or lock the screen as long as **Standby** is turned on and the app has **not** been force-quit from the App Switcher.
- Third-party iOS apps cannot wake from a completely force-quit state like *"Hey Siri"*. Binding the **Action Button** (or **Back Tap**) to **Start Jolly Voice** gives you instant hands-free launch even after a reboot.
- For **instant background alerts when Standby is off**, AURA would need APNs push notifications wired to a signed Apple Developer certificate (which free sideloading does not support). While Standby is on, the live `WS /v1/alerts/ws` stream stays connected continuously.
