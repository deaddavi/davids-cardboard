# Server (Windows companion)

The server is an ASP.NET Core 8 application targeting `net8.0-windows`. It captures the desktop, runs the global input hooks, drives the virtual gamepad (head tracking tilts its right stick; mouse look is opt-in), serves the dashboard and REST/WebSocket API, and shows a Windows system tray icon.

## Requirements

- Windows 10/11 x64.
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (only to build; the Release bundle from GitHub Releases is self-contained).
- [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) driver for the virtual Xbox 360 gamepad (optional — without it the server runs in diagnostic mode).
- Phone and PC on the same Wi-Fi/LAN.

## Build and run

```powershell
# from the repository root
dotnet build server\src\DavidsCardboard.Server\DavidsCardboard.Server.csproj -c Release
server\src\DavidsCardboard.Server\bin\Release\net8.0-windows\DavidsCardboard.Server.exe
```

Alternative: `dotnet run --project server\src\DavidsCardboard.Server -c Release`.

At startup the server listens on `http://0.0.0.0:8765` (all interfaces, so the phone can connect over LAN) and logs the state of the keyboard hook, mouse hook, virtual gamepad and stream pipeline. Open the dashboard at **http://127.0.0.1:8765/**.

To publish a self-contained Windows x64 bundle:

```powershell
dotnet publish server\src\DavidsCardboard.Server\DavidsCardboard.Server.csproj -c Release -r win-x64 --self-contained true -o publish\server
```

## Android APK download

The web dashboard exposes the Android debug APK as **`/DavidsCardboard.apk`** (also linked as **APK Android** in the header). The server serves `wwwroot/DavidsCardboard.apk` when present, and falls back to the local Android build output in development. The release workflow bundles the APK inside the server zip (`wwwroot/DavidsCardboard.apk`), so the dashboard download works out of the box from the released server.

## Start menu launcher (Windows 11)

The release bundle (`DavidsCardboard-server-win-x64.zip`) ships three launcher files next to the server:

| File | Purpose |
|---|---|
| `install-start-menu.cmd` | Double-click wrapper that runs the PowerShell installer. |
| `install-start-menu.ps1` | Installs or removes the per-user Start menu entry. |
| `launch-server.vbs` | Hidden launcher: starts `DavidsCardboard.Server.exe` without a console window and opens the dashboard. |

Run `install-start-menu.cmd` from the extracted folder (or `powershell -ExecutionPolicy Bypass -File scripts\install-start-menu.ps1` from the repository):

- Copies the server to `%LOCALAPPDATA%\Programs\DavidsCardboard` (no administrator rights needed) and stops an instance running from that folder before replacing the files.
- Creates **David's Cardboard** in the Start menu (`%APPDATA%\Microsoft\Windows\Start Menu\Programs\David's Cardboard.lnk`) with the server icon.
- Opening it starts the server in the background — the process lives in the system tray and no console window appears — and opens `http://127.0.0.1:8765/` in the default browser. If the server is already answering on port `8765`, it only opens the dashboard.

Options: `-Source <folder>` installs from a specific folder (default: the folder containing the script, `publish\server`, the self-contained `win-x64\publish` output or the Release build output); `-LinkOnly` creates the Start menu entry pointing directly at `-Source` without copying (handy while developing); `-InstallDir <folder>` changes the destination; `-Uninstall` removes the Start menu entry and the installed folder. The installer prefers self-contained output because the framework-dependent build needs the .NET 8 runtime installed. The launcher assumes the default port `8765`; with a custom `Server:Port`, start `DavidsCardboard.Server.exe` directly.

## System tray icon

The server shows a minimal icon in the Windows notification area using **the same icon and theme as the web dashboard**: a rounded dark square `#070b12` with a cyan (`#39e6ff`) Cardboard-style headset (two lenses).

- The icon lives in `server/src/DavidsCardboard.Server/Assets/DavidsCardboard.ico` with 16, 20, 24, 32, 48 and 64 px formats. The 16 px variant uses a solid cyan silhouette with two dark lenses so it stays readable at taskbar size; all larger sizes use the exact geometry of the SVG source.
- It is embedded in the executable (also used as the application icon) and served at `GET /favicon.ico`; the dashboard references `/favicon.ico`, so tray and dashboard share the same file byte for byte.
- The vector source is `Assets/DavidsCardboard.svg`.
- Windows may hide new tray icons in the `^` overflow panel: drag the icon onto the taskbar to keep it visible.

Behaviour:

| Action | Result |
|---|---|
| Double-click, or **Apri dashboard** | Opens `http://127.0.0.1:<Port>/` in the default browser. |
| Tooltip | Live status: fps, codec, Mbps, connected viewers, or "Test binding in pausa" while paused. |
| Context menu (right-click) | Dark/cyan themed menu with a status line, **Pausa test binding / Riprendi input** (same as the dashboard button and the global `Ctrl Left + Alt Left + P` shortcut, synced over WebSocket) and **Esci** to stop the server cleanly. |
| `Esci` | Removes the icon, closes active WebSocket sessions and exits the process in about a second. |

