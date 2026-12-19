# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and this project adheres to [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- **Head tracking → right analog stick** (default): head yaw/pitch tilt the virtual Xbox 360 right stick as a true analog axis — 2° deadzone, linear ramp to full deflection at 25°, profile `lookSensitivity` (0.1–3.0) and `invertY`, merged and clamped to ±1 with the keyboard `Look*` actions. Yaw is a compass-like heading wrapped to ±180° (a full 360° turn returns to the center heading) and pitch is limited to ±90°. **Auto-recenter:** when the head stops moving for ~150 ms (tiny movements and sensor noise below ~12°/s are treated as stillness) the pose resets to (0, 0) and the stick returns to center automatically, even with natural micro-movements of the head; the next movement starts from center.
- New server options `Server:HeadLook` (default `true`), `Server:HeadLookMaxAngleDegrees` (default `25`), `Server:HeadLookDeadzoneDegrees` (default `2`); `GET /api/status` exposes `headLookEnabled`.
- New WebSocket message `{"type":"lookRecenter"}` to make the current head pose the new stick center, sent by the app on (re)connect, pause → resume and from the new **Ricentra** pill in the HUD; the pose is also reset at server start and on pause.
- Android Connection screen shows **Head tracking → stick destro** (and notes when mouse look is active); HUD, pause and onboarding copy updated.
- **Windows 11 Start menu launcher**: `install-start-menu.cmd` / `install-start-menu.ps1` install the server per-user in `%LOCALAPPDATA%\Programs\DavidsCardboard` and add **David's Cardboard** to the Start menu with the server icon; `launch-server.vbs` starts the server in the system tray without a console window and opens the dashboard (or only opens it when the server is already running). `-LinkOnly`, `-Source`, `-InstallDir` and `-Uninstall` are supported.
- **APK download from the web UI**: the dashboard header links **APK Android** and the server serves `/DavidsCardboard.apk` (from `wwwroot/`, with a dev fallback to the Android build output). The release server bundle includes the APK so it is always downloadable from the running server.

### Changed

- **Mouse look is now opt-in**: `Server:MouseLook` defaults to `false`; when enabled it still moves the desktop cursor from head tracking alongside the right stick. Keyboard `Look*` actions stay additive on the right stick.
- Pause now suspends head tracking too: the head pose is zeroed, the right stick returns to neutral and `look` messages are ignored.
- Test suites expanded: 223 .NET tests (78 core + 145 server), 61 Android JVM tests, 115 smoke-test checks.

## [0.1.0] - 2026-12-19

First public release.

### Added

- **Windows companion server** (ASP.NET Core 8, `net8.0-windows`): REST API, WebSocket hub, web dashboard (`wwwroot/`) and dark/cyan theme.
- **Low-latency screen streaming**: DXGI Desktop Duplication with GPU downscale and GDI fallback, JPEG (default) or uncompressed BMP codec switchable at runtime (`GET/POST /api/stream`, saved in `stream.json`), content-driven capture thread at `Highest` priority on a `High` priority process, per-session one-frame `DropOldest` delivery.
- **Virtual Xbox 360 gamepad** via ViGEmBus with diagnostic fallback when the driver is missing or `UseVirtualGamepad` is disabled.
- **Binding engine** (C# core + Kotlin mirror): 16 actions, W3C `KeyboardEvent.code` tokens, mouse buttons and wheel tokens (`MouseLeft/Right/Middle/Back/Forward`, `WheelUp/Down/Left/Right` with ~140 ms wheel pulses), one input → one action, up to 4 inputs per action, JSON profile `schemaVersion 1` shared in `shared/default-profile.json` ("WASD Classico").
- **Profile editor** in the dashboard (listen mode for keys and mouse, 15 s capture, with suppression suspended) and in the Android app (quick keyboard grid, Mouse (PC) section, physical keyboard capture).
- **Emergency pause of the binding test**: dashboard button and banner, global `Ctrl Left + Alt Left + P` shortcut, tray menu, `POST /api/pause`. While paused inputs pass through, the pad is neutral, mouse look and listen mode are suspended.
- **Head tracking → mouse look**: `TYPE_GAME_ROTATION_VECTOR` (fallback `TYPE_ROTATION_VECTOR`), relative rotation-matrix deltas free of gimbal lock, `Look*` right-stick actions independent from mouse look.
- **Shared SBS layout**: scale 50 %–200 % (above 100 % = 2× centre-cropped zoom) and distance −25 %…+25 %, 1 % resolution, 5 % steps in HUD/dashboard, arrow-key shortcuts on the dashboard, WebSocket `sbs` sync, `GET/POST /api/sbs`, saved in `sbs.json`.
- **Android viewer app** (Kotlin 2.0.21, Jetpack Compose, `minSdk 26`, `targetSdk 35`): three tabs (Connessione, Binding, Visore), full-screen immersive stereo viewer, duplicated HUD with fps, network latency pill (`Rete xx ms`), pause pill, sensor status, SBS controls and tap-to-hide, low-latency Wi-Fi lock, RGB_565 decoding with rotating bitmaps, automatic reconnection.
- **Windows system tray icon** (`TrayIconService`): minimal icon in the dashboard theme (multi-size ICO 16–64 px plus SVG source, embedded in the executable), live tooltip, dark/cyan context menu with dashboard, status, pause/resume test binding and clean exit; served at `GET /favicon.ico` as the dashboard favicon; can be disabled with `Server:ShowTrayIcon=false`.
- **Tests and tooling**: 196 xUnit tests (72 core + 124 server), 60 Android JVM tests, end-to-end `scripts/smoke-test.ps1` (105 checks), GitHub Actions CI and tag-based release workflow, issue and PR templates.
- **Documentation** in English under `docs/` and a landing `README.md`.

[Unreleased]: https://github.com/deaddavi/davids-cardboard/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/deaddavi/davids-cardboard/releases/tag/v0.1.0
