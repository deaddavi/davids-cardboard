# Bindings and profile

A **profile** maps physical keyboard and mouse inputs to 16 semantic game actions; the server turns active actions into a virtual Xbox 360 gamepad state. The server, the web dashboard and the Android app all edit and display the same profile, synchronised in real time.

## Default profile — "WASD Classico"

Source of truth: [`shared/default-profile.json`](../shared/default-profile.json).

| Action | Default keys | Virtual Xbox 360 gamepad |
|---|---|---|
| `MoveForward` | `W`, `↑` | Left stick Y = +1 (forward) |
| `MoveBack` | `S`, `↓` | Left stick Y = −1 (backward) |
| `MoveLeft` | `A`, `←` | Left stick X = −1 (left) |
| `MoveRight` | `D`, `→` | Left stick X = +1 (right) |
| `LookUp` / `LookDown` / `LookLeft` / `LookRight` | *(none, configurable)* | Right stick Y ±, X ± (`lookSensitivity`, `invertY`); summed and clamped to ±1 with the head-tracking stick |
| `Jump` | `Space` | **A** button |
| `Crouch` | `ControlLeft` | **B** button |
| `Interact` | `E` | **X** button |
| `Reload` | `R` | **Y** button |
| `Fire` | `F` | Right trigger **RT** (0 → 1) |
| `Aim` | `Q` | Left trigger **LT** (0 → 1) |
| `Sprint` | `ShiftLeft` | Left bumper **LB** |
| `Pause` | `Escape` | **Start** button |

The default profile does not bind the mouse or the right-stick look actions.

## Engine rules

`BindingEngine` is implemented identically in C# (`server/src/DavidsCardboard.Core/BindingEngine.cs`) and Kotlin (`android/.../core/BindingEngine.kt`) and verified by tests on both sides:

- An action is active if at least one of its inputs is pressed.
- **Left stick:** `X = right − left`, `Y = forward − backward`. If the vector length exceeds 1 it is normalised, so **W+D → (0.7071, 0.7071)** and diagonals are not faster. Opposite directions cancel out (W+S → 0). Vectors shorter than the `deadzone` (default 0.12) are zeroed.
- **Right stick:** same logic applied to the look actions, then multiplied by `lookSensitivity` (clamped to 1.0) and, when `invertY` is true, Y is negated. Head tracking ([Head tracking and right stick](android-app.md#head-tracking-and-right-stick)) tilts the same right stick from the head pose; keyboard `Look*` deflections are added to it and the total is clamped to `[-1, 1]`. With the head centered, keyboard `Look*` behaves exactly as before.
- **Key tokens** use the W3C `KeyboardEvent.code` format (`KeyW`, `ArrowUp`, `ShiftLeft`, `Numpad5`, …). They represent the physical key, not the character, so they work with any keyboard layout. The full catalogue (keyboard + mouse) lives in `KeyCatalog.cs` / `KeyCatalog.kt` and is mirrored in `app.js` for the dashboard.

## Mouse and wheel bindings

Besides keys, the profile accepts **PC mouse inputs** with the same tokens, rules and limits (one input → one action, at most 4 inputs per action):

| Token | UI label | Source (`WH_MOUSE_LL` hook) |
|---|---|---|
| `MouseLeft` | Mouse sx | Left button (`WM_LBUTTONDOWN/UP`) |
| `MouseRight` | Mouse dx | Right button (`WM_RBUTTONDOWN/UP`) |
| `MouseMiddle` | Mouse centrale | Middle button / wheel click (`WM_MBUTTONDOWN/UP`) |
| `MouseBack` | Mouse X1 | Side "back" button (`WM_XBUTTONDOWN/UP`, XBUTTON1) |
| `MouseForward` | Mouse X2 | Side "forward" button (`WM_XBUTTONDOWN/UP`, XBUTTON2) |
| `WheelUp` / `WheelDown` | Rotellina ↑ / ↓ | Vertical wheel (`WM_MOUSEWHEEL`, one notch up/down) |
| `WheelRight` / `WheelLeft` | Rotellina → / ← | Horizontal wheel / tilt (`WM_MOUSEHWHEEL`) |

Behaviour:

- **Buttons** work like keys: pressed → action active, released → action inactive. If the input is bound and `suppressBoundKeys` is enabled, the click is **suppressed** and never reaches other applications; only the virtual gamepad reaches the game.
- The **wheel** has no release event, so each notch generates a **pulse** (input held for ~140 ms and then released automatically), long enough for games to pick it up. Rapid notches in the same direction keep the pulse held; a notch in the opposite direction releases the previous pulse immediately.
- **Pointer movement** is not handled by the binding engine: by default head tracking tilts the right stick of the virtual gamepad; moving the desktop cursor is an opt-in mouse look (`Server:MouseLook`, off by default, `SendInput`) and is neither suppressed nor recorded as an action.
- **Injected events** (`LLMHF_INJECTED` / `LLMHF_LOWER_IL_INJECTED`) are ignored by the hook, as for the keyboard, to avoid loops with other remappers.
- In the dashboard **listen mode** you can press a key **or click / scroll the wheel**: the first event is captured and saved (the click does not open context menus and side buttons do not navigate back/forward). The **Annulla** and **Pausa test binding** buttons stay clickable; listen mode ends with **Annulla** or after the 14-second timeout.
- While the binding test is **paused**, clicks and wheel go back to the PC without suppression and without triggering actions, exactly like keys.
- The default profile **does not use the mouse**: add mouse bindings from the dashboard or from the **Mouse (PC)** section of the Android key picker. In `GET /api/status` the hook state is exposed as `mouseHookActive` / `mouseHookError` (like `keyboardHookActive` / `keyboardHookError`); `EnableMouseHook: false` disables the hook.

## Editor and profile format

- Available in the **dashboard** (Binding tab, with **listen mode**: for 15 seconds the server suspends suppression of bound inputs so you can press the key or mouse button/wheel and have it reach the editor; endpoint `POST /api/capture`) and in the **Android app** (quick keyboard grid + **Mouse (PC)** section + capture from a physical keyboard connected to the phone).
- **One input (key or mouse button) belongs to a single action**: assigning it to another action moves it (the editor shows "X spostato da … a …").
- At most **4 inputs per action**.
- The profile is JSON with `schemaVersion: 1`: `name`, `bindings` (action → list of tokens), `settings` (`deadzone`, `lookSensitivity`, `invertY`, `suppressBoundKeys`).
- The server validates every `PUT /api/profile` (canonical action name, known token, no duplicates, limits) and answers `400 {"error": "...", "errors": [...]}` when invalid.
- Persistence: `%LOCALAPPDATA%\DavidsCardboard\profile.json` (or `Server:ProfilePath`); `POST /api/profile/reset` restores "WASD Classico". Every change is broadcast over WebSocket to the dashboard and the viewer, keeping them in sync.
- With `suppressBoundKeys: true`, bound keys and mouse clicks/wheel do not reach other applications (the game only receives the virtual gamepad); injected events are ignored by the hooks to avoid loops.

```json
{
  "schemaVersion": 1,
  "name": "WASD Classico",
  "bindings": {
    "MoveForward": ["KeyW", "ArrowUp"],
    "MoveBack": ["KeyS", "ArrowDown"],
    "MoveLeft": ["KeyA", "ArrowLeft"],
    "MoveRight": ["KeyD", "ArrowRight"],
    "LookUp": [], "LookDown": [], "LookLeft": [], "LookRight": [],
    "Jump": ["Space"],
    "Crouch": ["ControlLeft"],
    "Interact": ["KeyE"],
    "Reload": ["KeyR"],
    "Fire": ["KeyF"],
    "Aim": ["KeyQ"],
    "Sprint": ["ShiftLeft"],
    "Pause": ["Escape"]
  },
  "settings": {
    "deadzone": 0.12,
    "lookSensitivity": 1.0,
    "invertY": false,
    "suppressBoundKeys": true
  }
}
```

## Emergency pause of the binding test

While the diagnostic binding test is active the hooks **capture bound inputs** (WASD, Space, Ctrl, Shift… as well as any mouse buttons and wheel). To use the PC or the browser normally, pause the test. While paused:

- keys, clicks and wheel go straight to the PC: no suppression, no input recorded by the engine, `SetInput` ignored;
- the virtual gamepad is reset to neutral (neutral snapshot, no active action);
- **head tracking and mouse look are suspended**: the head pose is zeroed (right stick back to neutral), the viewer's `look` messages are ignored and the app stops sending them;
- the editor's **listen mode** is cancelled (`POST /api/capture` does not re-enable listening); if you press **+ Tasto** in the dashboard while paused, the test is resumed automatically and listening starts immediately;
- the `paused` state is exposed by `GET /api/status`, in WebSocket state messages, in the dashboard (header button and banner with **Riprendi input**), in the system tray menu/tooltip and in the Android app (Connection tab, Viewer tab and HUD).

Three equivalent ways to toggle it:

1. **Global shortcut `Left Ctrl + Left Alt + P`**: works everywhere, even with the browser or another window in the foreground. It is recognised by the hook (which lets the key through in that case) and does not use AltGr (Left Ctrl + Right Alt). While the editor is in listen mode the shortcut cancels listening and pauses.
2. **Dashboard**: **Pausa test binding** / **Riprendi input** button in the header, or **Riprendi input** in the banner.
3. **API / tray**: `POST /api/pause` with body `{"paused": true}` or `{"paused": false}`; without `paused` (or with an empty body / `{}`) it toggles the state. Invalid JSON or a non-boolean value answers `400`. The tray menu has the same toggle.

When pausing, already-pressed keys are released and the profile does not change; when resuming, the test restarts from the neutral state.

## Related documents

- [API and protocol](api.md) — profile, capture and pause endpoints.
- [Android app](android-app.md) — binding editor on the phone and physical-keyboard capture.
- [Troubleshooting](troubleshooting.md) — inputs still reaching the game, mouse bindings not firing, and more.
