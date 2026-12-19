# Architecture

David's Cardboard is a two-process system: an **Android viewer** and a **Windows companion server**, connected over WebSocket on the local network.

## Components

| Component | Path | Responsibility |
|---|---|---|
| Core library | `server/src/DavidsCardboard.Core` | Pure, deterministic logic shared by the server and its tests: `BindingEngine`, `HeadLookMapper`, `ProfileValidator`, `KeyCatalog`, `SbsSettings`, `StreamCodecInfo`, models. No Windows dependencies. |
| Companion server | `server/src/DavidsCardboard.Server` | ASP.NET Core 8 (`net8.0-windows`): Kestrel REST + WebSocket endpoints, global keyboard/mouse hooks, `GamepadRuntime`, ViGEmBus sink, head tracking → right stick (opt-in mouse look), DXGI/GDI screen capture and stream broadcaster, web dashboard (`wwwroot/`) and the Windows system tray icon. |
| Core tests | `server/tests/DavidsCardboard.Core.Tests` | xUnit tests for the binding engine, head-look mapper, validator/editor rules, default profile, key catalogue, SBS layout and stream codec tokens (78 tests). |
| Server tests | `server/tests/DavidsCardboard.Server.Tests` | xUnit tests for `GamepadRuntime`, profile/SBS/stream stores, `WindowsKeyMap`, `StreamStats` and `ClientHub` status/protocol contracts (145 tests). |
| Android app | `android/app` | Kotlin + Jetpack Compose UI (Connection, Binding, Viewer tabs), head-tracking activity with a stereo Canvas, `CardboardRepository` WebSocket client, Kotlin mirror of the binding engine and SBS math, 61 JVM tests. |
| Shared default profile | `shared/default-profile.json` | Embedded in `DavidsCardboard.Core` and packaged as an Android asset and test resource — one source of truth. |

## Runtime data flow

```mermaid
flowchart LR
    subgraph INPUT["Input path"]
        direction TB
        KH["KeyboardHook<br/>WH_KEYBOARD_LL"] --> GR["GamepadRuntime"]
        MH["MouseHook<br/>WH_MOUSE_LL"] --> GR
        DEV["/api/dev/input (test)"] --> GR
        GR --> BE["BindingEngine"]
        GR --> HL["HeadLookMapper<br/>deadzone + linear ramp"]
        BE --> GS["InputSnapshot<br/>GamepadState"]
        HL -->|"RightStickX/Y<br/>merged + clamped"| GS
        GS --> SINK{{"IGamepadSink"}}
        SINK --> VIGEM["ViGEmGamepadSink<br/>Xbox 360 · ViGEmBus"]
        SINK --> NULL["NullGamepadSink<br/>diagnostic mode"]
    end

    subgraph VIDEO["Video path"]
        direction TB
        CAP["ScreenFrameCapturer<br/>DXGI Desktop Duplication → D3D11 VideoProcessor<br/>fallback GDI StretchBlt / GDI+"] -->|"JPEG / BMP"| SB["StreamBroadcaster<br/>Highest-priority thread"]
    end

    subgraph CLIENTS["Clients"]
        direction TB
        APP["Android app<br/>stereo viewer"]
        DASH["Web dashboard<br/>+ system tray icon"]
    end

    HUB["ClientHub<br/>REST /api/* · WS /ws"]
    GR -->|"snapshot changes"| HUB
    SB -->|"latest frame"| HUB
    HUB -->|"binary frames (JPEG / BMP)"| APP
    HUB -->|"state · sbs JSON"| APP
    HUB <-->|"state · sbs · REST"| DASH
    APP -->|"look (dx, dy) · lookRecenter"| HUB
    HUB -->|"look · lookRecenter"| GR
    HUB -.->|"MouseLook (opt-in)"| LOOK["MouseMover<br/>SendInput"]
```

### Input path

1. `KeyboardHook` and `MouseHook` install low-level Windows hooks (`WH_KEYBOARD_LL`, `WH_MOUSE_LL`). They ignore injected events (`LLKHF_INJECTED`, `LLMHF_INJECTED`), normalise physical keys with W3C `KeyboardEvent.code` tokens (`WindowsKeyMap`), and suppress bound input when `suppressBoundKeys` is enabled.
2. `GamepadRuntime` keeps the set of pressed tokens and the head pose, honours pause and capture (listen) modes, calls the core `BindingEngine` to resolve the `BindingProfile` against the pressed tokens into an `InputSnapshot` (active actions + `GamepadState` axes and buttons), adds the right-stick deflection from `HeadLookMapper` (merged and clamped to ±1 with any keyboard `Look*` action), pushes it to the sink and raises `SnapshotChanged`. The head pose integrates the `look` deltas relative to the center: yaw is a circular heading wrapped to ±180° (a full 360° turn returns to the same heading) and pitch is limited to ±90°; after 150 ms without real head movement (a filtered angular speed below ~12°/s is treated as stillness, so tiny movements/jitter do not keep the stick deflected) a timer resets the pose to (0, 0) so the stick returns to center automatically, and `lookRecenter` resets both to zero immediately. `ClientHub` routes `look` to `ApplyHeadLook` (and, only when `Server:MouseLook` is enabled, also to `MouseMover`).
3. `ClientHub` serialises state and snapshot updates to every WebSocket session (`client` and `monitor` roles) and forwards the latest video frame to each `client` through a bounded channel of capacity 1 with `DropOldest`.
4. While paused, hooks let everything through, `SetInput` is ignored, the pad is driven to a neutral snapshot, the head pose is zeroed, mouse look messages are dropped, listen mode is cancelled and `paused` is broadcast in every state message.

### Video path

