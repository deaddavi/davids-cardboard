package com.davidscardboard.app.core

import android.view.KeyEvent
import com.davidscardboard.app.net.CardboardProtocol
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import java.util.Locale

class ProfileAndProtocolTest {
    private lateinit var defaultProfile: BindingProfile

    @Before
    fun loadDefaultProfile() {
        val stream = javaClass.getResourceAsStream("/default-profile.json")
        assertNotNull("default-profile.json deve essere tra le risorse di test", stream)
        defaultProfile = stream!!.bufferedReader(Charsets.UTF_8).use { ProfileJson.fromJson(it.readText()) }
    }

    @Test
    fun profileJsonRoundTripPreservesEverything() {
        val edited = BindingEditor.addBinding(defaultProfile, GameAction.Fire, "KeyW").profile
            .withKeys(GameAction.LookRight, listOf("KeyL"))
            .copy(settings = ProfileSettings(deadzone = 0.2, lookSensitivity = 1.75, invertY = true, suppressBoundKeys = false))

        val json = ProfileJson.toJson(edited)
        val parsed = ProfileJson.fromJson(json)
        assertEquals(edited, parsed)
        assertEquals(edited.settings, parsed.settings)

        val root = JSONObject(json)
        assertEquals(1, root.getInt("schemaVersion"))
        assertEquals("WASD Classico", root.getString("name"))
        assertEquals(1.75, root.getJSONObject("settings").getDouble("lookSensitivity"), 0.0)
        assertEquals(false, root.getJSONObject("settings").getBoolean("suppressBoundKeys"))
        assertEquals(16, root.getJSONObject("bindings").length())
    }

    @Test
    fun profileJsonPrettyPrintIsStillValid() {
        val pretty = ProfileJson.toJson(defaultProfile, pretty = true)
        assertTrue(pretty.contains("\n"))
        assertEquals(defaultProfile, ProfileJson.fromJson(pretty))
    }

    @Test
    fun profileJsonFillsDefaultsForMissingFields() {
        val parsed = ProfileJson.fromJson("""{"bindings":{"MoveForward":["KeyW"]}}""")
        assertEquals(1, parsed.schemaVersion)
        assertEquals("Profilo personalizzato", parsed.name)
        assertEquals(listOf("KeyW"), parsed.keysFor(GameAction.MoveForward))
        assertEquals(emptyList<String>(), parsed.keysFor(GameAction.Jump))
        assertEquals(ProfileSettings(), parsed.settings)
        assertEquals(GameAction.entries.size, parsed.bindings.size)
    }

    @Test
    fun profileJsonClampsOutOfRangeSettings() {
        val parsed = ProfileJson.fromJson(
            """{"name":"  Test  ","bindings":{},"settings":{"deadzone":-3,"lookSensitivity":99,"invertY":true}}""",
        )
        assertEquals("Test", parsed.name)
        assertEquals(0.0, parsed.settings.deadzone, 0.0)
        assertEquals(3.0, parsed.settings.lookSensitivity, 0.0)
        assertTrue(parsed.settings.invertY)
        assertTrue(parsed.settings.suppressBoundKeys)

        val low = ProfileJson.fromJson("""{"bindings":{},"settings":{"lookSensitivity":0.01,"deadzone":7}}""")
        assertEquals(0.1, low.settings.lookSensitivity, 0.0)
        assertEquals(0.5, low.settings.deadzone, 0.0)

        val broken = ProfileJson.fromJson("""{"bindings":{},"settings":{"lookSensitivity":"abc","deadzone":null}}""")
        assertEquals(1.0, broken.settings.lookSensitivity, 0.0)
        assertEquals(0.12, broken.settings.deadzone, 0.0)
    }

