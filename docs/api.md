# API and protocol

All REST endpoints speak JSON with camelCase property names. The server listens on port `8765` by default and exposes no authentication — see [Security and limitations](security-and-limitations.md).

## REST (HTTP, JSON camelCase)

| Method and path | Description |
|---|---|
| `GET /` | Web dashboard. |
| `GET /favicon.ico` | Dashboard icon (embedded multi-format ICO) — the same file used by the server's Windows system tray icon. |
| `GET /api/status` | Server status: keyboard and mouse hooks (`keyboardHookActive`/`keyboardHookError`, `mouseHookActive`/`mouseHookError`), gamepad availability, head tracking (`headLookEnabled`) and opt-in mouse look (`mouseLookEnabled`), streaming (`streamingEnabled`, `streamFps`, `frameWidth`, `frameHeight`, `streamCodec`, `frameBytes`, `streamBitrateMbps`), active profile, `paused`, `processPriority`, session counts. |
| `GET /api/profile` | Current profile. |
| `PUT /api/profile` | Replaces the profile (validated). `200` with the applied profile, `400` on error. |
| `POST /api/profile/reset` | Restores the default profile. |
| `POST /api/capture` | `{"active": true\|false}`: enables/disables listen mode (15 s). While paused it stays `false`. |
| `POST /api/pause` | `{"paused": true\|false}`: pauses or resumes the binding test; without `paused` (or with an empty body / `{}`) it toggles. `200 {"paused": bool}`, `400` for invalid bodies. |
| `GET /api/sbs` | Shared SBS layout: `{"scale":1.0,"distance":0.0}` (fractions: scale 0.5–2.0, distance −0.25…+0.25, snapped to 1 %; above 1.0 = zoom with center crop). |
| `POST /api/sbs` | Updates the SBS layout with `{"scale":0.8}` and/or `{"distance":-0.1}` (optional fields; out-of-range values are clamped, e.g. `{"scale":1.5}` for zoom). Immediately pushes the new layout to the dashboard and viewer via the WebSocket `sbs` message. `400` for invalid JSON, a non-numeric field or no field at all. |
| `GET /api/stream` | Active compression codec: `{"codec":"jpeg","jpegQuality":70,"available":["jpeg","bmp"]}`. |
| `POST /api/stream` | Changes the codec at runtime with `{"codec":"jpeg"}` or `{"codec":"bmp"}`. The server immediately re-encodes the last frame in the new format, broadcasts the updated state over WebSocket and saves the choice in `stream.json`. `400` for invalid JSON or an unknown codec. |
| `POST /api/dev/input` | Only with `Server:EnableDevInputApi=true`: `{"token":"KeyW","down":true}` simulates a physical key press (ignored while paused). |

## WebSocket

`ws://<host>:<port>/ws?role=client|monitor`

- `role=client` (viewer app): receives state messages **and** screen frames as binary messages (JPEG `FF D8` or BMP `42 4D` depending on the active codec); may send `look`, `lookRecenter`, `ping`, `requestState` and `sbs`.
- `role=monitor` (dashboard): receives only state messages.

### Server → client

- **Text** — `{"type":"state","server":"David's Cardboard","version":"0.1.0","status":{...},"snapshot":{"activeActions":["MoveForward"],"gamepad":{...}},"profile":{...}}` — sent on connect and on every snapshot or profile change.
- **Binary** — one frame per message (only for `client`), JPEG or BMP according to the active codec, at most `StreamFps` per second (default 30). If the client is slower, intermediate frames are dropped and the latest one is always delivered.
- **Text** — `{"type":"pong","t":<value>}` in reply to `ping`.
- **Text** — `{"type":"sbs","scale":0.8,"distance":-0.1}` — shared SBS layout, sent on connect and on every change (from dashboard, HUD or app).

### Client → server

- `{"type":"look","dx":<rad>,"dy":<rad>}` — head delta in radians: `dx` positive = right, `dy` positive = up (each clamped to ±0.5 rad). With `Server:HeadLook` (default) it accumulates into the head pose and tilts the virtual gamepad right stick (2° deadzone, full deflection at 25° by default); yaw is a compass-like heading wrapped to ±180° (a full 360° turn returns to the same heading) and pitch is limited to ±90°. If no real head movement occurs for ~150 ms (filtered angular speed below ~12°/s counts as stillness, so tiny movements and sensor noise do not keep the stick deflected) the server resets the pose to (0, 0) and the right stick returns to center automatically (auto-recenter). With `Server:MouseLook` (opt-in) it also moves the desktop mouse. Ignored while paused or when both options are disabled.
- `{"type":"lookRecenter"}` — resets the head pose to the center heading immediately: the right stick returns to `0` until new `look` messages arrive (the auto-recenter timer is cancelled). Sent by the Android app on (re)connect, on pause → resume and by the HUD **Ricentra** button.
- `{"type":"ping","t":123}` — keepalive (also used to measure network latency in the viewer HUD).
- `{"type":"requestState"}` — asks immediately for the full state and the SBS layout.
- `{"type":"sbs","scale":0.8,"distance":-0.1}` — proposes the SBS layout set by the app/HUD: the server validates it, saves it and redistributes it to everyone.

## Related documents

- [Bindings and profile](bindings.md) — validation rules and profile format.
- [Streaming](streaming.md) — codecs and frame delivery.
- [Android app](android-app.md) — how the viewer uses the protocol.
