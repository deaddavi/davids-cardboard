package com.davidscardboard.app.core

/** Azioni semantiche: i tasti fisici vengono mappati qui, il gamepad viene derivato da queste. */
enum class GameAction {
    MoveForward,
    MoveBack,
    MoveLeft,
    MoveRight,
    LookUp,
    LookDown,
    LookLeft,
    LookRight,
    Jump,
    Crouch,
    Interact,
    Reload,
    Fire,
    Aim,
    Sprint,
    Pause,
}

data class ActionDefinition(
    val action: GameAction,
    val label: String,
    val groupTitle: String,
    val gamepadTarget: String,
)

object ActionCatalog {
    val all: List<ActionDefinition> = listOf(
        ActionDefinition(GameAction.MoveForward, "Avanti", "Movimento · stick sinistro", "Stick sx ↑"),
        ActionDefinition(GameAction.MoveBack, "Indietro", "Movimento · stick sinistro", "Stick sx ↓"),
        ActionDefinition(GameAction.MoveLeft, "Sinistra", "Movimento · stick sinistro", "Stick sx ←"),
        ActionDefinition(GameAction.MoveRight, "Destra", "Movimento · stick sinistro", "Stick sx →"),
        ActionDefinition(GameAction.LookUp, "Guarda su", "Visuale · stick destro", "Stick dx ↑"),
        ActionDefinition(GameAction.LookDown, "Guarda giù", "Visuale · stick destro", "Stick dx ↓"),
        ActionDefinition(GameAction.LookLeft, "Guarda a sinistra", "Visuale · stick destro", "Stick dx ←"),
        ActionDefinition(GameAction.LookRight, "Guarda a destra", "Visuale · stick destro", "Stick dx →"),
        ActionDefinition(GameAction.Jump, "Salto", "Azioni · pulsanti", "A"),
        ActionDefinition(GameAction.Crouch, "Accovacciati", "Azioni · pulsanti", "B"),
        ActionDefinition(GameAction.Interact, "Interagisci", "Azioni · pulsanti", "X"),
        ActionDefinition(GameAction.Reload, "Ricarica", "Azioni · pulsanti", "Y"),
        ActionDefinition(GameAction.Fire, "Spara", "Azioni · pulsanti", "Grilletto dx · RT"),
        ActionDefinition(GameAction.Aim, "Mira", "Azioni · pulsanti", "Grilletto sx · LT"),
        ActionDefinition(GameAction.Sprint, "Corsa", "Azioni · pulsanti", "Spalla sx · LB"),
        ActionDefinition(GameAction.Pause, "Pausa", "Azioni · pulsanti", "Start"),
    )

    private val byAction: Map<GameAction, ActionDefinition> = all.associateBy { it.action }

    /** Gruppi in ordine di catalogo (LinkedHashMap). */
    val groups: List<Pair<String, List<ActionDefinition>>> =
        all.groupBy { it.groupTitle }.map { (title, items) -> title to items }

    fun get(action: GameAction): ActionDefinition = byAction.getValue(action)

    fun byId(id: String): ActionDefinition? = all.firstOrNull { it.action.name == id }
}

data class ProfileSettings(
    val deadzone: Double = 0.12,
    val lookSensitivity: Double = 1.0,
    val invertY: Boolean = false,
    val suppressBoundKeys: Boolean = true,
)

data class BindingProfile(
    val schemaVersion: Int = 1,
    val name: String = "WASD Classico",
    val bindings: Map<String, List<String>> = emptyMap(),
    val settings: ProfileSettings = ProfileSettings(),
) {
    fun keysFor(action: GameAction): List<String> = bindings[action.name].orEmpty()

    fun withKeys(action: GameAction, keys: List<String>): BindingProfile =
        copy(bindings = bindings + (action.name to keys))
}

/** Stato gamepad normalizzato: assi in [-1, 1], grilletti in [0, 1]. */
data class GamepadState(
    val leftStickX: Double = 0.0,
    val leftStickY: Double = 0.0,
    val rightStickX: Double = 0.0,
    val rightStickY: Double = 0.0,
    val leftTrigger: Double = 0.0,
    val rightTrigger: Double = 0.0,
    val a: Boolean = false,
    val b: Boolean = false,
    val x: Boolean = false,
    val y: Boolean = false,
    val leftShoulder: Boolean = false,
    val rightShoulder: Boolean = false,
    val back: Boolean = false,
    val start: Boolean = false,
    val leftThumb: Boolean = false,
    val rightThumb: Boolean = false,
    val dPadUp: Boolean = false,
    val dPadDown: Boolean = false,
    val dPadLeft: Boolean = false,
    val dPadRight: Boolean = false,
)

data class InputSnapshot(
    val activeActions: List<String> = emptyList(),
    val gamepad: GamepadState = GamepadState(),
)
