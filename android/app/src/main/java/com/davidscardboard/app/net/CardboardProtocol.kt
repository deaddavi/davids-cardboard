package com.davidscardboard.app.net

import com.davidscardboard.app.core.BindingProfile
import com.davidscardboard.app.core.GamepadState
import com.davidscardboard.app.core.InputSnapshot
import com.davidscardboard.app.core.ProfileJson
import org.json.JSONObject
import java.util.Locale

data class ServerStatus(
    val version: String = "",
    val keyboardHookActive: Boolean = false,
    val keyboardHookError: String? = null,
    val mouseHookActive: Boolean = false,
    val mouseHookError: String? = null,
    val gamepadAvailable: Boolean = false,
    val gamepadName: String = "",
    val gamepadError: String? = null,
    val mouseLookEnabled: Boolean = false,
    val headLookEnabled: Boolean = false,
    val streamingEnabled: Boolean = false,
    val streamFps: Double = 0.0,
    val frameWidth: Int = 0,
    val frameHeight: Int = 0,
    val profileName: String = "",
    val clientConnected: Boolean = false,
    val streamClientCount: Int = 0,
    val paused: Boolean = false,
)

data class ParsedState(
    val server: String,
    val version: String,
    val status: ServerStatus,
    val snapshot: InputSnapshot,
    val profile: BindingProfile,
)

/** Layout SBS inviato dal server (dashboard PC): scala 0.5–2.0 (oltre 1.0 = zoom con crop centrale) e distanza −0.25…+0.25. */
data class SbsMessage(
    val sbsScale: Double,
    val sbsDistance: Double,
)

/** Parser dei messaggi del server (WebSocket) e del profilo. */
object CardboardProtocol {
    /** Messaggio `lookRecenter`: ricalibra il centro dello stick destro sulla posa attuale della testa. */
    const val LOOK_RECENTER_MESSAGE = "{\"type\":\"lookRecenter\"}"

    /** Messaggio `look` con i delta di testa in radianti (Locale.US per il punto decimale). */
    fun lookMessage(dx: Double, dy: Double): String =
        String.format(Locale.US, "{\"type\":\"look\",\"dx\":%.5f,\"dy\":%.5f}", dx, dy)

    fun parseState(text: String): ParsedState? {
        return try {
            val root = JSONObject(text)
            if (root.optString("type") != "state") return null
            val status = parseStatus(root.optJSONObject("status"))
            val snapshot = parseSnapshot(root.optJSONObject("snapshot"))
            val profileObj = root.optJSONObject("profile") ?: return null
            val profile = ProfileJson.fromJson(profileObj)
            ParsedState(
                server = root.optString("server", "David's Cardboard"),
                version = root.optString("version", status.version),
                status = status,
                snapshot = snapshot,
                profile = profile,
            )
        } catch (_: Exception) {
            null
        }
    }

    /** Legge il messaggio `{"type":"sbs","scale":…,"distance":…}`; null se non valido o di altro tipo. */
    fun parseSbs(text: String): SbsMessage? {
        return try {
            val root = JSONObject(text)
            if (root.optString("type") != "sbs") return null
            val scale = root.optDouble("scale", Double.NaN)
            val distance = root.optDouble("distance", Double.NaN)
            if (!scale.isFinite() || !distance.isFinite()) return null
            SbsMessage(sbsScale = scale, sbsDistance = distance)
        } catch (_: Exception) {
            null
        }
    }

    private fun parseStatus(obj: JSONObject?): ServerStatus {
        if (obj == null) return ServerStatus()
        return ServerStatus(
            version = obj.optString("version", ""),
            keyboardHookActive = obj.optBoolean("keyboardHookActive", false),
            keyboardHookError = obj.nullableString("keyboardHookError"),
            mouseHookActive = obj.optBoolean("mouseHookActive", false),
            mouseHookError = obj.nullableString("mouseHookError"),
            gamepadAvailable = obj.optBoolean("gamepadAvailable", false),
            gamepadName = obj.optString("gamepadName", ""),
            gamepadError = obj.nullableString("gamepadError"),
            mouseLookEnabled = obj.optBoolean("mouseLookEnabled", false),
            headLookEnabled = obj.optBoolean("headLookEnabled", false),
            streamingEnabled = obj.optBoolean("streamingEnabled", false),
            streamFps = obj.optDouble("streamFps", 0.0).takeIf { it.isFinite() } ?: 0.0,
            frameWidth = obj.optInt("frameWidth", 0),
            frameHeight = obj.optInt("frameHeight", 0),
            profileName = obj.optString("profileName", ""),
            clientConnected = obj.optBoolean("clientConnected", false),
            streamClientCount = obj.optInt("streamClientCount", 0),
            paused = obj.optBoolean("paused", false),
        )
    }

    private fun parseSnapshot(obj: JSONObject?): InputSnapshot {
        if (obj == null) return InputSnapshot()
        val actions = ArrayList<String>()
        val array = obj.optJSONArray("activeActions")
        if (array != null) {
            for (index in 0 until array.length()) {
                val value = array.optString(index, "")
                if (value.isNotEmpty()) actions.add(value)
            }
        }
        return InputSnapshot(activeActions = actions, gamepad = parseGamepad(obj.optJSONObject("gamepad")))
    }

    private fun parseGamepad(obj: JSONObject?): GamepadState {
        if (obj == null) return GamepadState()
        fun d(key: String): Double = obj.optDouble(key, 0.0).takeIf { it.isFinite() } ?: 0.0
        fun b(key: String): Boolean = obj.optBoolean(key, false)
        return GamepadState(
            leftStickX = d("leftStickX"),
            leftStickY = d("leftStickY"),
            rightStickX = d("rightStickX"),
            rightStickY = d("rightStickY"),
            leftTrigger = d("leftTrigger"),
            rightTrigger = d("rightTrigger"),
            a = b("a"),
            b = b("b"),
            x = b("x"),
            y = b("y"),
            leftShoulder = b("leftShoulder"),
            rightShoulder = b("rightShoulder"),
            back = b("back"),
            start = b("start"),
            leftThumb = b("leftThumb"),
            rightThumb = b("rightThumb"),
            dPadUp = b("dPadUp"),
            dPadDown = b("dPadDown"),
            dPadLeft = b("dPadLeft"),
            dPadRight = b("dPadRight"),
        )
    }

    private fun JSONObject.nullableString(key: String): String? {
        if (!has(key) || isNull(key)) return null
        return optString(key, "").takeIf { it.isNotEmpty() }
    }
}
