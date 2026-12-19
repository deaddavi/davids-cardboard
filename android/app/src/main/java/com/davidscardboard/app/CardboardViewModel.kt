package com.davidscardboard.app

import android.app.Application
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.davidscardboard.app.core.ActionCatalog
import com.davidscardboard.app.core.BindingEditor
import com.davidscardboard.app.core.BindingProfile
import com.davidscardboard.app.core.GameAction
import com.davidscardboard.app.core.KeyCatalog
import com.davidscardboard.app.net.CardboardRepository
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

class CardboardViewModel(application: Application) : AndroidViewModel(application) {
    private val repository: CardboardRepository = (application as CardboardApp).repository

    val connection = repository.connection
    val status = repository.status
    val snapshot = repository.snapshot
    val profile = repository.profile
    val frameFps = repository.frameFps
    val viewerSettings = repository.viewerSettings
    val savedHost: String get() = repository.savedHost
    val savedPort: Int get() = repository.savedPort

    enum class MessageKind { INFO, SUCCESS, ERROR }

    data class UiMessage(val text: String, val kind: MessageKind, val id: Long = System.nanoTime())

    private val _messages = MutableSharedFlow<UiMessage>(extraBufferCapacity = 16)
    val messages = _messages.asSharedFlow()

    private val _busy = MutableStateFlow(false)
    val busy: StateFlow<Boolean> = _busy.asStateFlow()

    fun connect(host: String, port: Int) = repository.connect(host, port)

    fun disconnect() = repository.disconnect()

    fun assignKey(action: GameAction, token: String) {
        if (!KeyCatalog.isKnown(token)) {
            emit("Tasto non supportato dal catalogo.", MessageKind.ERROR)
            return
        }
        val current = profile.value
        val actionLabel = ActionCatalog.get(action).label
        val keyLabel = KeyCatalog.label(token)
        if (token in current.keysFor(action)) {
            emit("$keyLabel è già assegnato a «$actionLabel».", MessageKind.INFO)
            return
        }

        val result = try {
            BindingEditor.addBinding(current, action, token)
        } catch (e: Exception) {
            emit(e.message ?: "Binding non valido.", MessageKind.ERROR)
            return
        }

        val message = when (val movedFrom = result.movedFrom) {
            null -> "$keyLabel assegnato a «$actionLabel»."
            else -> "$keyLabel spostato da «${ActionCatalog.get(movedFrom).label}» a «$actionLabel»."
        }
        save(result.profile, message)
    }

    fun removeKey(action: GameAction, token: String) {
        val actionLabel = ActionCatalog.get(action).label
        val candidate = BindingEditor.removeBinding(profile.value, action, token)
        save(candidate, "${KeyCatalog.label(token)} rimosso da «$actionLabel».")
    }

    fun setLookSensitivity(value: Double) {
        val candidate = profile.value.copy(
            settings = profile.value.settings.copy(lookSensitivity = value.coerceIn(0.1, 3.0)),
        )
        save(candidate, "Impostazioni salvate.")
    }

    fun setInvertY(value: Boolean) {
        val candidate = profile.value.copy(settings = profile.value.settings.copy(invertY = value))
        save(candidate, "Impostazioni salvate.")
    }

    fun setSuppressBoundKeys(value: Boolean) {
        val candidate = profile.value.copy(settings = profile.value.settings.copy(suppressBoundKeys = value))
        save(candidate, "Impostazioni salvate.")
    }

    /** Scala locale degli schermi SBS (50%-200%), condivisa col server. */
    fun setSbsScale(value: Double) = repository.setSbsScale(value)

    fun adjustSbsScale(steps: Int) = repository.adjustSbsScale(steps)

    fun resetSbsScale() = repository.resetSbsScale()

    /** Distanza locale tra gli schermi SBS (−25%…+25%), salvata solo sul telefono. */
    fun setSbsDistance(value: Double) = repository.setSbsDistance(value)

    fun adjustSbsDistance(steps: Int) = repository.adjustSbsDistance(steps)

    fun resetSbsDistance() = repository.resetSbsDistance()

    /** Mette in pausa o riprende il test dei binding diagnostico sul PC. */
    fun togglePause() {
        val current = status.value ?: return
        val target = !current.paused
        viewModelScope.launch {
            val result = repository.setPaused(target)
            if (result.success) {
                val paused = result.paused ?: target
                emit(
                    if (paused) {
                        "Test dei binding in pausa: i tasti tornano al PC."
                    } else {
                        "Test dei binding ripreso."
                    },
                    MessageKind.INFO,
                )
            } else {
                emit(result.error ?: "Impossibile cambiare la pausa del test binding.", MessageKind.ERROR)
            }
        }
    }

    fun resetProfile() {
        if (_busy.value) return
        _busy.value = true
        viewModelScope.launch {
            try {
                val result = repository.resetProfile()
                if (result.success) {
                    emit("Profilo «WASD Classico» ripristinato.", MessageKind.SUCCESS)
                } else {
                    emit(result.error ?: "Ripristino non riuscito.", MessageKind.ERROR)
                }
            } finally {
                _busy.value = false
            }
        }
    }

    private fun save(candidate: BindingProfile, successMessage: String) {
        if (_busy.value) return
        _busy.value = true
        viewModelScope.launch {
            try {
                val result = repository.saveProfile(candidate)
                if (result.success) {
                    emit(successMessage, MessageKind.SUCCESS)
                } else {
                    emit(result.error ?: "Salvataggio non riuscito.", MessageKind.ERROR)
                }
            } finally {
                _busy.value = false
            }
        }
    }

    private fun emit(text: String, kind: MessageKind) {
        _messages.tryEmit(UiMessage(text = text, kind = kind))
    }
}
