# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and this project adheres to [Semantic Versioning](https://semver.org/).

## [Unreleased]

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