`TrayIconService` runs a dedicated STA thread with a WinForms message pump (`Application.Run()`), so the tray stays responsive independently from Kestrel. The tray is disabled with `Server:ShowTrayIcon=false` (for example headless use); if the notification area is unavailable the server keeps running without the icon. The tray is skipped automatically on non-Windows systems.

## Configuration

Settings live in `server/src/DavidsCardboard.Server/appsettings.json` under the `Server` section. Every option can be overridden with environment variables using `Server__OptionName` (for example `Server__Port=9000`).

| Option | Default | Meaning |
|---|---|---|
| `Port` | `8765` | HTTP and WebSocket port. |
| `StreamWidth` | `960` | Width of the frames sent to the viewer (JPEG or BMP; height follows the screen aspect ratio). |
| `StreamFps` | `30` | Maximum streaming frame rate (DXGI captures as soon as the screen changes, capped at this value). |
| `JpegQuality` | `70` | JPEG quality (1–100). |
| `StreamCodec` | `jpeg` | Default codec when no saved choice exists (`jpeg` or `bmp`). The active codec can be changed live from the dashboard or `POST /api/stream`. |
| `StreamPath` | *(empty)* | Path of the saved codec file; empty = `%LOCALAPPDATA%\DavidsCardboard\stream.json`. |
| `HighPriority` | `true` | Raises the server process to **High** priority and the stream capture/encode thread to **Highest**, so streaming stays on time when a game saturates the CPU. |
| `ShowTrayIcon` | `true` | Shows the tray icon with its menu (dashboard, live stream status, pause test binding, exit). |
| `EnableScreenStream` | `true` | Captures and sends the screen to viewers. |
| `EnableKeyboardHook` | `true` | Installs the global `WH_KEYBOARD_LL` hook. |
| `EnableMouseHook` | `true` | Installs the global `WH_MOUSE_LL` hook (mouse buttons and wheel can be bound). |
| `UseVirtualGamepad` | `true` | Uses ViGEmBus; if the driver is missing the server still starts in **diagnostic mode**. |
| `MouseLook` | `false` | Opt-in: moves the desktop mouse cursor from head tracking (`SendInput`) in addition to the right stick. |
| `MouseLookGain` | `900` | Mouse pixels per radian of head rotation (only when `MouseLook` is enabled). |
| `HeadLook` | `true` | Head tracking tilts the virtual gamepad right stick as an analog axis; after ~150 ms without real head movement (tiny movements below ~12°/s are treated as stillness) the stick returns to center automatically. |
| `HeadLookMaxAngleDegrees` | `25` | Head tilt (degrees) that drives the right stick to full deflection; valid range 5–60. |
| `HeadLookDeadzoneDegrees` | `2` | Center deadzone (degrees) around the recentered head pose; clamped to at most 80 % of the max angle. |
| `ProfilePath` | *(empty)* | Path of the saved profile; empty = `%LOCALAPPDATA%\DavidsCardboard\profile.json`. |
| `EnableDevInputApi` | `false` | Testing only: enables `POST /api/dev/input` to simulate keys. |

Related files and settings:

- `SbsSettingsStore` persists the shared SBS layout to `%LOCALAPPDATA%\DavidsCardboard\sbs.json`.
- `StreamSettingsStore` persists the codec choice to `%LOCALAPPDATA%\DavidsCardboard\stream.json`.
- `ProfileStore` persists the active profile to `%LOCALAPPDATA%\DavidsCardboard\profile.json` (or `ProfilePath`).
- The web dashboard assets are served from `wwwroot/` (copied to the build/publish output).

Example: run on port 9000 with the dev input API enabled:

```powershell
$env:Server__Port = '9000'
$env:Server__EnableDevInputApi = 'true'
server\src\DavidsCardboard.Server\bin\Release\net8.0-windows\DavidsCardboard.Server.exe
```

## ViGEmBus (virtual gamepad)

Without the driver the server still works: dashboard, streaming, bindings, the API and (opt-in) mouse look stay active, but `gamepadAvailable` is `false` and no game receives a controller (the dashboard and the app show a warning); head tracking keeps updating the snapshot's right stick, which simply has no virtual pad to drive.

1. Download the **ViGEmBus** installer from <https://github.com/nefarius/ViGEmBus/releases>.
2. Install it as administrator and reboot if asked.
3. Restart the server: in the dashboard `Gamepad virtuale` should read **Disponibile**.

If the bus cannot be opened, `ViGEmGamepadSink` falls back to `NullGamepadSink` and the server keeps running in diagnostic mode; the snapshot and the dashboard visualiser remain functional.

## Related documents

- [Architecture](architecture.md)
- [Low-latency streaming](streaming.md)
- [Bindings and profile](bindings.md)
- [API and protocol](api.md)
- [Troubleshooting](troubleshooting.md)
