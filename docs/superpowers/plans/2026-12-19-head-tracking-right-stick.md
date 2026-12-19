# Head Tracking → Right Stick Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Head tracking drives the virtual Xbox 360 right stick as an analog axis (absolute head tilt) instead of moving the mouse cursor; mouse look becomes opt-in.

**Architecture:** A pure `HeadLookMapper` in Core converts integrated head angles to stick values. `GamepadRuntime` owns the pose (yaw/pitch), merges the head stick with the `BindingEngine` right stick, handles pause/recenter and pushes snapshots to the sink. `ClientHub` routes `look` messages to the runtime (and optionally `MouseMover`) and handles the new `lookRecenter` message. Android already sends `look` deltas; it gains `lookRecenter` on connect/resume, a HUD **Ricentra** button and updated status/UI copy.

**Tech Stack:** .NET 8 (xUnit, ASP.NET Core, Windows target), Kotlin/Compose Android app (JUnit), PowerShell smoke test, GitHub Actions.

**Spec:** `docs/superpowers/specs/2026-12-19-head-tracking-right-stick-design.md`

## Global Constraints

- Default `lookSensitivity` range 0.1–3.0, `invertY` flips pitch only; stick values clamped to `[-1, 1]`, rounded to 4 decimals like `BindingEngine`.
- Defaults: deadzone **2°**, full deflection at **25°**; valid configured range: max angle 5–60°, deadzone clamped to at most 80 % of max angle; non-finite config/angles fall back to defaults/zero.
- `Server:HeadLook` default `true`; `Server:MouseLook` default changes to `false`; `HeadLookMaxAngleDegrees` default `25.0`; `HeadLookDeadzoneDegrees` default `2.0`.
- Pose hold semantics: no idle timeout/decay while the head is still; recenter on start, pause, `lookRecenter`, WS (re)connect and pause→resume.
- Pause ignores `look`, zeroes the pose and keeps the pad neutral.
- Docs are English; app/dashboard UI strings and comments stay Italian (match surrounding style).
- No build outputs or secrets committed; `.NET` projects treat warnings as errors.

## Review Focus

- Holding a tilt with no further `look` messages keeps the right stick deflected (no implicit decay) — test in Task 2.
- Pause/resume while tilted zeroes the stick and never latches — tests in Task 2 and Task 3.
- Keyboard `Look*` + head tracking on the same axis sums and clamps to ±1 — Task 2.
- Profile hot-reload (sensitivity / invertY) while tilted updates the stick immediately — Task 2.
- Non-finite/huge `look` values and out-of-range config never produce NaN stick or crash — Tasks 1, 2, 3 (including the invalid-numbers WS test).

---

### Task 1: Core `HeadLookMapper`

**Files:**
- Create: `server/src/DavidsCardboard.Core/HeadLook.cs`
- Test: `server/tests/DavidsCardboard.Core.Tests/HeadLookMapperTests.cs`

**Interfaces:**
- Consumes: nothing (pure core).
- Produces: `public static class DavidsCardboard.Core.HeadLookMapper` with
  `const double DefaultMaxAngleDegrees = 25.0`, `DefaultDeadzoneDegrees = 2.0`, `MinMaxAngleDegrees = 5.0`, `MaxMaxAngleDegrees = 60.0`, `MaxDeadzoneFraction = 0.8`, and
  `public static (double X, double Y) ToRightStick(double yawRadians, double pitchRadians, double maxAngleDegrees, double deadzoneDegrees, double lookSensitivity, bool invertY)`.

