# Head tracking → right analog stick (design)

Date: 2026-12-19
Status: approved (option A)

## Intent

Head movement from the Android viewer must drive the virtual Xbox 360 **right stick** as a true analog axis (like tilting a real stick), instead of moving the mouse cursor with `SendInput`. Keyboard `Look*` actions stay available as an optional extra way to move the right stick; mouse look becomes an opt-in setting instead of the default.

## Approved behaviour

- The server integrates `look` deltas (`dx` yaw positive right, `dy` pitch positive up, radians) into a relative head pose `(yaw, pitch)` in radians. `(0, 0)` is the center pose, so no magnetometer or absolute calibration is needed.
- Mapping of each axis (yaw → `RightStickX`, pitch → `RightStickY`):
  - deadzone around the center (default **2°**) → `0`;
  - linear ramp from the deadzone edge up to **full deflection** at `HeadLookMaxAngleDegrees` (default **25°**);
  - multiplied by the profile's `lookSensitivity` (0.1–3.0), clamped to `[-1, 1]` and rounded to 4 decimals;
  - `invertY` flips the pitch axis; head right = stick right, head up = stick up.
- **Auto-recenter:** when the head stops moving for ~150 ms the server resets the head pose to (0, 0) and the stick returns to `0` automatically (even if the head keeps making tiny movements/sensor noise: a filtered angular speed below ~12°/s is treated as stillness); the next movement starts from center. While the head movement is real, the absolute tilt is accumulated as before. Keyboard `LookUp/Down/Left/Right` actions (unbound by default) are summed and clamped to ±1 with the head-driven stick.
- **Merging:** the right stick from `BindingEngine` (`LookUp/Down/Left/Right` actions) and the head-tracking stick are summed and clamped to `[-1, 1]`. If the head is centered, keyboard `Look*` behaves exactly as before.
- **Recenter** (pose reset to `(0, 0)`, stick recomputed) happens:
  - at server start;
  - on pause (`SetPaused(true)`), while `look` messages are ignored;
  - on the new WebSocket message `{"type":"lookRecenter"}` — sent by the app on (re)connect, on pause → resume, and by a new HUD **Ricentra** button.
- Accumulated pose: yaw is a circular compass-like heading wrapped to ±180° (a full 360° turn returns to the same heading and to the stick center), pitch is clamped to the physical limit ±90°; non-finite deltas are ignored. Sink updates / `SnapshotChanged` only fire when the resulting snapshot actually changes.
- **Configuration:**
  - `Server:HeadLook` (default `true`): head tracking drives the right stick;
  - `Server:HeadLookMaxAngleDegrees` (default `25`): head tilt for full deflection;
  - `Server:HeadLookDeadzoneDegrees` (default `2`): center deadzone;
  - `Server:MouseLook` default changes to `false` (opt-in cursor movement); if enabled it still works alongside head look.
- **Status/protocol:** add `headLookEnabled` to the status payload; `mouseLookEnabled` keeps describing the opt-in mouse look. The existing `look` message is unchanged; `lookRecenter` is new. The dashboard gamepad visualizer already renders the right-stick values, so it will show the head-tracking deflection live.
- **Android UI:** Connection screen shows **Head tracking → stick destro** (Attivo/Disattivo) from `headLookEnabled`; HUD gets a **Ricentra** control; copy that mentions "mouse look" is updated.
- **Docs:** README, architecture (diagram too), server options, API/protocol, Android app, bindings, security/limitations, troubleshooting and CHANGELOG are updated.

## Non-goals

- No phone-side stick computation or protocol change to `look`.
- No separate yaw/pitch ranges, no game-specific profiles, no change to `Look*` action semantics or default profile. (The original no-idle-timer choice was later revised: the user asked for the stick to recenter automatically after head movement stops.)

## Approaches considered

- **A — absolute tilt with auto-recenter (chosen):** integrate deltas into a relative angle while the head moves; deadzone + linear ramp to the stick. After 150 ms without real movement (small movements/noise below ~12°/s filtered speed count as stillness) the pose resets to (0, 0) and the stick returns to center; needs no manual recenter.
- **B — delta pulses (rejected):** each delta pushes the stick briefly then it snaps back; no calibration, but cannot hold a turn and speed depends on how fast the head moves, so it does not behave like an analog stick.
- **Keeping mouse look as default (rejected):** hijacks the desktop cursor; kept only as an opt-in setting.

## Builder calls

- New pure mapper in `DavidsCardboard.Core` (`HeadLookMapper`) so the math is unit-testable without the server.
- `GamepadRuntime` owns the head pose and merges it into the snapshot in one place; constructor receives `IOptions<ServerOptions>`.
- `ClientHub` routes `look` to `GamepadRuntime.ApplyHeadLook` and/or `MouseMover` depending on options, and handles `lookRecenter`.
- Tests first (xUnit core + server, Android JVM, smoke test additions).