    @Test
    fun profileJsonIgnoresBlankAndUnknownTokens() {
        val parsed = ProfileJson.fromJson(
            """{"bindings":{"MoveForward":["KeyW","","KeyW"],"UnknownAction":["KeyX"],"Jump":["Space"]}}""",
        )
        assertEquals(listOf("KeyW", "KeyW"), parsed.keysFor(GameAction.MoveForward))
        assertEquals(listOf("Space"), parsed.keysFor(GameAction.Jump))
        assertFalse(parsed.bindings.containsKey("UnknownAction"))
        // I binding fuori catalogo non producono azioni nel motore.
        val snapshot = BindingEngine.evaluate(parsed, setOf("KeyX"))
        assertTrue(snapshot.activeActions.isEmpty())
    }

    @Test
    fun protocolParsesServerStateMessage() {
        val payload = """
            {
              "type": "state",
              "server": "David's Cardboard",
              "version": "0.1.0",
              "status": {
                "version": "0.1.0",
                "keyboardHookActive": true,
                "keyboardHookError": null,
                "mouseHookActive": true,
                "mouseHookError": null,
                "gamepadAvailable": false,
                "gamepadName": "Xbox 360 virtuale (ViGEmBus)",
                "gamepadError": "Driver ViGEmBus non installato",
                "mouseLookEnabled": true,
                "headLookEnabled": true,
                "streamingEnabled": true,
                "streamFps": 20.0,
                "frameWidth": 960,
                "frameHeight": 600,
                "profileName": "WASD Classico",
                "clientConnected": true,
                "streamClientCount": 1,
                "paused": true
              },
              "snapshot": {
                "activeActions": ["MoveForward", "Fire"],
                "gamepad": {
                  "leftStickX": 0.7071,
                  "leftStickY": 0.7071,
                  "rightStickX": 0,
                  "rightStickY": 0,
                  "leftTrigger": 0,
                  "rightTrigger": 1,
                  "a": false, "b": false, "x": false, "y": false,
                  "leftShoulder": true, "rightShoulder": false,
                  "back": false, "start": false,
                  "leftThumb": false, "rightThumb": false,
                  "dPadUp": false, "dPadDown": false, "dPadLeft": false, "dPadRight": false
                }
              },
              "profile": {
                "schemaVersion": 1,
                "name": "WASD Classico",
                "bindings": {"MoveForward": ["KeyW", "ArrowUp"], "Fire": ["KeyF"], "Jump": ["Space"]},
                "settings": {"deadzone": 0.12, "lookSensitivity": 1.0, "invertY": false, "suppressBoundKeys": true}
              }
            }
        """.trimIndent()

        val parsed = CardboardProtocol.parseState(payload)
        assertNotNull(parsed)
        parsed!!
        assertEquals("David's Cardboard", parsed.server)
        assertEquals("0.1.0", parsed.version)
        val status = parsed.status
        assertEquals("0.1.0", status.version)
        assertTrue(status.keyboardHookActive)
        assertNull(status.keyboardHookError)
        assertTrue(status.mouseHookActive)
        assertNull(status.mouseHookError)
        assertFalse(status.gamepadAvailable)
        assertEquals("Xbox 360 virtuale (ViGEmBus)", status.gamepadName)
        assertEquals("Driver ViGEmBus non installato", status.gamepadError)
        assertTrue(status.mouseLookEnabled)
        assertTrue(status.headLookEnabled)
        assertTrue(status.streamingEnabled)
        assertEquals(20.0, status.streamFps, 0.0)
        assertEquals(960, status.frameWidth)
        assertEquals(600, status.frameHeight)
        assertEquals("WASD Classico", status.profileName)
        assertTrue(status.clientConnected)
        assertEquals(1, status.streamClientCount)
        assertTrue(status.paused)

        assertEquals(listOf("MoveForward", "Fire"), parsed.snapshot.activeActions)
        val pad = parsed.snapshot.gamepad
        assertEquals(0.7071, pad.leftStickX, 0.0)
        assertEquals(0.7071, pad.leftStickY, 0.0)
        assertEquals(1.0, pad.rightTrigger, 0.0)
        assertTrue(pad.leftShoulder)
        assertFalse(pad.a)
        assertFalse(pad.start)

        assertEquals("WASD Classico", parsed.profile.name)
        assertEquals(listOf("KeyW", "ArrowUp"), parsed.profile.keysFor(GameAction.MoveForward))
        assertEquals(listOf("KeyF"), parsed.profile.keysFor(GameAction.Fire))
        assertEquals(listOf<String>(), parsed.profile.keysFor(GameAction.MoveBack))
        assertEquals(0.12, parsed.profile.settings.deadzone, 0.0)
    }

