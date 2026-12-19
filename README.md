# David's Cardboard

<p align="center">
  <img src="server/src/DavidsCardboard.Server/Assets/DavidsCardboard.svg" width="88" alt="David's Cardboard icon: a cyan VR headset on a dark rounded square">
</p>

<p align="center">
  <strong>Turn an Android phone into a DIY Cardboard VR headset for your Windows PC.</strong><br>
  Stereo desktop streaming, head tracking → mouse look, keyboard and mouse bindings, and a virtual Xbox 360 gamepad — all over your local network.
</p>

<p align="center">
  <a href="https://github.com/deaddavi/davids-cardboard/actions/workflows/ci.yml"><img src="https://github.com/deaddavi/davids-cardboard/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="https://github.com/deaddavi/davids-cardboard/actions/workflows/release.yml"><img src="https://github.com/deaddavi/davids-cardboard/actions/workflows/release.yml/badge.svg" alt="Release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-39e6ff.svg" alt="License: MIT"></a>
  <img src="https://img.shields.io/badge/.NET-8.0-512BD4.svg" alt=".NET 8">
  <img src="https://img.shields.io/badge/Android-8.0%2B-3DDC84.svg" alt="Android 8.0+">
</p>

![Dashboard](docs/images/dashboard.png)

## What it does

David's Cardboard is made of two halves that talk to each other over LAN:

- **Android app (the headset)** — a native Kotlin + Jetpack Compose app that shows the PC screen in Cardboard split-screen stereo, reads the phone's rotation sensor and streams head movement back to the PC. The app UI is in Italian.
- **Windows companion server** — an ASP.NET Core 8 app that captures the desktop, applies your binding profile to keyboard and mouse input, drives a virtual Xbox 360 controller through ViGEmBus, moves the mouse from head tracking and serves a dark/cyan web dashboard.

### Highlights

- **Low-latency stereo streaming** — DXGI Desktop Duplication with a D3D11 GPU downscale (GDI fallback), JPEG or uncompressed BMP (switchable live), 30 fps at 960 px, content-driven capture on a dedicated `Highest` priority thread, one-frame back-pressure (`DropOldest`).
- **Cardboard split-screen** — one half per eye, duplicated HUD, network latency pill, calibration-free head tracking, tap-to-hide HUD.
- **SBS layout sync** — screen scale **50 %–200 %** (above 100 % = center-cropped zoom) and distance **−25 %…+25 %**, adjustable from the phone, from the HUD or from the PC dashboard, with live WebSocket sync and arrow-key shortcuts on the dashboard.
- **Head tracking → mouse look** — relative yaw/pitch deltas computed from rotation matrices (no gimbal lock), sent as `look` messages and applied with `SendInput`. Independent from the right gamepad stick.
- **Binding engine** — 16 game actions, physical keyboard tokens (`KeyboardEvent.code`), mouse buttons and wheel tokens, one input → one action, up to 4 inputs per action, JSON profile shared by server, dashboard and app.
- **Virtual Xbox 360 gamepad** — ViGEmBus sink with a diagnostic mode when the driver is missing: streaming, bindings, mouse look and the dashboard keep working.
- **Emergency pause** — dashboard button/banner, tray menu, global `Ctrl Left + Alt Left + P`, or `POST /api/pause`: inputs pass through untouched, the pad is neutral, mouse look is suspended.
- **Web dashboard + matching tray icon** — live status, gamepad visualizer, bindings editor with listen mode for keys and mouse, SBS layout, stream codec, profile settings, and a minimal Windows system tray icon with the same icon and theme.

## How it fits together

```mermaid
flowchart LR
    subgraph PC["Windows PC"]
        direction TB
        KM["Physical keyboard and mouse"] -->|"WH_KEYBOARD_LL + WH_MOUSE_LL<br/>(bound input is suppressed)"| BE["BindingEngine<br/>profile + pressed keys → actions → GamepadState"]
        BE --> PAD["Virtual Xbox 360 gamepad<br/>(ViGEmBus)"]
        BE -->|"state changes"| HUB["ClientHub<br/>REST /api/* · WebSocket"]
        HUB -->|"look (dx, dy)"| LOOK["Mouse look<br/>(SendInput)"]
        HUB <-->|"state · sbs · REST"| DASH["Web dashboard + system tray<br/>http://PC:8765"]
    end

    subgraph PHONE["Android phone"]
        direction TB
        VIEW["Stereo split-screen view<br/>left eye | right eye"]
        SENSOR["Rotation vector<br/>→ dx/dy radians"]
        EDITOR["Binding editor"]
    end

    HUB -->|"JPEG / BMP frames"| VIEW
    SENSOR -->|"look (dx, dy)"| HUB
    HUB <-->|"profile · sbs · stream · pause"| EDITOR
```

The binding profile and settings live on the server. The web dashboard and the Android app are two editors for the same profile, synchronised in real time over WebSocket.

## Repository layout