- [ ] **Step 1: Write the failing tests** in `HeadLookMapperTests.cs` (namespace `DavidsCardboard.Core.Tests`, helper `Rad(deg)`):
  - `Deadzone_holds_stick_at_zero`: yaw/pitch in `0`, `Rad(1)`, `-Rad(2)` → `(0, 0)`.
  - `Linear_ramp_from_deadzone_to_full_deflection`: defaults 25/2 → `Rad(13.5)` yaw → `X == 0.5, Y == 0`; `Rad(25)` → `1.0`; `-Rad(40)` → `-1.0`; pitch `Rad(13.5)` → `Y == 0.5`.
  - `Invert_y_flips_only_pitch`: pitch `Rad(13.5)` with `invertY: true` → `Y == -0.5`, yaw stays `+0.5`.
  - `Sensitivity_scales_and_clamps`: sensitivity `0.5` at `Rad(13.5)` → `0.25`; `2.0` at `Rad(13.5)` → `1.0`; `0.01` behaves like `0.1`; `99` behaves like `3.0`.
  - `Values_are_rounded_to_four_decimals`: yaw `Rad(12)` → `X == 0.4348`.
  - `Config_bounds_and_non_finite_inputs`: max `1` behaves like `5°`, max `999` behaves like `60°`, NaN max behaves like default 25; deadzone `24` with max 25 clamps to 20° (`Rad(22)` → `X == 0.4`); NaN deadzone behaves like 2; NaN sensitivity behaves like 1.0; NaN yaw with valid pitch yields `X == 0` and valid `Y`; `-0.0` outputs are positive zero (`Assert.Equal(0.0, x)` and `Assert.False(double.IsNegative(x))`).
- [ ] **Step 2: Run tests, verify compile failure (type missing):**
  `dotnet test server\tests\DavidsCardboard.Core.Tests\DavidsCardboard.Core.Tests.csproj -c Release --nologo --filter "FullyQualifiedName~HeadLookMapperTests"`
- [ ] **Step 3: Implement `HeadLookMapper`** in `HeadLook.cs`:
  - Normalise max to `[5, 60]` (non-finite → 25), deadzone to `[0, 0.8 × max]` (non-finite → 2), sensitivity to `[0.1, 3.0]` (non-finite → 1.0).
  - Per axis: non-finite angle → 0; `mag <= deadzone` → 0; `t = Math.Min((mag - dead) / (max - dead), 1.0)` in radians; `value = t * sensitivity` clamped to `[0, 1]`, sign applied, `invertY` negates only Y.
  - Round 4 decimals `MidpointRounding.AwayFromZero`, normalise `-0.0` to `0.0`.
- [ ] **Step 4: Run tests and verify pass** (same command), then run the full core suite.
- [ ] **Step 5: Commit** (`git add` both files, `git commit -m "feat(core): add analog head-look to right-stick mapper"`).

---

### Task 2: Server options and `GamepadRuntime` head-look integration

**Files:**
- Modify: `server/src/DavidsCardboard.Server/ServerOptions.cs`, `server/src/DavidsCardboard.Server/Input/GamepadRuntime.cs`, `server/src/DavidsCardboard.Server/appsettings.json`
- Test: `server/tests/DavidsCardboard.Server.Tests/GamepadRuntimeTests.cs` (update constructor helper; add tests)
- Compile fix: `server/tests/DavidsCardboard.Server.Tests/ContractsAndClientHubTests.cs` (pass options to `GamepadRuntime`)

**Interfaces:**
- Consumes: `HeadLookMapper.ToRightStick` (Task 1), `BindingEngine.Evaluate`.
- Produces:
  - `ServerOptions`: `bool HeadLook { get; set; } = true;`, `double HeadLookMaxAngleDegrees { get; set; } = 25.0;`, `double HeadLookDeadzoneDegrees { get; set; } = 2.0;`, `MouseLook` default `false`.
  - `GamepadRuntime(ProfileStore profiles, IGamepadSink sink, IOptions<ServerOptions> options, ILogger<GamepadRuntime> logger)` (null guards for all four).
  - `GamepadRuntime.HeadLookEnabled { get; }`, `ApplyHeadLook(double yawDeltaRadians, double pitchDeltaRadians)`, `RecenterHeadLook()`.