    @Test
    fun protocolToleratesMissingSections() {
        val parsed = CardboardProtocol.parseState(
            """{"type":"state","profile":{"name":"Minimo","bindings":{},"settings":{}}}""",
        )
        assertNotNull(parsed)
        parsed!!
        assertEquals("Minimo", parsed.profile.name)
        assertEquals(InputSnapshot(), parsed.snapshot)
        assertEquals("", parsed.status.version)
        assertFalse(parsed.status.streamingEnabled)
        assertFalse(parsed.status.paused)
        assertFalse(parsed.status.headLookEnabled)
        assertEquals(0.0, parsed.status.streamFps, 0.0)
    }

    @Test
    fun lookMessagesAreLocaleIndependentJson() {
        val previous = Locale.getDefault()
        try {
            Locale.setDefault(Locale.ITALY)
            val text = CardboardProtocol.lookMessage(0.25, -0.5)
            assertEquals("{\"type\":\"look\",\"dx\":0.25000,\"dy\":-0.50000}", text)

            val json = JSONObject(text)
            assertEquals("look", json.getString("type"))
            assertEquals(0.25, json.getDouble("dx"), 0.0)
            assertEquals(-0.5, json.getDouble("dy"), 0.0)
        } finally {
            Locale.setDefault(previous)
        }
        assertEquals("{\"type\":\"lookRecenter\"}", CardboardProtocol.LOOK_RECENTER_MESSAGE)
    }

    @Test
    fun protocolParsesSbsLayoutAndRejectsInvalidOnes() {
        val parsed = CardboardProtocol.parseSbs("""{"type":"sbs","scale":0.8,"distance":-0.1}""")
        assertNotNull(parsed)
        assertEquals(0.8, parsed!!.sbsScale, 0.0)
        assertEquals(-0.1, parsed.sbsDistance, 0.0)

        assertNull(CardboardProtocol.parseSbs("""{"type":"sbs","scale":"abc","distance":0.0}"""))
        assertNull(CardboardProtocol.parseSbs("""{"type":"sbs","scale":0.8}"""))
        assertNull(CardboardProtocol.parseSbs("""{"type":"state","scale":0.8,"distance":0.0}"""))
        assertNull(CardboardProtocol.parseSbs("not json"))
        // parseState ignora i messaggi sbs (non sono stati completi).
        assertNull(CardboardProtocol.parseState("""{"type":"sbs","scale":0.8,"distance":-0.1}"""))
    }

    @Test
    fun protocolRejectsOtherOrMalformedMessages() {
        assertNull(CardboardProtocol.parseState("""{"type":"pong","t":123}"""))
        assertNull(CardboardProtocol.parseState("""{"type":"state"}"""))
        assertNull(CardboardProtocol.parseState("not json"))
        assertNull(CardboardProtocol.parseState(""))
        assertNull(CardboardProtocol.parseState("[]"))
    }

