package com.davidscardboard.app.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Before
import org.junit.Test

class BindingEngineTest {
    private lateinit var profile: BindingProfile

    @Before
    fun loadDefaultProfile() {
        val stream = javaClass.getResourceAsStream("/default-profile.json")
        assertNotNull("default-profile.json deve essere tra le risorse di test", stream)
        profile = stream!!.bufferedReader(Charsets.UTF_8).use { ProfileJson.fromJson(it.readText()) }
    }

    private fun evaluate(active: Set<String>, candidate: BindingProfile = profile): InputSnapshot =
        BindingEngine.evaluate(candidate, active)

    @Test
    fun defaultProfileIsSharedWithTheServer() {
        assertEquals(1, profile.schemaVersion)
        assertEquals("WASD Classico", profile.name)
        assertEquals(listOf("KeyW", "ArrowUp"), profile.keysFor(GameAction.MoveForward))
        assertEquals(listOf("KeyS", "ArrowDown"), profile.keysFor(GameAction.MoveBack))
        assertEquals(listOf("KeyA", "ArrowLeft"), profile.keysFor(GameAction.MoveLeft))
        assertEquals(listOf("KeyD", "ArrowRight"), profile.keysFor(GameAction.MoveRight))
        assertEquals(listOf("Space"), profile.keysFor(GameAction.Jump))
        assertEquals(listOf("ControlLeft"), profile.keysFor(GameAction.Crouch))
        assertEquals(listOf("KeyE"), profile.keysFor(GameAction.Interact))
        assertEquals(listOf("KeyR"), profile.keysFor(GameAction.Reload))
        assertEquals(listOf("KeyF"), profile.keysFor(GameAction.Fire))
        assertEquals(listOf("KeyQ"), profile.keysFor(GameAction.Aim))
        assertEquals(listOf("ShiftLeft"), profile.keysFor(GameAction.Sprint))
        assertEquals(listOf("Escape"), profile.keysFor(GameAction.Pause))
        for (look in listOf(GameAction.LookUp, GameAction.LookDown, GameAction.LookLeft, GameAction.LookRight)) {
            assertTrue(profile.keysFor(look).isEmpty())
        }
        assertEquals(ProfileSettings(), profile.settings)
    }

    @Test
    fun noKeysPressedGivesNeutralSnapshot() {
        assertEquals(InputSnapshot(), evaluate(emptySet()))
    }

    @Test
    fun unknownOrUnboundKeysAreIgnored() {
        val snapshot = evaluate(setOf("KeyZ", "F12", "NonEsiste"))
        assertEquals(InputSnapshot(), snapshot)
    }

    @Test
    fun wMovesForward() {
        val snapshot = evaluate(setOf("KeyW"))
        assertEquals(listOf("MoveForward"), snapshot.activeActions)
        assertEquals(1.0, snapshot.gamepad.leftStickY, 0.0)
        assertEquals(0.0, snapshot.gamepad.leftStickX, 0.0)
    }

    @Test
    fun sMovesBack() {
        val snapshot = evaluate(setOf("KeyS"))
        assertEquals(listOf("MoveBack"), snapshot.activeActions)
        assertEquals(-1.0, snapshot.gamepad.leftStickY, 0.0)
    }

    @Test
    fun aAndDMoveLeftAndRight() {
        assertEquals(-1.0, evaluate(setOf("KeyA")).gamepad.leftStickX, 0.0)
        assertEquals(1.0, evaluate(setOf("KeyD")).gamepad.leftStickX, 0.0)
    }

    @Test
    fun diagonalIsNormalizedToUnitLength() {
        val snapshot = evaluate(setOf("KeyW", "KeyD"))
        assertEquals(listOf("MoveForward", "MoveRight"), snapshot.activeActions)
        assertEquals(0.7071, snapshot.gamepad.leftStickX, 0.0)
        assertEquals(0.7071, snapshot.gamepad.leftStickY, 0.0)
    }

    @Test
    fun otherDiagonalsAreNormalizedWithCorrectSigns() {
        val leftUp = evaluate(setOf("KeyW", "KeyA")).gamepad
        assertEquals(-0.7071, leftUp.leftStickX, 0.0)
        assertEquals(0.7071, leftUp.leftStickY, 0.0)

        val leftDown = evaluate(setOf("KeyS", "KeyA")).gamepad
        assertEquals(-0.7071, leftDown.leftStickX, 0.0)
        assertEquals(-0.7071, leftDown.leftStickY, 0.0)

        val rightDown = evaluate(setOf("KeyS", "KeyD")).gamepad
        assertEquals(0.7071, rightDown.leftStickX, 0.0)
        assertEquals(-0.7071, rightDown.leftStickY, 0.0)
    }