- [ ] **Step 1: Add failing runtime tests** in `GamepadRuntimeTests.cs`. Build a helper `CreateRuntime(ServerOptions? options = null)` with `Options.Create(options ?? new ServerOptions { ProfilePath = _temp.File("profile.json"), HeadLook = true, HeadLookMaxAngleDegrees = 25, HeadLookDeadzoneDegrees = 2 })`. Tests (use `Rad(deg) => deg * Math.PI / 180`):
  - `Head_look_deflects_right_stick_and_holds_it`: `ApplyHeadLook(Rad(13.5), 0)` → `_sink.Last!.RightStickX == 0.5`, `RightStickY == 0`, one `SnapshotChanged`; no further calls still leaves `Snapshot.Gamepad.RightStickX == 0.5`.
  - `Head_look_accumulates_deltas_and_clamps`: 10° + 10° → `X == 0.7826` (20°); then +20° → `X == 1.0`; then −60° → `X == -1.0`-clamped region (`-40°` total → `-1.0`).
  - `Head_look_respects_deadzone_and_non_finite_deltas`: `ApplyHeadLook(Rad(1), Rad(-1))` → no events, no extra sink apply; `ApplyHeadLook(double.NaN, 0)` and `(0, double.PositiveInfinity)` ignored.
  - `Head_look_respects_profile_invert_and_sensitivity_and_hot_reload`: apply yaw 13.5° and pitch 13.5°; then update profile (`DefaultProfile.Create()` with `Settings.InvertY = true; Settings.LookSensitivity = 0.5`) via `_store.TryUpdate` → stick becomes `(0.25, -0.25)`; update again with `LookSensitivity = 2.0, InvertY = false` → `(1.0, 1.0)` (pitch 13.5° × 2 clamped).
  - `Head_look_merges_with_keyboard_look_actions_and_clamps`: profile with `LookRight = ["KeyL"]`, `LookUp = ["KeyI"]`, `LookSensitivity = 0.5`; hold `KeyL` → base X 0.5; `ApplyHeadLook(Rad(13.5), 0)` → X `0.75`; release `KeyL` → X `0.25`.
  - `Pause_clears_head_look_and_ignores_deltas`: apply yaw 13.5° → 0.5; `SetPaused(true)` → neutral snapshot, `RightStickX == 0`, event fired; `ApplyHeadLook(Rad(13.5), 0)` ignored; `TogglePaused()` → still 0; `ApplyHeadLook(Rad(13.5), 0)` → 0.5.
  - `Recenter_resets_head_look_only_when_changed`: apply → 0.5; `RecenterHeadLook()` → 0 and one event; second call no event.
  - `Head_look_disabled_by_option_is_ignored`: runtime with `HeadLook = false` → `HeadLookEnabled == false`, `ApplyHeadLook(Rad(13.5), 0)` leaves stick 0 and no event.
  - Update existing helper/runtime creations and `ClientHubTests` to the new constructor signature.
- [ ] **Step 2: Run tests, verify compile failure (constructor/options/methods missing).**
- [ ] **Step 3: Implement**:
  - `ServerOptions` + `appsettings.json` (`"MouseLook": false`, add `"HeadLook": true`, `"HeadLookMaxAngleDegrees": 25.0`, `"HeadLookDeadzoneDegrees": 2.0`).
  - `GamepadRuntime`: fields `_headLookEnabled`, `_headLookMaxAngleDegrees`, `_headLookDeadzoneDegrees`, `_headYaw`, `_headPitch`; constants yaw clamp ±π, pitch clamp ±π/3. Private `EvaluateLocked()`: `BindingEngine.Evaluate`, then if pose non-zero add mapper output to `pad.RightStickX/Y`, clamp ±1, round 4 (`AwayFromZero`), normalise `-0.0`; `ActiveActions` untouched. Use `EvaluateLocked()` in `SyncProfile`, `SetInput`, `ResetInputs`, `SetPaused`, `ApplyHeadLook`, `RecenterHeadLook`.
  - `ApplyHeadLook`: ignore non-finite; under lock return if `_paused || !_headLookEnabled`; accumulate + clamp; evaluate; if stick values equal previous snapshot, keep old snapshot and return; else assign, apply sink, raise event outside lock.
  - `RecenterHeadLook`: under lock return if pose already zero; zero pose; evaluate; if stick unchanged just assign snapshot and return; else apply + event.
  - `SetPaused(true)` zeroes pose too and includes `hadHeadLook` in the "anything changed?" check.
- [ ] **Step 4: Run server test project and full solution tests; all pass.**
- [ ] **Step 5: Commit** (`feat(server): drive right stick from head tracking`).

---

### Task 3: `ClientHub` routing, `lookRecenter`, status contract

**Files:**
- Modify: `server/src/DavidsCardboard.Server/Contracts.cs`, `server/src/DavidsCardboard.Server/Services/ClientHub.cs`
- Test: `server/tests/DavidsCardboard.Server.Tests/TestSupport.cs` (add `InMemoryWebSocket`, `WaitUntilAsync`), `server/tests/DavidsCardboard.Server.Tests/ContractsAndClientHubTests.cs`

