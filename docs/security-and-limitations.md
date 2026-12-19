# Security and limitations

## Security model

**David's Cardboard is designed for a trusted private LAN only.** It deliberately favours simplicity over hardening:

- **No authentication or authorisation.** Anyone who can reach port 8765 on the LAN can view the screen, read and modify the binding profile, change SBS/stream settings, pause or resume the binding test and send input (`look`, profile, device input API when enabled).
- **Plain HTTP/WS, no TLS.** Traffic, including screen frames and keyboard/mouse events, is unencrypted and suitable only for private networks.
- **Never expose port 8765 to the Internet** (no router port forwarding, no public reverse proxy without adding your own authentication and TLS). Use Windows Firewall to limit which devices may connect if needed.
- The **development input API** (`POST /api/dev/input`) is disabled by default and should only be enabled for automated tests.
- The server does not send telemetry or contact external services. The only network traffic is the HTTP/WebSocket server and whatever the browser does when opening the dashboard.

To report a security issue, follow [SECURITY.md](../SECURITY.md) instead of opening a public issue.

## Functional limitations

- **Streaming** runs at up to 30 fps with 960 px width (DXGI capture with GDI fallback) and a **JPEG** (default, ~40 KB per frame) or **uncompressed BMP** codec (~1.5–2 MB per frame, 45–60 MB/s at 30 fps: lighter on the CPU but saturates 2.4 GHz Wi-Fi). It is suitable for games and desktop use, not for small text or fast high-resolution video. Residual latency depends on Wi-Fi, TCP transport and decoding on the phone.
- **Hooks** (`WH_KEYBOARD_LL` and `WH_MOUSE_LL`) require a normal user-level process and do not work on secure/UAC screens. If another app installs a hook that blocks events, the server reports it in `keyboardHookError` / `mouseHookError`. Synthetic (injected) mouse clicks are not intercepted by the mouse binding.
- **Mouse bindings** cover buttons and the wheel, not pointer movement: pointer motion cannot be bound. By default head tracking tilts the right stick of the virtual gamepad; moving the desktop cursor is the opt-in mouse look (`Server:MouseLook`, off by default).
- **Bound keys are captured globally** while the binding test is active and `suppressBoundKeys` is enabled (the default): bound keyboard keys and mouse buttons/wheel are swallowed so they do not reach the game twice, which also prevents using them to type or as shortcuts in other applications, even once the virtual gamepad is active. Pause the binding test (`Ctrl Left + Alt Left + P`, dashboard/tray or `POST /api/pause`) or disable `suppressBoundKeys` to use them normally. See [issue #1](https://github.com/deaddavi/davids-cardboard/issues/1).
- **Windows-only companion server** (hooks, `SendInput`, DXGI Desktop Duplication capture with GDI fallback, ViGEmBus, system tray). The core library and its tests are cross-platform.
- **Android runtime verification** needs a physical device with a gyroscope: an emulator cannot validate split-screen rendering, the rotation sensor or the real network link. APK builds and JVM tests are automated; visual/head-tracking behaviour should be checked on a phone.
- **Head tracking** deltas are computed from relative rotations between matrices (not from `getOrientation`), so they do not flip beyond vertical gaze. The server maps the integrated tilt to the **right stick** of the virtual gamepad (2° deadzone, full deflection at 25° by default; yaw is a compass-like heading wrapped to ±180°, pitch limited to ±90°), so the game must read the right stick through ViGEmBus. A phone with a gyroscope is required: without a rotation sensor the app reports the sensor as missing and head tracking stays off. The expected directions and the mapper are verified by JVM and xUnit tests; if the vertical axis is inverted on your setup, enable `invertY` in the profile. See [Head tracking and right stick](android-app.md#head-tracking-and-right-stick).
- **Virtual gamepad** requires the third-party [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) driver; without it the server runs in diagnostic mode.
- **Single desktop stream**: the primary desktop is captured; multi-monitor layouts are streamed as the primary display sees them. Protected content (DRM video, some full-screen exclusive games) can appear black in Desktop Duplication.
- **Some games are not captured**: Geometry Dash from Steam, for example, can keep showing the desktop and background windows on the phone while the game is in the foreground, because its rendering path bypasses DXGI Desktop Duplication. Windowed/borderless mode or disabling fullscreen optimizations may help. See [issue #2](https://github.com/deaddavi/davids-cardboard/issues/2).
- **Prebuilt Android artifact** is a debug APK signed with the standard Android debug key — fine for sideloading, not for store distribution.
