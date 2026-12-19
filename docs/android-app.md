# Android app (viewer)

Native Android app in **Kotlin + Jetpack Compose**. The UI is in Italian; the app is the viewer half of David's Cardboard.

- `minSdk 26` (Android 8.0), `targetSdk 35`, `applicationId com.davidscardboard.app`, version `0.1.0`.
- Toolchain: JDK 17, Gradle 8.10.2 (wrapper included), AGP 8.7.3, Kotlin 2.0.21, Compose BOM 2024.12.01, OkHttp 4.12.0.
- Requirements on the device: Android 8.0+, a gyroscope for head tracking (the stream still works without one), and a Cardboard-style viewer with the phone in landscape.

## Build and install

```powershell
cd android
.\gradlew.bat assembleDebug
# APK: app\build\outputs\apk\debug\app-debug.apk
adb install -r app\build\outputs\apk\debug\app-debug.apk
```

Prebuilt debug APKs are attached to [GitHub Releases](https://github.com/deaddavi/davids-cardboard/releases). If you do not use the wrapper: `gradle wrapper --gradle-version 8.10.2` (JDK 17 and `ANDROID_HOME`/`ANDROID_SDK_ROOT` must be set; Android SDK platform 35 and build-tools 34.0.0).

The default profile is not duplicated in the Android project: `android/app/build.gradle.kts` adds `../../shared` as an assets and test-resources directory, so `shared/default-profile.json` is packaged as `default-profile.json`.

## The three tabs

1. **Connessione** — enter the PC IP (for example `192.168.1.20`, visible with `ipconfig`) and port (`8765`), then tap **Connetti al PC**. The screen shows server status, keyboard hook, mouse hook, virtual gamepad, streaming, active profile, **Head tracking → stick destro** (Attivo/Disattivo, with mouse look noted when the opt-in is on) and the **Test dei binding diagnostico** with the **Pausa / Riprendi** button (the same state is visible in the dashboard, tray and HUD). If the connection drops after having been active, the app reconnects by itself.
2. **Binding** — profile editor: add/remove PC keys and mouse inputs for each action, adjust look sensitivity, invert the Y axis, enable/disable suppression of bound inputs, restore the default profile. Changes are saved to the server.
3. **Visore** — summary of session requirements (including the binding-test pause state), **Grandezza e distanza schermi SBS** controls (scale slider 50 %–200 % with reset to 100 %, distance slider −25 %…+25 % with reset to 0 %) and the **Entra nel visore** button. It opens a full-screen immersive landscape activity (screen kept on) showing the PC stream in split-screen — one half per eye — with a duplicated HUD and tap-to-hide behaviour described below.

## Viewer activity and HUD

`HeadsetActivity` draws one frame per half of the screen in a stereo Canvas. The HUD is duplicated in both eyes:

- fps, connection state and network latency **Rete xx ms** measured with WebSocket ping/pong (green below 40 ms, yellow up to 90 ms, red above);
- a **«Test binding in pausa»** pill when the server is paused;
- sensor state (for example **«Sensore di rotazione assente: head tracking non disponibile»** on phones without a gyroscope);
- a **Ricentra** pill while head tracking is active: tapping it sends `lookRecenter` and makes the current head pose the new stick center;
- controls **− / SBS xx% / +** for screen scale and **− / DIST xx% / +** for screen distance;
- **Esci** to leave the viewer.

A tap on the image outside the text hides the HUD (like a video player); another tap brings it back. Taps on HUD labels and buttons do not hide it.

Notes:

- While the viewer is open the app acquires a **low-latency Wi-Fi lock** (`WIFI_MODE_FULL_LOW_LATENCY` on Android 10+, `WIFI_MODE_FULL_HIGH_PERF` below) so Wi-Fi power saving does not add delays that can exceed 100 ms.
- Stream frames are decoded to `RGB_565` by rotating through three bitmaps (no per-frame allocation); both JPEG and BMP are auto-detected from the magic bytes.
- Head tracking runs at `SENSOR_DELAY_FASTEST` and sends accumulated deltas about every 8 ms; `lookRecenter` is sent on (re)connect, on pause → resume and from the HUD **Ricentra** pill (the first sensor sample recenters as well). While paused the app stops sending `look` messages.
- The profile is downloaded from the server on connection; the app also starts with a local copy of `default-profile.json`.
- In the key picker you can choose from the quick **Tastiera** grid, from the **Mouse (PC)** section (PC mouse buttons and wheel), or press a key on a **physical USB/Bluetooth keyboard connected to the phone** (captured with `onPreviewKeyEvent`). PC keyboard keys and mouse clicks/wheel are captured from the dashboard in listen mode instead.
- If the phone has no rotation sensor the HUD reports it and the video stream remains visible.

## SBS size and distance

The stereo layout is shared state between the app, the HUD, the PC dashboard and the server.

- **Scale** (`sbsScale`): from **50 %** (half-size screens, centred in each half) to **100 %** (full half-screen, default, the entire PC screen visible) up to **200 %** (2× zoom with centre crop), with 1 % resolution. It can be adjusted from the **«Scala degli schermi»** slider in the Viewer tab, from the **− / SBS xx% / +** controls in the HUD duplicated in both eyes (5 % steps) or from the PC dashboard panel **«Layout SBS del visore»**.
- **Distance** (`sbsDistance`): shifts the two screens horizontally and symmetrically around the central divider, from **−25 %** (screens closer together) to **+25 %** (further apart, more space in the middle; default **0 %**), with 1 % resolution. It can be adjusted from the **«Distanza tra gli schermi»** slider in the Viewer tab, from the **− / DIST xx% / +** controls in the HUD (5 % steps) or from the PC dashboard.
- **PC dashboard**: the **Layout SBS del visore** panel has two sliders (scale 50–200 %, distance −25…+25 %), the **Ripristina layout** button and receives HUD changes in real time. With the web page focused in the browser you can also use the **arrow keys**: **↑ / ↓** for scale, **← / →** for distance (5 % steps; arrows are ignored while the editor is listening for a key or while typing in a text field). Changes are applied immediately to the connected viewer through the WebSocket `sbs` message and saved on the server in `%LOCALAPPDATA%\DavidsCardboard\sbs.json`; adjustments made in the app are also sent to the server to stay in sync with the dashboard.
- Scale is proportional on width and height and keeps the centre of each eye. **Up to 100 %** the eye area is smaller than or equal to half the screen and the stream shows the **entire PC screen** fitted without cropping (any excess space is filled with black bars, so game menus and edges stay readable). **Above 100 %** the area is larger than the half-screen: the frame is scaled up and the Canvas `clipRect` cuts out only the central portion, which covers both sides of the SBS display completely (no black bars, zoom up to 2×). The distance shift can move the image out of its own half-screen: it is clipped at the half boundary (never spilling into the other eye); vignette and divider line still cover the full half-screen.
- The viewer still stores a local copy of the values in the app preferences (`davids_cardboard`, keys `sbs_scale` and `sbs_distance`) and reloads them at startup; on every connection the server sends its own layout, which becomes the active one. Geometry is computed by `SbsLayout.eyeRect` and `SbsLayout.fitRect` (covered by JVM tests).

## Head tracking and right stick

- Preferred sensor `TYPE_GAME_ROTATION_VECTOR` (fallback `TYPE_ROTATION_VECTOR`), at `SENSOR_DELAY_GAME`/`FASTEST` for the tracking loop; no magnetometer or absolute calibration is needed.
- The rotation matrix is remapped to the screen orientation (`remapCoordinateSystem` for `ROTATION_0/90/180/270`).
- Yaw and pitch deltas are **not** derived from the Euler angles of `getOrientation` (which suffer gimbal lock and flip sign near vertical gaze): `HeadTracking.delta` computes the relative rotation between two consecutive matrices (`D = R_current · R_previousᵀ` in world space), extracts the rotation vector and projects it onto the world vertical axis (yaw, positive to the right) and onto the screen's right axis (pitch, positive when raising the head). Directions therefore stay correct in any pose, even beyond vertical gaze.
- The app sends **deltas** of yaw (`dx`, positive right) and pitch (`dy`, positive up), accumulated and sent about every 8 ms; anomalous jumps (> 0.6 rad per event) are discarded.
- The server integrates the deltas into a head pose relative to the center (`{"type":"look","dx":…,"dy":…}`, each delta clamped to ±0.5 rad). Yaw behaves like a compass heading, wrapped to ±180°, so a full 360° turn returns to the same heading; pitch is limited to ±90°. `HeadLookMapper` converts the pose into the virtual Xbox 360 **right stick**: 2° deadzone around the center, linear ramp up to full deflection at 25°, multiplied by the profile `lookSensitivity` (0.1–3.0), clamped to ±1 and rounded to 4 decimals; `invertY` flips the pitch axis only (head right = stick right, head up = stick up).
- **Auto-recenter:** when the head stops (no real movement for ~150 ms; tiny movements and sensor noise below ~12°/s filtered speed are treated as stillness) the server resets the pose to (0, 0) and the stick returns to `0` by itself; the next movement starts from center. While the head keeps moving, the deflection is held/accumulated as an absolute tilt. Keyboard `LookUp/Down/Left/Right` actions (unbound by default) are summed and clamped to ±1 with the head-driven stick.
- **Recenter** resets the pose to `(0, 0)` and the stick to neutral: the app sends `{"type":"lookRecenter"}` on (re)connect, on pause → resume and when tapping the **Ricentra** pill in the HUD; the first sensor sample also recenters, and the server resets the pose at start, on pause and on every WebSocket reconnect.
- **Mouse look** is opt-in (`Server:MouseLook`, off by default): only when enabled the same `look` deltas also move the desktop cursor with `SendInput` (`pixelsX = dx × MouseLookGain`, `pixelsY = -dy × MouseLookGain`, clamped to ±350 px per message).

## Automation extras (adb)

`MainActivity` accepts optional intent extras for scripted testing (useful on MIUI, where `adb shell input tap` is blocked by `INJECT_EVENTS`):

```powershell
adb shell am start -n com.davidscardboard.app/.MainActivity `
  --es host 192.168.1.20 --ei port 8765 --ez open_headset true
```

Without extras it does nothing and the app starts normally.

## Testing

The JVM unit tests (61) cover the Kotlin binding engine, profile JSON, protocol including the `sbs`, `look` and `lookRecenter` messages and `headLookEnabled`, keyboard and mouse catalogue, Android key mapping, viewer settings and SBS geometry with 50 %–200 % scale and centre-crop zoom, distance (including the half-percent tie rule shared with the server), crop-free fit, and head-tracking deltas:

```powershell
cd android
.\gradlew.bat testDebugUnitTest
```

Runtime verification of the viewer requires a physical device with a gyroscope (split-screen, sensor and PC link cannot be fully validated in an emulator). See [Testing](testing.md).