**Interfaces:**
- Consumes: `GamepadRuntime.ApplyHeadLook`, `RecenterHeadLook`, `HeadLookEnabled`, `IsPaused` (Task 2); `MouseMover.ApplyLookRadians`.
- Produces:
  - `ServerStatusDto` gains `bool HeadLookEnabled` immediately after `MouseLookEnabled`.
  - WS text message `{"type":"lookRecenter"}` → `RecenterHeadLook()`.
  - `look` routing: ignored when `_runtime.IsPaused`; if `HeadLook` option → `ApplyHeadLook(clamped dx, clamped dy)`; if `MouseLook` option → `_mouse.ApplyLookRadians(clamped dx, clamped dy)`; both clamped to ±0.5 rad; non-finite/missing fields ignored.

- [ ] **Step 1: Add failing tests** in `ContractsAndClientHubTests.cs` / `TestSupport.cs`:
  - `InMemoryWebSocket : WebSocket`: unbounded `Channel<(string Text, bool Close)>` for incoming; thread-safe lists of sent text/binary; `State` starts `Open`; `ReceiveAsync(ArraySegment<byte>, CancellationToken)` returns queued text (copy into buffer) or Close result; `SendAsync` records text/binary; `CloseAsync`/`CloseOutputAsync`/`Dispose` mark closed; `Abort` marks aborted. `WaitUntilAsync(Func<bool>, TimeSpan)` polls every 5 ms with timeout (throw `Xunit.Sdk.XunitException` on timeout).
  - `BuildStatus_reports_head_look_and_mouse_look_flags`: with `HeadLook = true, MouseLook = false` → `HeadLookEnabled == true`, `MouseLookEnabled == false`; with `MouseLook = true` on Windows → `MouseLookEnabled == true`. Update existing default-status assertions and `State_message_...` to assert `headLookEnabled` property exists.
  - `Look_message_drives_right_stick_and_lookRecenter_centers_it`: start `HandleSocketAsync(socket, "client", "test", cts.Token)`; wait until socket has sent a `"state"` and `"sbs"` text; enqueue `{"type":"look","dx":0.235619449,"dy":-0.235619449}`; `WaitUntilAsync(() => runtime.Snapshot.Gamepad.RightStickX == 0.5 && RightStickY == -0.5)`; enqueue `{"type":"lookRecenter"}`; wait until both are 0; enqueue close and await handler completion (with timeout).
  - `Look_messages_are_ignored_while_paused`: connect, pause via `_runtime.SetPaused(true)`, enqueue `look` then `ping` with `"t":7`; wait for sent text containing `"pong"`; assert `RightStickX == 0 && RightStickY == 0`.
  - `Look_messages_are_ignored_when_head_look_is_disabled`: hub built with `HeadLook = false, MouseLook = false`; same `look` + `ping` sync; stick stays 0.
  - `Look_messages_with_invalid_numbers_are_ignored`: enqueue `{"type":"look","dx":"abc","dy":null}`, then `ping`; after pong, stick stays 0 and the session stays open.
- [ ] **Step 2: Run tests, verify failures** (missing `HeadLookEnabled`, `lookRecenter` ignored, look not routed).
- [ ] **Step 3: Implement**:
  - `ServerStatusDto`: add `bool HeadLookEnabled` after `MouseLookEnabled`; `ClientHub.BuildStatus`: `MouseLookEnabled: _mouse.Enabled, HeadLookEnabled: _runtime.HeadLookEnabled`.
  - `ClientHub.HandleTextMessageAsync` `"look"` branch per Interfaces; new `case "lookRecenter": _runtime.RecenterHeadLook(); break;`.
- [ ] **Step 4: Run all .NET tests; pass.**
- [ ] **Step 5: Commit** (`feat(server): route look and lookRecenter to head look`).

---

### Task 4: Android protocol, repository, HUD and copy

**Files:**
- Modify: `android/app/src/main/java/com/davidscardboard/app/net/CardboardProtocol.kt`, `.../net/CardboardRepository.kt`, `.../HeadsetActivity.kt`, `.../ui/ConnectionScreen.kt`, `.../ui/HeadsetScreen.kt`
- Test: `android/app/src/test/java/com/davidscardboard/app/core/ProfileAndProtocolTest.kt`