`StreamBroadcaster` is a `BackgroundService` running its capture/encode loop on a dedicated thread at `ThreadPriority.Highest`; the process itself is raised to `High` priority (`Server:HighPriority`). `ScreenFrameCapturer` captures with DXGI Desktop Duplication, scales on the GPU to the configured width, draws the cursor and encodes JPEG (GDI+) or BMP. When the desktop has not changed, the last encoded frame is rebroadcast without recapturing. With no active viewers the loop stays idle-ish and resumes on demand.

More detail in [Streaming](streaming.md).

### State and persistence

All persistent state is per-user under `%LOCALAPPDATA%\DavidsCardboard\` (or overridden by configuration):

| File | Content | Owner |
|---|---|---|
| `profile.json` | Active binding profile (`schemaVersion: 1`) | `ProfileStore` |
| `sbs.json` | Shared SBS layout (`scale`, `distance`) | `SbsSettingsStore` |
| `stream.json` | Selected stream codec (`jpeg` or `bmp`) | `StreamSettingsStore` |

Each store raises a `Changed` event; `ClientHub` subscribes to them and pushes updates over WebSocket, so the dashboard, the Android app and the HUD stay synchronised regardless of where a change was made. On the Android side, the SBS values are cached locally in `SharedPreferences` (`sbs_scale`, `sbs_distance`) and overwritten by the server layout on every (re)connection.

## Protocol in one glance

- HTTP REST under `/api/*`, JSON with camelCase names.
- WebSocket at `/ws?role=client|monitor`: JSON text messages for state, SBS layout, pong and requests; binary messages (one frame each) only for `client` sessions.
- REST and WebSocket share the same status payload produced by `ClientHub.BuildStatus()`.

Full reference: [API and protocol](api.md).

## Repository layout

```text
.
├─ .github/                      CI, release workflow, issue/PR templates
├─ android/                      Gradle project (Kotlin 2.0.21, AGP 8.7.3, Compose)
│  └─ app/src/main/java/com/davidscardboard/app/
│     ├─ core/                   BindingEngine, KeyCatalog, Models, ProfileJson, ViewerSettings, HeadTracking
│     ├─ net/                    CardboardProtocol, CardboardRepository
│     ├─ ui/                     Compose screens: Connection, Bindings, Headset, theme, components
│     ├─ MainActivity.kt         Three-tab host + adb automation extras
│     └─ HeadsetActivity.kt      Full-screen stereo viewer, sensor loop, WebSocket frames, HUD
├─ docs/                         English documentation and images
├─ scripts/
│  ├─ smoke-test.ps1             End-to-end server smoke test
│  ├─ install-start-menu.{ps1,cmd}  Per-user Windows Start menu installer
│  └─ launch-server.vbs          Hidden launcher: server in the tray + dashboard
├─ server/
│  ├─ DavidsCardboard.sln
│  ├─ src/DavidsCardboard.Core/          Binding engine, HeadLook (mapper), validator, models, SBS, codec tokens
│  ├─ src/DavidsCardboard.Server/
│  │  ├─ Assets/                         DavidsCardboard.ico + .svg (tray icon and favicon)
│  │  ├─ Input/                          KeyboardHook, MouseHook, WindowsKeyMap, GamepadRuntime, MouseMover
│  │  ├─ Output/                         IGamepadSink, ViGEmGamepadSink, NullGamepadSink
│  │  ├─ Services/                       ClientHub, ProfileStore, SbsSettingsStore, StreamSettingsStore, TrayIconService, InputService
│  │  ├─ Streaming/                      ScreenFrameCapturer, StreamBroadcaster
│  │  ├─ Program.cs, Contracts.cs        Endpoints, DTOs and StreamStats, ServerOptions
│  │  └─ wwwroot/                        Web dashboard (index.html, app.js, styles.css)
│  └─ tests/
│     ├─ DavidsCardboard.Core.Tests/      Binding engine, validator, SBS, codec tokens
│     └─ DavidsCardboard.Server.Tests/    Runtime, stores, key map, stats, hub contracts
└─ shared/default-profile.json
```

## Design decisions worth knowing

- **The core is deterministic and platform-neutral.** Key tokens are physical W3C `KeyboardEvent.code` values, so bindings work with any keyboard layout. The Kotlin engine mirrors the C# rules and the tests cross-check the shared default profile.
- **The server is the single source of truth.** Both editors (web and Android) push changes to the server and re-render from the state broadcast.
- **SBS layout is shared state, not per-device.** `SbsSettings` on the server and `ViewerSettings` on Android clamp to the same ranges (scale 0.5–2.0, distance −0.25…+0.25, 1 % snap, 5 % step in the HUD and dashboard).
- **Frame delivery never queues.** A per-session channel of capacity 1 with `DropOldest` and a dedicated sender loop means a slow phone misses frames instead of accumulating latency.
- **Head tracking is absolute tilt with compass-like yaw and auto-recenter.** The app sends rotation deltas from relative matrices; `GamepadRuntime` integrates them into a head pose whose yaw wraps at ±180° (pitch limited to ±90°) and `HeadLookMapper` maps it to the right stick. When the head stops for ~150 ms (small movements and sensor noise below ~12°/s filtered speed are treated as stillness) the pose resets to (0, 0) and the stick returns to center automatically; `lookRecenter` sets the center immediately.
- **WinForms is enabled only for the tray icon.** `UseWindowsForms` supplies `NotifyIcon` and the context menu on a dedicated STA thread; `MouseHook` explicitly qualifies `System.Threading.Timer` to avoid the `System.Windows.Forms.Timer` ambiguity.
- **Graceful shutdown.** `ClientHub` closes active WebSocket sessions when `ApplicationStopping` fires, so Kestrel does not wait for its shutdown timeout and the tray's **Esci** entry ends the process in about a second.
