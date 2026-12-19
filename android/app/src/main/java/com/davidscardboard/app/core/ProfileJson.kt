package com.davidscardboard.app.core

import org.json.JSONArray
import org.json.JSONObject

/** Serializzazione del profilo compatibile con il server C# (stesso schema JSON). */
object ProfileJson {
    fun fromJson(text: String): BindingProfile = fromJson(JSONObject(text))

    fun fromJson(obj: JSONObject): BindingProfile {
        val bindingsObj = obj.optJSONObject("bindings") ?: JSONObject()
        val bindings = LinkedHashMap<String, List<String>>()
        for (action in GameAction.entries) {
            val array = bindingsObj.optJSONArray(action.name)
            val keys = ArrayList<String>()
            if (array != null) {
                for (index in 0 until array.length()) {
                    val token = array.optString(index, "")
                    if (token.isNotEmpty()) keys.add(token)
                }
            }
            bindings[action.name] = keys
        }

        val settingsObj = obj.optJSONObject("settings")
        val deadzone = settingsObj.finiteDouble("deadzone", 0.12).coerceIn(0.0, 0.5)
        val sensitivity = settingsObj.finiteDouble("lookSensitivity", 1.0).coerceIn(0.1, 3.0)
        val settings = ProfileSettings(
            deadzone = deadzone,
            lookSensitivity = sensitivity,
            invertY = settingsObj?.optBoolean("invertY", false) ?: false,
            suppressBoundKeys = settingsObj?.optBoolean("suppressBoundKeys", true) ?: true,
        )

        val name = obj.optString("name", "").trim().ifEmpty { "Profilo personalizzato" }
        return BindingProfile(
            schemaVersion = obj.optInt("schemaVersion", 1),
            name = name,
            bindings = bindings,
            settings = settings,
        )
    }

    fun toJsonObject(profile: BindingProfile): JSONObject {
        val bindingsObj = JSONObject()
        for (action in GameAction.entries) {
            val array = JSONArray()
            profile.keysFor(action).forEach { array.put(it) }
            bindingsObj.put(action.name, array)
        }

        val settingsObj = JSONObject()
            .put("deadzone", profile.settings.deadzone)
            .put("lookSensitivity", profile.settings.lookSensitivity)
            .put("invertY", profile.settings.invertY)
            .put("suppressBoundKeys", profile.settings.suppressBoundKeys)

        return JSONObject()
            .put("schemaVersion", profile.schemaVersion)
            .put("name", profile.name)
            .put("bindings", bindingsObj)
            .put("settings", settingsObj)
    }

    fun toJson(profile: BindingProfile, pretty: Boolean = false): String {
        val obj = toJsonObject(profile)
        return if (pretty) obj.toString(2) else obj.toString()
    }

    private fun JSONObject?.finiteDouble(key: String, fallback: Double): Double {
        if (this == null || !has(key) || isNull(key)) return fallback
        val value = optDouble(key, fallback)
        return if (value.isFinite()) value else fallback
    }
}