    @Test
    fun oppositeDirectionsCancelOut() {
        val vertical = evaluate(setOf("KeyW", "KeyS"))
        assertEquals(listOf("MoveForward", "MoveBack"), vertical.activeActions)
        assertEquals(0.0, vertical.gamepad.leftStickX, 0.0)
        assertEquals(0.0, vertical.gamepad.leftStickY, 0.0)

        val horizontal = evaluate(setOf("KeyA", "KeyD")).gamepad
        assertEquals(0.0, horizontal.leftStickX, 0.0)
        assertEquals(0.0, horizontal.leftStickY, 0.0)

        val threeKeys = evaluate(setOf("KeyW", "KeyD", "KeyA")).gamepad
        assertEquals(0.0, threeKeys.leftStickX, 0.0)
        assertEquals(1.0, threeKeys.leftStickY, 0.0)

        val allFour = evaluate(setOf("KeyW", "KeyA", "KeyS", "KeyD")).gamepad
        assertEquals(0.0, allFour.leftStickX, 0.0)
        assertEquals(0.0, allFour.leftStickY, 0.0)
    }

    @Test
    fun arrowKeysDuplicateWasd() {
        assertEquals(1.0, evaluate(setOf("ArrowUp")).gamepad.leftStickY, 0.0)
        assertEquals(-1.0, evaluate(setOf("ArrowDown")).gamepad.leftStickY, 0.0)
        assertEquals(-1.0, evaluate(setOf("ArrowLeft")).gamepad.leftStickX, 0.0)
        assertEquals(1.0, evaluate(setOf("ArrowRight")).gamepad.leftStickX, 0.0)
        assertEquals(0.7071, evaluate(setOf("ArrowUp", "ArrowRight")).gamepad.leftStickY, 0.0)
    }

    @Test
    fun actionButtonsMapToXbox360Controls() {
        val jump = evaluate(setOf("Space"))
        assertEquals(listOf("Jump"), jump.activeActions)
        assertTrue(jump.gamepad.a)
        assertEquals(0.0, jump.gamepad.leftTrigger, 0.0)

        assertTrue(evaluate(setOf("ControlLeft")).gamepad.b)
        assertTrue(evaluate(setOf("KeyE")).gamepad.x)
        assertTrue(evaluate(setOf("KeyR")).gamepad.y)
        assertTrue(evaluate(setOf("ShiftLeft")).gamepad.leftShoulder)
        assertTrue(evaluate(setOf("Escape")).gamepad.start)
        assertEquals(1.0, evaluate(setOf("KeyF")).gamepad.rightTrigger, 0.0)
        assertEquals(1.0, evaluate(setOf("KeyQ")).gamepad.leftTrigger, 0.0)
    }

    @Test
    fun buttonsDoNotLeakIntoOtherControls() {
        val expectedNeutral = GamepadState(a = true)
        assertEquals(expectedNeutral, evaluate(setOf("Space")).gamepad)
        assertEquals(GamepadState(leftTrigger = 1.0), evaluate(setOf("KeyQ")).gamepad)
        assertEquals(GamepadState(rightTrigger = 1.0), evaluate(setOf("KeyF")).gamepad)
        assertEquals(GamepadState(leftShoulder = true), evaluate(setOf("ShiftLeft")).gamepad)
        assertEquals(GamepadState(start = true), evaluate(setOf("Escape")).gamepad)
    }

    @Test
    fun multipleActionsCanBeActiveTogether() {
        val snapshot = evaluate(setOf("KeyW", "KeyD", "ShiftLeft", "Space", "KeyF"))
        assertEquals(
            listOf("MoveForward", "MoveRight", "Jump", "Fire", "Sprint"),
            snapshot.activeActions,
        )
        val pad = snapshot.gamepad
        assertEquals(0.7071, pad.leftStickX, 0.0)
        assertEquals(0.7071, pad.leftStickY, 0.0)
        assertTrue(pad.a)
        assertTrue(pad.leftShoulder)
        assertEquals(1.0, pad.rightTrigger, 0.0)
        assertEquals(false, pad.b)
    }

