# Testing

The project ships 223 .NET tests, 61 Android JVM tests, an end-to-end smoke test (115 checks) and GitHub Actions workflows.

## 1. .NET tests (223)

```powershell
dotnet build server\DavidsCardboard.sln -c Release --nologo
dotnet test server\DavidsCardboard.sln -c Release --no-build --nologo
```

- **Core tests — `DavidsCardboard.Core.Tests` (78):** binding engine, profile validator and editor, default profile, keyboard/mouse token catalogue, `HeadLookMapper` (deadzone, linear ramp, sensitivity, `invertY`, rounding and invalid inputs), SBS layout settings (including the half-percent tie rule shared with app and dashboard) and stream codec tokens.
- **Server tests — `DavidsCardboard.Server.Tests` (145):** `GamepadRuntime` (input events, pause/resume, capture mode, suppression, profile hot-reload, reset and dispose; head-look pose accumulation, circular yaw wrap, pitch limit, deadzone, auto-recenter after 150 ms without real movement, sensor jitter and slow drift treated as stillness, merging with keyboard `Look*`, explicit recenter and pause), `ProfileStore`/`SbsSettingsStore`/`StreamSettingsStore` (persistence, validation, clamping, fallback on corrupt files, change events), `WindowsKeyMap` (all token families and catalogue invariant), `StreamStats`, `ServerOptions` defaults, and `ClientHub` status/protocol contracts (`BuildStatus` with `headLookEnabled`/`mouseLookEnabled`, `StateMessage`, `SbsMessage`, `look` routing and `lookRecenter`).

## 2. Android JVM tests (61)

```powershell
cd android
.\gradlew.bat testDebugUnitTest
```

Covers the Kotlin binding engine (mirroring the C# rules), profile JSON, protocol including the `sbs`, `look` and `lookRecenter` messages and `headLookEnabled`, key and mouse catalogue, Android key mapping, viewer settings and SBS geometry (scale 50 %–200 %, zoom with centre crop, distance, crop-free fit) and head-tracking deltas.

## 3. End-to-end smoke test (115 checks)

The smoke test needs the server running with the development input endpoint enabled:

```powershell
# from the repository root, after building the server in Release
$env:Server__EnableDevInputApi = 'true'
server\src\DavidsCardboard.Server\bin\Release\net8.0-windows\DavidsCardboard.Server.exe

# in another terminal
powershell -ExecutionPolicy Bypass -File scripts\smoke-test.ps1
```

It accepts `-BaseUrl` (default `http://127.0.0.1:8765`).

What it checks, among other things:

- W → left stick Y +1; W+D → (0.7071, 0.7071); W+S → 0; duplicated arrow keys; all buttons and triggers; moving a key between actions; sensitivity and `invertY`; invalid profile → HTTP 400.
- **Mouse bindings**: `MouseLeft/Right/Middle/Back/Forward`, `WheelUp/Down/Left/Right` → actions and gamepad; unknown mouse token rejected by the profile and by `/api/dev/input` with HTTP 400; mouse hook active in the status; presence in the dashboard.
- Capture/listen mode; WebSocket handshake, state, JPEG frame (`FF D8`), `look` and `pong`.
- **Head tracking → right stick:** `GET /api/status` reports `headLookEnabled: true` and `mouseLookEnabled: false`; a `look` message of 13.5° right/up produces `rightStickX = 0.5` and `rightStickY = -0.5` (deadzone 2°, full deflection 25°); with no further `look` messages the stick returns to `0` within ~150 ms (auto-recenter; tiny movements below ~12°/s filtered speed are treated as stillness), a new identical `look` again produces `0.5 / -0.5` (the pose restarted from center), and `lookRecenter` resets it immediately.
- Binding test pause: `POST /api/pause`, neutral snapshot, input ignored while paused, capture blocked, invalid bodies → HTTP 400, toggle with `{}`, resume, dashboard controls.

At the end it releases simulated inputs, resumes the test and restores the default profile.

## GitHub Actions

### CI — `.github/workflows/ci.yml`

Runs on every push to `main` and on every pull request:

- **Server (.NET 8)** on `windows-latest`: `dotnet build server/DavidsCardboard.sln -c Release`, then `dotnet test server/DavidsCardboard.sln -c Release --no-build` (core + server tests).
- **Android** on `ubuntu-latest` with JDK 17: `./gradlew testDebugUnitTest assembleDebug` and uploads the debug APK as a workflow artifact.

### Release — `.github/workflows/release.yml`

Runs when a tag matching `v*` is pushed (for example `v0.1.0`):

1. Builds a **self-contained Windows x64 server bundle** (`dotnet publish -r win-x64 --self-contained true`) with the Start menu launcher (`install-start-menu.cmd`, `install-start-menu.ps1`, `launch-server.vbs`) and zips it as `DavidsCardboard-server-win-x64.zip`.
2. Builds the **debug APK** (`DavidsCardboard-<version>-debug.apk`).
3. Generates `SHA256SUMS.txt` and creates a GitHub Release with generated notes and all three assets attached.

To cut a release:

```powershell
git tag -a v0.1.0 -m "v0.1.0"
git push origin v0.1.0
```

## Local checks before a pull request

```powershell
dotnet build server\DavidsCardboard.sln -c Release --nologo
dotnet test server\DavidsCardboard.sln -c Release --no-build --nologo

$env:JAVA_HOME = 'C:\Program Files\Java\jdk-17'   # or your JDK 17
cd android
.\gradlew.bat testDebugUnitTest assembleDebug --console=plain
```

Both .NET projects treat warnings as errors (`TreatWarningsAsErrors`), and the Release publish for the server is built with `--self-contained true` in CI. See [Contributing](../CONTRIBUTING.md) for more.