**Interfaces:**
- Consumes: server `headLookEnabled` status field and `lookRecenter` message (Task 3).
- Produces:
  - `ServerStatus.headLookEnabled: Boolean = false` parsed from `"headLookEnabled"`.
  - `CardboardProtocol.lookMessage(dx: Double, dy: Double): String` (Locale.US, `%.5f`), `CardboardProtocol.LOOK_RECENTER_MESSAGE = "{\"type\":\"lookRecenter\"}"`.
  - `CardboardRepository.recenterLook()`; auto-send recenter on WS open, on pause→resume status transition, and on first sensor sample in `HeadsetActivity`.
  - HUD clickable **Ricentra** pill (only when tracking is `ACTIVE`) calling `repository.recenterLook()`; Connection screen row **Head tracking → stick destro** from `status.headLookEnabled`; updated Italian copy.

- [ ] **Step 1: Add failing JVM tests** in `ProfileAndProtocolTest.kt`:
  - Update the server state fixture with `"headLookEnabled": true` and assert `assertTrue(status.headLookEnabled)`; in `protocolToleratesMissingSections` assert `assertFalse(parsed.status.headLookEnabled)`.
  - `lookMessagesAreLocaleIndependentJson`: save/restore `Locale.getDefault()` (set `Locale.ITALY`), assert `CardboardProtocol.lookMessage(0.25, -0.5) == "{\"type\":\"look\",\"dx\":0.25000,\"dy\":-0.50000}"`, parse it with `JSONObject` and check `type == "look"`, `dx == 0.25`, `dy == -0.5`; assert `CardboardProtocol.LOOK_RECENTER_MESSAGE == "{\"type\":\"lookRecenter\"}"`.
- [ ] **Step 2: Run tests, verify compile failure (new fields/functions missing).**
- [ ] **Step 3: Implement**:
  - `CardboardProtocol`: add `headLookEnabled` field/parse + `lookMessage` + `LOOK_RECENTER_MESSAGE` (import `java.util.Locale`).
  - `CardboardRepository`: `sendLook` uses `CardboardProtocol.lookMessage`; add `recenterLook()` (same connected guard as `sendLook`, send `LOOK_RECENTER_MESSAGE`, swallow send exceptions); in listener `onOpen` send `LOOK_RECENTER_MESSAGE` after starting ping loop; in `onMessage(text)` capture `wasPaused = _status.value?.paused == true`, after updating `_status.value` if `wasPaused && !parsed.status.paused` send `LOOK_RECENTER_MESSAGE`.
  - `HeadsetActivity`: comment update; pass `onRecenterLook = { repository.recenterLook() }` through `HeadsetViewport`/`EyeHud`; in first-sample branch call `repository.recenterLook()`; add clickable pill **Ricentra** next to the tracking pill when `tracking == HeadTrackingStatus.ACTIVE` (dark pill, cyan border/text, existing `clip/background/border/clickable` style used by **Esci**).
  - `ConnectionScreen`: replace "Mouse look" row with "Head tracking → stick destro" driven by `status.headLookEnabled` (supporting text "Mouse look attivo" if `status.mouseLookEnabled`); update pause card copy to mention head tracking instead of mouse look.
  - `HeadsetScreen`: update step 2 ("Ruota la testa lentamente: il movimento inclina lo stick destro analogico del gamepad virtuale (destra/sinistra = X, su/giù = Y).") and pause row copy ("In pausa: i tasti tornano al PC e l'head tracking è sospeso").
- [ ] **Step 4: Run `.\gradlew.bat testDebugUnitTest assembleDebug --console=plain --no-daemon` in `android/`; verify 61 tests pass and APK builds.**
- [ ] **Step 5: Commit** (`feat(android): recenter head look and show stick status`).

---

### Task 5: Dashboard copy and smoke-test coverage

**Files:**
- Modify: `server/src/DavidsCardboard.Server/wwwroot/app.js`, `scripts/smoke-test.ps1`

**Interfaces:**
- Consumes: `headLookEnabled` status, `look` analog behavior, `lookRecenter` (Tasks 3–4).
- Produces: smoke test checks for `headLookEnabled`/`mouseLookEnabled`, `look` → right stick 0.5/−0.5, `lookRecenter` → 0/0.

