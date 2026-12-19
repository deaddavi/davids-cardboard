# Troubleshooting

| Symptom | Fix |
|---|---|
| The app cannot connect | Check IP and port, that the server is running, that phone and PC are on the same Wi-Fi (not a guest network with client isolation) and that Windows Firewall allows inbound connections on port 8765. |
| `Gamepad virtuale: Non disponibile` | Install ViGEmBus and reboot the PC/server. Dashboard and stream work anyway. |
| `Hook tastiera: Non attivo` | Another application with higher privileges or an antivirus is blocking the hook: close the competing app or run the server without other interception software. |
| `Hook mouse: Non attivo` | Check `mouseHookError` in `GET /api/status` and that `EnableMouseHook` is not `false`; close macro/remapper apps that block `WH_MOUSE_LL` or run the server as a normal user (not on UAC screens). Synthetic injected clicks are ignored by design. |
| Pressed keys still reach the game | Check `suppressBoundKeys` in the profile; during the editor's listen mode suppression is suspended for 15 s. |
| Mouse clicks or wheel do not trigger the action | Check that the token (`MouseLeft`, `WheelUp`, …) is assigned to the action in the dashboard or the app (**Mouse (PC)** section) and that the mouse hook is active. The wheel generates a ~140 ms pulse, so a very slow game might miss it. |
| Bound keys or clicks are captured and I cannot use the PC or browser | Pause the binding test: **Pausa test binding** button in the dashboard, the tray menu entry, the global **Left Ctrl + Left Alt + P** shortcut, or `POST /api/pause {"paused":true}`. While paused keys and mouse go back to the PC, the virtual gamepad is neutral and head tracking and mouse look are suspended. |
| Black screen in the viewer | Check `streamingEnabled` in the dashboard, make sure no lock screen or resolution change is in progress, and that `frameWidth`/`frameHeight` have values. |
| "Sensore di rotazione assente: head tracking non disponibile" | The phone has no gyroscope (many budget models, e.g. Redmi 9A, only have an accelerometer): stereo streaming works, but head tracking → right stick and mouse look need a rotation sensor. |
| Head tracking does not tilt the right stick | Check `headLookEnabled` in `GET /api/status` (it mirrors `Server:HeadLook`, default `true`), that the phone reports an active sensor and that the game reads the virtual controller (ViGEmBus installed, `gamepadAvailable: true`). If the stick is deflected, tune `lookSensitivity` in the profile or `Server:HeadLookMaxAngleDegrees` / `Server:HeadLookDeadzoneDegrees`; use **Ricentra** in the HUD (or `lookRecenter`) to make the current head pose the new center. |
| The character keeps moving / the stick stays deflected after I stop moving my head or look away from the headset | Update to this build: after ~150 ms without real head movement the server resets the head pose to (0, 0) and the right stick returns to center automatically (auto-recenter). Tiny movements and sensor noise below ~12°/s filtered speed are treated as stillness, so natural micro-movements of the head do not keep the stick deflected. You can still reset immediately with **Ricentra** in the HUD or `lookRecenter`. |
| The Start menu launcher does not start the server | The launcher waits for `http://127.0.0.1:8765/`; if another program uses port 8765, or you changed `Server:Port`, run `DavidsCardboard.Server.exe` from a terminal to see the log. Re-run `install-start-menu.cmd` after moving the extracted folder, or use `install-start-menu.ps1 -Uninstall` to remove the entry. |
| The viewer still feels laggy | Look at the **Rete xx ms** pill in the HUD (WebSocket round trip): if it is yellow/red (above ~40–90 ms) the bottleneck is the phone–router Wi-Fi link, not PC capture (which takes ~8.6 ms/frame). Move the phone closer to the router or switch to 5 GHz Wi-Fi, disable Wi-Fi/battery power saving on the phone, reboot the router or change channel; `ping <phone-ip>` from the PC should reply in 2–15 ms without spikes or loss. Alternatively lower `StreamWidth`/`JpegQuality` or `StreamFps`, or keep JPEG (uncompressed BMP needs far more bandwidth). |
| Streaming stutters when a game loads the CPU | The server is already at **High** priority and the capture/encode thread at **Highest** (`HighPriority: true`): check `processPriority` in the dashboard / `GET /api/status`. If the CPU is still saturated, try **uncompressed BMP** from the **Compressione streaming** panel (encode ~0.3–0.6 ms instead of ~2.5–3.5 ms) only over Ethernet or 5 GHz Wi-Fi, or lower `StreamFps`. |
| The right stick moves in the opposite vertical direction | Enable `invertY` in the profile (dashboard settings or the app's **Binding** tab): it flips the pitch axis of both head tracking and the `Look*` actions. If you enabled the opt-in mouse look and only the cursor is inverted, check that `MouseLookGain` is positive. |
| HUD: "Sensore di rotazione assente" | The phone exposes neither `TYPE_GAME_ROTATION_VECTOR` nor `TYPE_ROTATION_VECTOR`: video stays available but head tracking is disabled. |
| The tray icon is hidden | Windows may place new icons in the `^` overflow panel: drag it onto the taskbar, or check that `Server:ShowTrayIcon` is not `false`. |
| The tray menu does not respond to automated clicks | If the opt-in mouse look (`Server:MouseLook=true`) is active, the cursor may jump to another monitor; pause the binding test before clicking, or use the real mouse. |
| Dashboard favicon is missing | `GET /favicon.ico` is served from the embedded `DavidsCardboard.ico` resource; verify the server was built from this repository and the request returns `200` with `Content-Type: image/x-icon`. |

More details on specific topics:

- [Server](server.md) — hooks, tray, configuration, ViGEmBus.
- [Streaming](streaming.md) — codecs, priority, measured performance.
- [Android app](android-app.md) — sensors, SBS layout, viewer.
- [Security and limitations](security-and-limitations.md) — what the project deliberately does not do.