    @Test
    fun lookActionsDriveRightStickWithSensitivity() {
        val withLook = profile
            .withKeys(GameAction.LookRight, listOf("KeyL"))
            .withKeys(GameAction.LookUp, listOf("KeyI"))
            .withKeys(GameAction.LookLeft, listOf("KeyJ"))
            .withKeys(GameAction.LookDown, listOf("KeyK"))

        val right = evaluate(setOf("KeyL"), withLook)
        assertEquals(listOf("LookRight"), right.activeActions)
        assertEquals(1.0, right.gamepad.rightStickX, 0.0)
        assertEquals(0.0, right.gamepad.leftStickX, 0.0)

        assertEquals(-1.0, evaluate(setOf("KeyJ"), withLook).gamepad.rightStickX, 0.0)
        assertEquals(1.0, evaluate(setOf("KeyI"), withLook).gamepad.rightStickY, 0.0)
        assertEquals(-1.0, evaluate(setOf("KeyK"), withLook).gamepad.rightStickY, 0.0)

        val half = withLook.copy(settings = withLook.settings.copy(lookSensitivity = 0.5))
        assertEquals(0.5, evaluate(setOf("KeyL"), half).gamepad.rightStickX, 0.0)
        assertEquals(0.5, evaluate(setOf("KeyI"), half).gamepad.rightStickY, 0.0)
        // Diagonale normalizzato prima della sensibilità: 0.7071 * 0.5 = 0.3536
        val diagonal = evaluate(setOf("KeyL", "KeyI"), half).gamepad
        assertEquals(0.3536, diagonal.rightStickX, 0.0)
        assertEquals(0.3536, diagonal.rightStickY, 0.0)
    }

    @Test
    fun lookOppositeDirectionsCancelAndAreClamped() {
        val withLook = profile
            .withKeys(GameAction.LookRight, listOf("KeyL"))
            .withKeys(GameAction.LookLeft, listOf("KeyJ"))
            .withKeys(GameAction.LookUp, listOf("KeyI"))

        val cancelled = evaluate(setOf("KeyL", "KeyJ"), withLook).gamepad
        assertEquals(0.0, cancelled.rightStickX, 0.0)
        assertEquals(listOf("LookLeft", "LookRight"), evaluate(setOf("KeyL", "KeyJ"), withLook).activeActions)

        // Sensibilità alta: il valore viene limitato a 1.0.
        val fast = withLook.copy(settings = withLook.settings.copy(lookSensitivity = 3.0))
        assertEquals(1.0, evaluate(setOf("KeyL"), fast).gamepad.rightStickX, 0.0)
        assertEquals(1.0, evaluate(setOf("KeyI"), fast).gamepad.rightStickY, 0.0)
        // Anche con sensibilità fuori range il motore normalizza nel range 0.1..3.0.
        val outOfRange = withLook.copy(settings = withLook.settings.copy(lookSensitivity = 99.0))
        assertEquals(1.0, evaluate(setOf("KeyL"), outOfRange).gamepad.rightStickX, 0.0)
    }

    @Test
    fun invertYFlipsOnlyRightStick() {
        val withLook = profile
            .withKeys(GameAction.LookUp, listOf("KeyI"))
            .withKeys(GameAction.LookDown, listOf("KeyK"))
            .copy(settings = profile.settings.copy(invertY = true, lookSensitivity = 0.6))

        assertEquals(-0.6, evaluate(setOf("KeyI"), withLook).gamepad.rightStickY, 0.0)
        assertEquals(0.6, evaluate(setOf("KeyK"), withLook).gamepad.rightStickY, 0.0)

        val moving = evaluate(setOf("KeyW"), withLook).gamepad
        assertEquals(1.0, moving.leftStickY, 0.0)
        assertEquals(0.0, moving.rightStickY, 0.0)
    }

    @Test
    fun lookWithoutBindingsProducesNoRightStick() {
        val snapshot = evaluate(setOf("KeyW", "KeyF"))
        assertEquals(0.0, snapshot.gamepad.rightStickX, 0.0)
        assertEquals(0.0, snapshot.gamepad.rightStickY, 0.0)
    }

