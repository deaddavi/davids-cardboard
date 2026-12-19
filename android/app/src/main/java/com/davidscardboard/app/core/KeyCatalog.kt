package com.davidscardboard.app.core

import android.view.KeyEvent

/**
 * Catalogo dei tasti fisici (token W3C KeyboardEvent.code, layout-indipendenti) con etichette
 * italiane. Contiene anche la traduzione dei KeyEvent Android per la cattura da tastiera fisica.
 */
object KeyCatalog {
    private val labels: Map<String, String> = buildMap {
        for (c in 'A'..'Z') put("Key$c", c.toString())
        for (d in '0'..'9') {
            put("Digit$d", d.toString())
            put("Numpad$d", "Num $d")
        }
        for (f in 1..12) put("F$f", "F$f")
        putAll(
            mapOf(
                "ArrowUp" to "↑", "ArrowDown" to "↓", "ArrowLeft" to "←", "ArrowRight" to "→",
                "Space" to "Spazio", "Enter" to "Invio", "NumpadEnter" to "Invio num.",
                "Escape" to "Esc", "Tab" to "Tab", "Backspace" to "Backspace", "CapsLock" to "Bloc Maiusc",
                "ShiftLeft" to "Shift sx", "ShiftRight" to "Shift dx",
                "ControlLeft" to "Ctrl sx", "ControlRight" to "Ctrl dx",
                "AltLeft" to "Alt sx", "AltRight" to "Alt dx",
                "Minus" to "-", "Equal" to "=", "BracketLeft" to "[", "BracketRight" to "]",
                "Backslash" to "\\", "Semicolon" to ";", "Quote" to "'", "Backquote" to "`",
                "Comma" to ",", "Period" to ".", "Slash" to "/",
                "Insert" to "Ins", "Delete" to "Canc", "Home" to "Home", "End" to "Fine",
                "PageUp" to "Pag su", "PageDown" to "Pag giù",
                "NumpadAdd" to "Num +", "NumpadSubtract" to "Num -", "NumpadMultiply" to "Num *",
                "NumpadDivide" to "Num /", "NumpadDecimal" to "Num .",
                // Mouse del PC: pulsanti fisici e rotellina (catturati dall'hook WH_MOUSE_LL del server).
                "MouseLeft" to "Mouse sx", "MouseRight" to "Mouse dx", "MouseMiddle" to "Mouse centrale",
                "MouseBack" to "Mouse X1", "MouseForward" to "Mouse X2",
                "WheelUp" to "Rotellina ↑", "WheelDown" to "Rotellina ↓",
                "WheelLeft" to "Rotellina ←", "WheelRight" to "Rotellina →",
            ),
        )
    }

    val allTokens: Set<String> get() = labels.keys
    fun isKnown(token: String): Boolean = labels.containsKey(token)
    fun label(token: String): String = labels[token] ?: token

    /** Input del mouse del PC bindabili dalle azioni (oltre ai tasti della tastiera). */
    val mouseKeys: List<String> = listOf(
        "MouseLeft", "MouseRight", "MouseMiddle", "MouseBack", "MouseForward",
        "WheelUp", "WheelDown", "WheelLeft", "WheelRight",
    )

    /** Tasti proposti nella griglia rapida del selettore (oltre alla cattura da tastiera fisica). */
    val quickKeys: List<String> = listOf(
        "KeyW", "KeyA", "KeyS", "KeyD",
        "ArrowUp", "ArrowLeft", "ArrowDown", "ArrowRight",
        "Space", "ShiftLeft", "ControlLeft", "AltLeft",
        "KeyE", "KeyQ", "KeyR", "KeyF",
        "KeyG", "KeyH", "KeyI", "KeyJ", "KeyK", "KeyL",
        "KeyC", "KeyV", "KeyB", "KeyT", "KeyZ", "KeyX",
        "Tab", "Escape", "Enter", "Backquote",
        "Digit1", "Digit2", "Digit3", "Digit4", "Digit5",
        "F1", "F2", "F3", "F4",
    )