| Path | Contents |
|---|---|
| `server/` | .NET 8 solution: `DavidsCardboard.Core` (pure, deterministic binding engine, models, SBS layout, codec tokens), `DavidsCardboard.Server` (ASP.NET Core companion server for Windows), `DavidsCardboard.Core.Tests` (72 xUnit tests) and `DavidsCardboard.Server.Tests` (124 xUnit tests). |
| `android/` | Native Android app in Kotlin + Jetpack Compose (`minSdk 26`, `targetSdk 35`), 60 JVM tests. |
| `shared/default-profile.json` | The **WASD Classico** default profile — single source of truth for the server and the app. |
| `scripts/smoke-test.ps1` | End-to-end smoke test of the server (REST, simulated keyboard/mouse input, WebSocket, frames, pause, dashboard). |
| `docs/` | Architecture, server, streaming, bindings, API, Android app, testing, troubleshooting and security notes. |
| `.github/` | CI and release workflows, issue templates and PR template. |

## Quick start

### 1. Run the Windows server

Requirements: Windows 10/11 x64, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). For the virtual gamepad, install [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) (optional: without it the server starts in diagnostic mode).

```powershell
# from the repository root
dotnet build server\src\DavidsCardboard.Server\DavidsCardboard.Server.csproj -c Release
server\src\DavidsCardboard.Server\bin\Release\net8.0-windows\DavidsCardboard.Server.exe
```

Or `dotnet run --project server\src\DavidsCardboard.Server -c Release`.

The server listens on `http://0.0.0.0:8765` so the phone can reach it over LAN. Open the dashboard at **http://127.0.0.1:8765/** and look for the tray icon in the Windows notification area.

Prefer a prebuilt package? Download the latest `DavidsCardboard-server-win-x64.zip` from [Releases](https://github.com/deaddavi/davids-cardboard/releases), extract it and run `DavidsCardboard.Server.exe` — the self-contained build does not need .NET installed.

### 2. Install the Android app

Requirements: Android 8.0+ (API 26) with a gyroscope for head tracking, phone and PC on the same Wi-Fi/LAN, a Cardboard-style viewer (phone in landscape).

```powershell
cd android
.\gradlew.bat assembleDebug
adb install -r app\build\outputs\apk\debug\app-debug.apk
```

Or download `DavidsCardboard-0.1.0-debug.apk` from [Releases](https://github.com/deaddavi/davids-cardboard/releases) (debug-signed, install with "unknown sources" allowed).

Building the app needs JDK 17 and the Android SDK (platform 35, build-tools 34.0.0). See [docs/android-app.md](docs/android-app.md) for the three tabs, SBS layout details and head tracking.

### 3. Connect

1. Find the PC's LAN IP with `ipconfig` (for example `192.168.1.20`).
2. In the app open **Connessione**, enter IP and port `8765`, tap **Connetti al PC**, then open **Visore** → **Entra nel visore**.
3. Put the phone into your Cardboard viewer. Moving your head moves the mouse; keyboard and mouse stay bound to the virtual gamepad.

> **LAN only, no authentication.** Anyone who can reach port 8765 can view the screen, edit the profile and send input. Use it only on a trusted private network and never expose the port to the Internet. See [Security and limitations](docs/security-and-limitations.md).

## Documentation

| Document | What you will find |
|---|---|
| [Architecture](docs/architecture.md) | Components, data flow, shared profile and settings, project layout. |
| [Server](docs/server.md) | Build and run, system tray icon, configuration reference, ViGEmBus setup, data files. |
| [Low-latency streaming](docs/streaming.md) | Capture pipeline, codecs, priority tuning, measurements and bottlenecks. |
| [Bindings and profile](docs/bindings.md) | Default WASD profile, engine rules, mouse and wheel tokens, editor, emergency pause. |
| [API and protocol](docs/api.md) | REST endpoints and WebSocket messages. |
| [Android app](docs/android-app.md) | Build, screens, SBS size/distance, head tracking and mouse look. |
| [Testing](docs/testing.md) | Unit tests, smoke test, CI and release workflows. |
| [Troubleshooting](docs/troubleshooting.md) | Common symptoms and fixes. |
| [Security and limitations](docs/security-and-limitations.md) | Threat model, known limits, hardware notes. |

## Testing

```powershell
# .NET tests (196: 72 core + 124 server)
dotnet test server\DavidsCardboard.sln -c Release

# Android JVM tests (60)
cd android; .\gradlew.bat testDebugUnitTest

# End-to-end smoke test (server must be running with Server__EnableDevInputApi=true)
powershell -ExecutionPolicy Bypass -File scripts\smoke-test.ps1
```

Every push and pull request runs both test suites on GitHub Actions; tags `v*` build and publish the server bundle and the debug APK. Details in [docs/testing.md](docs/testing.md).

## Known issues

- **Bound keys are captured globally while key binding is active.** With `suppressBoundKeys` enabled (the default), keys and mouse inputs bound in the profile are swallowed by the global hooks so they do not reach the game twice — which also means they cannot be used to type or as shortcuts outside games once the virtual gamepad is active. Pause the binding test (`Ctrl Left + Alt Left + P`, dashboard/tray button or `POST /api/pause`) or disable `suppressBoundKeys` to use them normally. Tracked in [#1](https://github.com/deaddavi/davids-cardboard/issues/1).
- **Geometry Dash (Steam) is not captured by the screen stream.** When the game is in the foreground, the phone shows the desktop and the background windows behind it instead of the game, because its rendering path is not captured by DXGI Desktop Duplication. Windowed/borderless mode or disabling fullscreen optimizations may help. Tracked in [#2](https://github.com/deaddavi/davids-cardboard/issues/2).

## License

[MIT](LICENSE) © 2026 Davide Di Bernardini.
