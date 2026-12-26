# DesktopBot TODO

- [x] Inspect sprite sheet (`ANI/hoodie_bot_sprite_sheet.png`: 2544x2280, 6x6 grid of 424x380 cells, transparent RGBA)
- [x] Create `sprites.json` manifest mapping all 6 animation rows & frame sequences
- [x] Implement `src/Models.cs` (config, sprite manifest, chat messages, states)
- [x] Implement `src/ConfigStore.cs` (load/save `config.json`, system prompt generation, startup toggle)
- [x] Implement `src/DirectiveParser.cs` (parse `[anim:...]` tags from Cloud AI replies)
- [x] Implement `src/SpriteEngine.cs` (pre-sliced `CroppedBitmap` frames, low-CPU FPS timer, state machine)
- [x] Implement `src/CloudAiClient.cs` (OpenAI-compatible, Gemini, Anthropic, Custom REST JSON via TLS 1.2 `HttpClient`)
- [x] Implement `src/VoiceEngine.cs` (in-process `System.Speech` STT + TTS with barge-in & zero idle mic overhead)
- [x] Implement `src/GlobalHotkey.cs` (Win32 `RegisterHotKey` for `Alt+V` / configurable hotkey)
- [x] Implement `src/MainWindow.cs` (transparent topmost character window, drag vs click-to-talk, subtitle pill, fallback text input)
- [x] Implement `src/SettingsWindow.cs` (provider/API key/voice/appearance settings + connection & voice test)
- [x] Implement `src/TrayManager.cs` (character tray icon, quick controls, animation preview menu)
- [x] Implement `src/Program.cs` (single-instance mutex & WPF entry point)
- [x] Implement `tests/BotUnitTests.cs` (unit tests for directive parser, sprite grid math, config store, and Cloud AI serialization/parsing)
- [x] Create `build.ps1` & `app.manifest` (DPI-aware standalone `DesktopBot.exe` build + automated test runner)
- [x] Compile, run unit tests, and smoke-test `DesktopBot.exe`