    @Test
    fun keyCatalogLabelsAreItalianAndComplete() {
        assertEquals("W", KeyCatalog.label("KeyW"))
        assertEquals("↑", KeyCatalog.label("ArrowUp"))
        assertEquals("Spazio", KeyCatalog.label("Space"))
        assertEquals("Shift sx", KeyCatalog.label("ShiftLeft"))
        assertEquals("Ctrl sx", KeyCatalog.label("ControlLeft"))
        assertEquals("Esc", KeyCatalog.label("Escape"))
        assertEquals("Invio", KeyCatalog.label("Enter"))
        assertEquals("Num 5", KeyCatalog.label("Numpad5"))
        assertEquals("F12", KeyCatalog.label("F12"))
        assertEquals("TastoIgnoto", KeyCatalog.label("TastoIgnoto"))

        assertTrue(KeyCatalog.isKnown("KeyW"))
        assertTrue(KeyCatalog.isKnown("NumpadMultiply"))
        assertFalse(KeyCatalog.isKnown("KeyWW"))
        assertFalse(KeyCatalog.isKnown(""))
    }

    @Test
    fun keyCatalogIncludesMouseButtonsAndWheel() {
        val expected = linkedMapOf(
            "MouseLeft" to "Mouse sx",
            "MouseRight" to "Mouse dx",
            "MouseMiddle" to "Mouse centrale",
            "MouseBack" to "Mouse X1",
            "MouseForward" to "Mouse X2",
            "WheelUp" to "Rotellina ↑",
            "WheelDown" to "Rotellina ↓",
            "WheelLeft" to "Rotellina ←",
            "WheelRight" to "Rotellina →",
        )
        for ((token, label) in expected) {
            assertTrue("Token mouse sconosciuto: $token", KeyCatalog.isKnown(token))
            assertEquals(label, KeyCatalog.label(token))
        }
        assertEquals(expected.keys.toList(), KeyCatalog.mouseKeys)
        assertEquals(KeyCatalog.mouseKeys.size, KeyCatalog.mouseKeys.toSet().size)
        assertFalse(KeyCatalog.isKnown("MouseSide"))
        assertEquals("MouseSide", KeyCatalog.label("MouseSide"))
    }

    @Test
    fun keyCatalogQuickKeysAreKnownAndUnique() {
        val quick = KeyCatalog.quickKeys
        assertEquals(quick.size, quick.toSet().size)
        for (token in quick) {
            assertTrue("Token rapido sconosciuto: $token", KeyCatalog.isKnown(token))
        }
        assertTrue(quick.containsAll(defaultProfile.bindings.values.flatten()))
    }

    @Test
    fun actionCatalogHasSixteenActionsInThreeGroups() {
        assertEquals(16, ActionCatalog.all.size)
        assertEquals(GameAction.entries.size, ActionCatalog.all.size)
        assertEquals(ActionCatalog.all.size, ActionCatalog.all.map { it.action }.toSet().size)
        assertEquals(3, ActionCatalog.groups.size)
        assertEquals(
            listOf("Movimento · stick sinistro", "Visuale · stick destro", "Azioni · pulsanti"),
            ActionCatalog.groups.map { it.first },
        )
        assertEquals(4, ActionCatalog.groups[0].second.size)
        assertEquals(4, ActionCatalog.groups[1].second.size)
        assertEquals(8, ActionCatalog.groups[2].second.size)
        assertEquals("A", ActionCatalog.get(GameAction.Jump).gamepadTarget)
        assertEquals("Grilletto dx · RT", ActionCatalog.get(GameAction.Fire).gamepadTarget)
        assertEquals(GameAction.Fire, ActionCatalog.byId("Fire")?.action)
        assertNull(ActionCatalog.byId("NonEsiste"))
    }