    /**
     * Traduce un KeyEvent Android (tastiera USB/Bluetooth) nel token W3C corrispondente.
     * Restituisce null se il tasto non è nel catalogo bindabile.
     */
    fun androidKeyCodeToToken(keyCode: Int): String? {
        return when (keyCode) {
            in KeyEvent.KEYCODE_A..KeyEvent.KEYCODE_Z ->
                "Key" + ('A' + (keyCode - KeyEvent.KEYCODE_A))

            in KeyEvent.KEYCODE_0..KeyEvent.KEYCODE_9 ->
                "Digit" + ('0' + (keyCode - KeyEvent.KEYCODE_0))

            in KeyEvent.KEYCODE_NUMPAD_0..KeyEvent.KEYCODE_NUMPAD_9 ->
                "Numpad" + ('0' + (keyCode - KeyEvent.KEYCODE_NUMPAD_0))

            in KeyEvent.KEYCODE_F1..KeyEvent.KEYCODE_F12 ->
                "F" + (keyCode - KeyEvent.KEYCODE_F1 + 1)

            else -> when (keyCode) {
                KeyEvent.KEYCODE_DPAD_UP -> "ArrowUp"
                KeyEvent.KEYCODE_DPAD_DOWN -> "ArrowDown"
                KeyEvent.KEYCODE_DPAD_LEFT -> "ArrowLeft"
                KeyEvent.KEYCODE_DPAD_RIGHT -> "ArrowRight"
                KeyEvent.KEYCODE_SPACE -> "Space"
                KeyEvent.KEYCODE_ENTER -> "Enter"
                KeyEvent.KEYCODE_NUMPAD_ENTER -> "NumpadEnter"
                KeyEvent.KEYCODE_ESCAPE -> "Escape"
                KeyEvent.KEYCODE_TAB -> "Tab"
                KeyEvent.KEYCODE_DEL -> "Backspace"
                KeyEvent.KEYCODE_FORWARD_DEL -> "Delete"
                KeyEvent.KEYCODE_CAPS_LOCK -> "CapsLock"
                KeyEvent.KEYCODE_SHIFT_LEFT -> "ShiftLeft"
                KeyEvent.KEYCODE_SHIFT_RIGHT -> "ShiftRight"
                KeyEvent.KEYCODE_CTRL_LEFT -> "ControlLeft"
                KeyEvent.KEYCODE_CTRL_RIGHT -> "ControlRight"
                KeyEvent.KEYCODE_ALT_LEFT -> "AltLeft"
                KeyEvent.KEYCODE_ALT_RIGHT -> "AltRight"
                KeyEvent.KEYCODE_MINUS -> "Minus"
                KeyEvent.KEYCODE_EQUALS -> "Equal"
                KeyEvent.KEYCODE_LEFT_BRACKET -> "BracketLeft"
                KeyEvent.KEYCODE_RIGHT_BRACKET -> "BracketRight"
                KeyEvent.KEYCODE_BACKSLASH -> "Backslash"
                KeyEvent.KEYCODE_SEMICOLON -> "Semicolon"
                KeyEvent.KEYCODE_APOSTROPHE -> "Quote"
                KeyEvent.KEYCODE_GRAVE -> "Backquote"
                KeyEvent.KEYCODE_COMMA -> "Comma"
                KeyEvent.KEYCODE_PERIOD -> "Period"
                KeyEvent.KEYCODE_SLASH -> "Slash"
                KeyEvent.KEYCODE_INSERT -> "Insert"
                KeyEvent.KEYCODE_MOVE_HOME -> "Home"
                KeyEvent.KEYCODE_MOVE_END -> "End"
                KeyEvent.KEYCODE_PAGE_UP -> "PageUp"
                KeyEvent.KEYCODE_PAGE_DOWN -> "PageDown"
                KeyEvent.KEYCODE_NUMPAD_ADD -> "NumpadAdd"
                KeyEvent.KEYCODE_NUMPAD_SUBTRACT -> "NumpadSubtract"
                KeyEvent.KEYCODE_NUMPAD_MULTIPLY -> "NumpadMultiply"
                KeyEvent.KEYCODE_NUMPAD_DIVIDE -> "NumpadDivide"
                KeyEvent.KEYCODE_NUMPAD_DOT -> "NumpadDecimal"
                else -> null
            }
        }
    }
}