    @Test
    fun editorMovesAKeyFromAnotherAction() {
        val result = BindingEditor.addBinding(profile, GameAction.Fire, "KeyW")
        assertEquals(GameAction.MoveForward, result.movedFrom)
        assertEquals(listOf("KeyF", "KeyW"), result.profile.keysFor(GameAction.Fire))
        assertEquals(listOf("ArrowUp"), result.profile.keysFor(GameAction.MoveForward))
        // Il profilo di partenza non viene modificato (immutabile).
        assertEquals(listOf("KeyW", "ArrowUp"), profile.keysFor(GameAction.MoveForward))
        // Dopo lo spostamento W spara e non muove più.
        val snapshot = evaluate(setOf("KeyW"), result.profile)
        assertEquals(listOf("Fire"), snapshot.activeActions)
        assertEquals(1.0, snapshot.gamepad.rightTrigger, 0.0)
        assertEquals(0.0, snapshot.gamepad.leftStickY, 0.0)
    }

    @Test
    fun mouseAndWheelTokensAreEvaluatedLikeKeys() {
        var current = BindingEditor.addBinding(profile, GameAction.Jump, "MouseLeft").profile
        current = BindingEditor.addBinding(current, GameAction.Fire, "MouseRight").profile
        current = BindingEditor.addBinding(current, GameAction.Reload, "WheelUp").profile
        current = BindingEditor.addBinding(current, GameAction.LookRight, "WheelRight").profile

        val jump = evaluate(setOf("MouseLeft"), current)
        assertEquals(listOf("Jump"), jump.activeActions)
        assertTrue(jump.gamepad.a)
        assertEquals(1.0, evaluate(setOf("MouseRight"), current).gamepad.rightTrigger, 0.0)
        assertTrue(evaluate(setOf("WheelUp"), current).gamepad.y)
        assertEquals(1.0, evaluate(setOf("WheelRight"), current).gamepad.rightStickX, 0.0)
    }

    @Test
    fun editorAddingAnAlreadyOwnedKeyIsANoOp() {
        val result = BindingEditor.addBinding(profile, GameAction.MoveForward, "KeyW")
        assertNull(result.movedFrom)
        assertEquals(profile, result.profile)
        assertEquals(listOf("KeyW", "ArrowUp"), result.profile.keysFor(GameAction.MoveForward))
    }

    @Test
    fun editorAllowsUpToFourKeysPerAction() {
        var current = profile
        val extra = listOf("KeyG", "KeyH", "KeyI") // Fire parte già con KeyF
        for (token in extra) {
            val result = BindingEditor.addBinding(current, GameAction.Fire, token)
            assertNull(result.movedFrom)
            current = result.profile
        }
        assertEquals(listOf("KeyF", "KeyG", "KeyH", "KeyI"), current.keysFor(GameAction.Fire))

        try {
            BindingEditor.addBinding(current, GameAction.Fire, "KeyJ")
            fail("Il quinto tasto sulla stessa azione deve essere rifiutato")
        } catch (e: IllegalStateException) {
            assertTrue(e.message!!.contains("4 tasti"))
        }
        // Un'azione diversa accetta ancora tasti.
        assertEquals(listOf("Space", "KeyJ"), BindingEditor.addBinding(current, GameAction.Jump, "KeyJ").profile.keysFor(GameAction.Jump))
    }

    @Test
    fun editorRejectsUnknownTokens() {
        try {
            BindingEditor.addBinding(profile, GameAction.Jump, "KeyNotExisting")
            fail("Token sconosciuto deve essere rifiutato")
        } catch (e: IllegalArgumentException) {
            assertTrue(e.message!!.contains("sconosciuto", ignoreCase = true))
        }
    }

    @Test
    fun editorRemovesBindings() {
        val updated = BindingEditor.removeBinding(profile, GameAction.MoveForward, "KeyW")
        assertEquals(listOf("ArrowUp"), updated.keysFor(GameAction.MoveForward))
        assertEquals(profile.keysFor(GameAction.MoveBack), updated.keysFor(GameAction.MoveBack))

        val unchanged = BindingEditor.removeBinding(updated, GameAction.MoveForward, "KeyZ")
        assertEquals(updated, unchanged)

        val emptied = BindingEditor.removeBinding(updated, GameAction.MoveForward, "ArrowUp")
        assertTrue(emptied.keysFor(GameAction.MoveForward).isEmpty())
        assertTrue(evaluate(setOf("KeyW", "ArrowUp"), emptied).activeActions.isEmpty())
    }
}