    @Test
    fun androidKeyEventsMapToW3cTokens() {
        assertEquals("KeyA", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_A))
        assertEquals("KeyZ", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_Z))
        assertEquals("Digit0", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_0))
        assertEquals("Digit9", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_9))
        assertEquals("Numpad0", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_NUMPAD_0))
        assertEquals("Numpad9", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_NUMPAD_9))
        assertEquals("F1", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_F1))
        assertEquals("F12", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_F12))
        assertEquals("ArrowUp", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_DPAD_UP))
        assertEquals("ArrowDown", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_DPAD_DOWN))
        assertEquals("ArrowLeft", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_DPAD_LEFT))
        assertEquals("ArrowRight", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_DPAD_RIGHT))
        assertEquals("Space", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_SPACE))
        assertEquals("Enter", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_ENTER))
        assertEquals("NumpadEnter", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_NUMPAD_ENTER))
        assertEquals("Escape", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_ESCAPE))
        assertEquals("Tab", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_TAB))
        assertEquals("Backspace", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_DEL))
        assertEquals("Delete", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_FORWARD_DEL))
        assertEquals("CapsLock", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_CAPS_LOCK))
        assertEquals("ShiftLeft", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_SHIFT_LEFT))
        assertEquals("ShiftRight", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_SHIFT_RIGHT))
        assertEquals("ControlLeft", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_CTRL_LEFT))
        assertEquals("ControlRight", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_CTRL_RIGHT))
        assertEquals("AltLeft", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_ALT_LEFT))
        assertEquals("AltRight", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_ALT_RIGHT))
        assertEquals("Minus", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_MINUS))
        assertEquals("Equal", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_EQUALS))
        assertEquals("BracketLeft", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_LEFT_BRACKET))
        assertEquals("BracketRight", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_RIGHT_BRACKET))
        assertEquals("Backslash", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_BACKSLASH))
        assertEquals("Semicolon", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_SEMICOLON))
        assertEquals("Quote", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_APOSTROPHE))
        assertEquals("Backquote", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_GRAVE))
        assertEquals("Comma", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_COMMA))
        assertEquals("Period", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_PERIOD))
        assertEquals("Slash", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_SLASH))
        assertEquals("Insert", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_INSERT))
        assertEquals("Home", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_MOVE_HOME))
        assertEquals("End", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_MOVE_END))
        assertEquals("PageUp", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_PAGE_UP))
        assertEquals("PageDown", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_PAGE_DOWN))
        assertEquals("NumpadAdd", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_NUMPAD_ADD))
        assertEquals("NumpadSubtract", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_NUMPAD_SUBTRACT))
        assertEquals("NumpadMultiply", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_NUMPAD_MULTIPLY))
        assertEquals("NumpadDivide", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_NUMPAD_DIVIDE))
        assertEquals("NumpadDecimal", KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_NUMPAD_DOT))
    }

    @Test
    fun unmappedAndroidKeysReturnNull() {
        assertNull(KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_VOLUME_UP))
        assertNull(KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_HOME))
        assertNull(KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_BACK))
        assertNull(KeyCatalog.androidKeyCodeToToken(KeyEvent.KEYCODE_POWER))
    }

    @Test
    fun everyMappedAndroidTokenIsKnownToCatalog() {
        for (keyCode in KeyEvent.KEYCODE_A..KeyEvent.KEYCODE_Z) {
            val token = KeyCatalog.androidKeyCodeToToken(keyCode)
            assertNotNull("KEYCODE $keyCode non mappato", token)
            assertTrue("Token non in catalogo: $token", KeyCatalog.isKnown(token!!))
        }
        val samples = listOf(
            KeyEvent.KEYCODE_SPACE, KeyEvent.KEYCODE_SHIFT_LEFT, KeyEvent.KEYCODE_CTRL_RIGHT,
            KeyEvent.KEYCODE_ESCAPE, KeyEvent.KEYCODE_GRAVE, KeyEvent.KEYCODE_NUMPAD_ENTER,
            KeyEvent.KEYCODE_DPAD_LEFT, KeyEvent.KEYCODE_F5,
        )
        for (keyCode in samples) {
            val token = KeyCatalog.androidKeyCodeToToken(keyCode)
            assertTrue("Token non in catalogo per KEYCODE $keyCode: $token", token != null && KeyCatalog.isKnown(token))
        }
    }
}
