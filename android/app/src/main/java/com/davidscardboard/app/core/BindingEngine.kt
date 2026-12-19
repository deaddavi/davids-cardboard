package com.davidscardboard.app.core

import kotlin.math.abs
import kotlin.math.round
import kotlin.math.sqrt

/**
 * Stessa logica del core C# del server: (profilo, tasti premuti) -> azioni + gamepad.
 * Il client la usa per l'anteprima locale e per i test; il server resta la fonte di verità
 * per il gamepad virtuale.
 */
object BindingEngine {
    private const val DIAGONAL_SCALE = 0.7071067811865476

    fun evaluate(profile: BindingProfile, activeInputs: Set<String>): InputSnapshot {
        val active = HashSet<GameAction>()
        for (action in GameAction.entries) {
            if (profile.keysFor(action).any { it in activeInputs }) {
                active.add(action)
            }
        }

        val settings = profile.settings
        val deadzone = settings.deadzone.coerceIn(0.0, 0.5)
        val lookSensitivity = settings.lookSensitivity.coerceIn(0.1, 3.0)

        // Stick sinistro: WASD -> vettore di movimento.
        var moveX = (if (GameAction.MoveRight in active) 1.0 else 0.0) -
            (if (GameAction.MoveLeft in active) 1.0 else 0.0)
        var moveY = (if (GameAction.MoveForward in active) 1.0 else 0.0) -
            (if (GameAction.MoveBack in active) 1.0 else 0.0)

        // W+D = (1,1) -> (0.7071, 0.7071): il diagonale non è più veloce.
        val moveMagnitude = sqrt(moveX * moveX + moveY * moveY)
        if (moveMagnitude != 0.0) {
            if (moveMagnitude <= deadzone) {
                moveX = 0.0
                moveY = 0.0
            } else if (moveMagnitude > 1.0) {
                moveX /= moveMagnitude
                moveY /= moveMagnitude
            }
        }

        // Stick destro: azioni di sguardo.
        var lookX = (if (GameAction.LookRight in active) 1.0 else 0.0) -
            (if (GameAction.LookLeft in active) 1.0 else 0.0)
        var lookY = (if (GameAction.LookUp in active) 1.0 else 0.0) -
            (if (GameAction.LookDown in active) 1.0 else 0.0)

        val magnitude = sqrt(lookX * lookX + lookY * lookY)
        if (magnitude != 0.0) {
            if (magnitude <= deadzone) {
                lookX = 0.0
                lookY = 0.0
            } else if (magnitude > 1.0) {
                lookX /= magnitude
                lookY /= magnitude
            }
        }

        lookX = (lookX * lookSensitivity).coerceIn(-1.0, 1.0)
        lookY = (lookY * lookSensitivity).coerceIn(-1.0, 1.0)
        if (settings.invertY) {
            lookY = -lookY
        }

        val pad = GamepadState(
            leftStickX = round4(moveX),
            leftStickY = round4(moveY),
            rightStickX = round4(lookX),
            rightStickY = round4(lookY),
            leftTrigger = if (GameAction.Aim in active) 1.0 else 0.0,
            rightTrigger = if (GameAction.Fire in active) 1.0 else 0.0,
            a = GameAction.Jump in active,
            b = GameAction.Crouch in active,
            x = GameAction.Interact in active,
            y = GameAction.Reload in active,
            leftShoulder = GameAction.Sprint in active,
            start = GameAction.Pause in active,
        )

        val activeActions = ActionCatalog.all.map { it.action }.filter { it in active }.map { it.name }
        return InputSnapshot(activeActions = activeActions, gamepad = pad)
    }

    private fun round4(value: Double): Double {
        if (value == 0.0) return 0.0
        val rounded = round(value * 10000.0) / 10000.0
        return if (abs(rounded) < 1e-9) 0.0 else rounded
    }
}

object BindingEditor {
    const val MAX_KEYS_PER_ACTION = 4

    data class AddResult(val profile: BindingProfile, val movedFrom: GameAction?)

    /**
     * Aggiunge un tasto a un'azione. Se il tasto era assegnato altrove viene spostato:
     * un tasto fisico ha un solo significato alla volta.
     * @throws IllegalArgumentException tasto sconosciuto
     * @throws IllegalStateException azione già piena
     */
    fun addBinding(profile: BindingProfile, action: GameAction, token: String): AddResult {
        require(KeyCatalog.isKnown(token)) { "Tasto sconosciuto: $token" }

        val targetKeys = profile.keysFor(action).toMutableList()
        if (token in targetKeys) return AddResult(profile, null)
        check(targetKeys.size < MAX_KEYS_PER_ACTION) {
            "«${ActionCatalog.get(action).label}» ha già $MAX_KEYS_PER_ACTION tasti: rimuovine uno prima."
        }

        val updated = profile.bindings.toMutableMap()
        var movedFrom: GameAction? = null
        for (definition in ActionCatalog.all) {
            if (definition.action == action) continue
            val otherKeys = updated[definition.action.name]?.toMutableList() ?: continue
            if (otherKeys.remove(token)) {
                movedFrom = definition.action
                updated[definition.action.name] = otherKeys
            }
        }

        targetKeys.add(token)
        updated[action.name] = targetKeys
        return AddResult(profile.copy(bindings = updated), movedFrom)
    }

    fun removeBinding(profile: BindingProfile, action: GameAction, token: String): BindingProfile {
        val keys = profile.keysFor(action).filterNot { it == token }
        return profile.withKeys(action, keys)
    }
}