- [ ] **Step 1: Update pause banner copy** in `app.js` to say head tracking (right stick) and mouse look are suspended (Italian, concise).
- [ ] **Step 2: Extend `smoke-test.ps1`** in the WebSocket section:
  - After initial state/frame checks: `GET /api/status` assert `headLookEnabled -eq $true` and `mouseLookEnabled -eq $false`.
  - Send `{"type":"look","dx":0.235619449,"dy":-0.235619449}`; read text messages until a `state` has `gamepad.rightStickX` within `0.0005` of `0.5` and `rightStickY` within `0.0005` of `-0.5` (deadline ~4 s, skip binary frames); assert both.
  - Send `{"type":"lookRecenter"}`; read until a `state` has both right sticks `0`; assert both.
  - Keep the existing socket-open check and ping/pong flow; close the socket cleanly.
- [ ] **Step 3: Build the server and run the smoke test** against the server started with `Server__EnableDevInputApi=true`; verify all checks pass (expected 111) and record the actual count.
- [ ] **Step 4: Commit** (`test: cover head tracking right stick in smoke test`).

---

### Task 6: Documentation and full verification

**Files:**
- Modify: `README.md`, `docs/architecture.md`, `docs/server.md`, `docs/api.md`, `docs/bindings.md`, `docs/android-app.md`, `docs/security-and-limitations.md`, `docs/troubleshooting.md`, `docs/testing.md`, `CHANGELOG.md`

**Interfaces:**
- Consumes: implemented behavior from Tasks 1–5.
- Produces: consistent English docs (actual counts: .NET tests, Android 61, smoke checks).

- [ ] **Step 1: Update docs**:
  - README: headline/highlights (head tracking → right stick analog; mouse look opt-in), Mermaid diagram `look → HeadLook` / `Mouse look (opt-in)`, testing counts, known-issues unaffected.
  - `docs/architecture.md`: Mermaid input path (`look` → `GamepadRuntime` → `HeadLookMapper` → right stick; optional `MouseMover`), input-path text, pause paragraph, repository map (`HeadLook.cs`), SBS/rounding untouched.
  - `docs/server.md`: options table `HeadLook`, `HeadLookMaxAngleDegrees`, `HeadLookDeadzoneDegrees`, `MouseLook` default false, `MouseLookGain` opt-in description; ViGEmBus notice text.
  - `docs/api.md`: `look` description (clamped ±0.5 rad, drives right stick, mouse look if enabled, ignored while paused), new `lookRecenter`, status `headLookEnabled`.
  - `docs/bindings.md`: pointer movement/mouse look opt-in; pause section (head tracking suspended, stick neutral); Look* key actions remain additive to head-driven right stick.
  - `docs/android-app.md`: rename section to "Head tracking and right stick", describe absolute tilt, deadzone 2°/range 25°, recenter triggers and HUD **Ricentra**, opt-in mouse look; test count 61.
  - `docs/security-and-limitations.md`: head tracking bullet + troubleshooting link anchor; mouse bindings/pointer text.
  - `docs/troubleshooting.md`: opposite vertical direction now via `invertY` (and mention `HeadLook...` options/MouseLookGain only if mouse look enabled); pause row; HUD sensor row.
  - `docs/testing.md`: counts (72 core + 124 server + 1 core new + new server tests; Android 61; smoke count), coverage bullets (HeadLookMapper, head look runtime, WS look/lookRecenter).
  - `CHANGELOG.md`: under `[Unreleased]` add Changed/Added entries for head tracking → right stick analog, mouse look opt-in, `lookRecenter`, HUD Ricentra, headLookEnabled.
- [ ] **Step 2: Full verification**:
  - `dotnet build server\DavidsCardboard.sln -c Release --nologo -v minimal` (0 warnings/errors)
  - `dotnet test server\DavidsCardboard.sln -c Release --no-build --nologo` (all pass)
  - Android: `.\gradlew.bat testDebugUnitTest assembleDebug --console=plain --no-daemon` (all pass)
  - Smoke test (count recorded).
- [ ] **Step 3: Commit** (`docs: document head tracking right stick`).
- [ ] **Step 4: Report** changed behavior, test totals, and (if requested) push to `main`.
