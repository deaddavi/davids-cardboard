package com.davidscardboard.app.net

import android.content.Context
import android.os.SystemClock
import com.davidscardboard.app.core.BindingProfile
import com.davidscardboard.app.core.InputSnapshot
import com.davidscardboard.app.core.ProfileJson
import com.davidscardboard.app.core.ViewerSettings
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import okio.ByteString
import org.json.JSONObject
import java.net.ConnectException
import java.net.SocketTimeoutException
import java.util.Locale
import java.util.concurrent.TimeUnit

sealed interface ConnectionState {
    data object Disconnected : ConnectionState
    data object Connecting : ConnectionState
    data class Connected(val host: String, val port: Int) : ConnectionState
    data class Reconnecting(val reason: String) : ConnectionState
    data class Error(val message: String) : ConnectionState

    val isConnected: Boolean get() = this is Connected
}

data class SaveResult(
    val success: Boolean,
    val profile: BindingProfile? = null,
    val error: String? = null,
)

data class PauseResult(
    val success: Boolean,
    val paused: Boolean? = null,
    val error: String? = null,
)

/**
 * Unico punto di contatto col server PC: WebSocket (stato, frame JPEG, head tracking)
 * e REST (salvataggio profilo). Vive nell'Application e viene condiviso tra le activity.
 */
class CardboardRepository(context: Context) {
    private val appContext = context.applicationContext
    private val prefs = appContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    private val wsClient = OkHttpClient.Builder()
        .connectTimeout(4, TimeUnit.SECONDS)
        .readTimeout(0, TimeUnit.MILLISECONDS)
        .pingInterval(15, TimeUnit.SECONDS)
        .build()

    private val httpClient = OkHttpClient.Builder()
        .connectTimeout(4, TimeUnit.SECONDS)
        .readTimeout(6, TimeUnit.SECONDS)
        .writeTimeout(6, TimeUnit.SECONDS)
        .build()

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val lock = Any()
    private val frameLock = Any()

    private var socket: WebSocket? = null
    private var attemptId = 0
    private var attemptCounter = 0
    private var desiredConnected = false
    private var everConnected = false
    private var lastProblem = ""
    private var currentHost = ""
    private var currentPort = 8765
    private var reconnectJob: Job? = null
    private var pingJob: Job? = null

    private var fpsWindowStart = 0L
    private var fpsFrames = 0

    private val _connection = MutableStateFlow<ConnectionState>(ConnectionState.Disconnected)
    val connection: StateFlow<ConnectionState> = _connection.asStateFlow()

    private val _status = MutableStateFlow<ServerStatus?>(null)
    val status: StateFlow<ServerStatus?> = _status.asStateFlow()

    private val _snapshot = MutableStateFlow(InputSnapshot())
    val snapshot: StateFlow<InputSnapshot> = _snapshot.asStateFlow()

    private val _profile = MutableStateFlow(loadDefaultProfile())
    val profile: StateFlow<BindingProfile> = _profile.asStateFlow()

    private val _frames = MutableSharedFlow<ByteArray>(
        replay = 0,
        extraBufferCapacity = 1,
        onBufferOverflow = kotlinx.coroutines.channels.BufferOverflow.DROP_OLDEST,
    )
    val frames = _frames.asSharedFlow()

    private val _frameFps = MutableStateFlow(0.0)
    val frameFps: StateFlow<Double> = _frameFps.asStateFlow()

    /** Round-trip WebSocket verso il server in millisecondi (null = non ancora misurato). */
    private val _networkRttMs = MutableStateFlow<Int?>(null)
    val networkRttMs: StateFlow<Int?> = _networkRttMs.asStateFlow()

    private val _viewerSettings = MutableStateFlow(loadViewerSettings())
    val viewerSettings: StateFlow<ViewerSettings> = _viewerSettings.asStateFlow()

    val savedHost: String get() = prefs.getString(KEY_HOST, "") ?: ""
    val savedPort: Int get() = prefs.getInt(KEY_PORT, DEFAULT_PORT)

    private fun loadViewerSettings(): ViewerSettings {
        val scale = try {
            prefs.getFloat(KEY_SBS_SCALE, ViewerSettings.DEFAULT_SBS_SCALE.toFloat()).toDouble()
        } catch (_: ClassCastException) {
            ViewerSettings.DEFAULT_SBS_SCALE
        }
        val distance = try {
            prefs.getFloat(KEY_SBS_DISTANCE, ViewerSettings.DEFAULT_SBS_DISTANCE.toFloat()).toDouble()
        } catch (_: ClassCastException) {
            ViewerSettings.DEFAULT_SBS_DISTANCE
        }
        return ViewerSettings().withSbsScale(scale).withSbsDistance(distance)
    }

    private fun persistViewerSettings(updated: ViewerSettings, notifyServer: Boolean = true) {
        _viewerSettings.value = updated
        prefs.edit()
            .putFloat(KEY_SBS_SCALE, updated.sbsScale.toFloat())
            .putFloat(KEY_SBS_DISTANCE, updated.sbsDistance.toFloat())
            .apply()
        if (notifyServer) sendSbs(updated)
    }

    /** Invia il layout SBS locale al server (che lo valida, lo salva e lo mostra in dashboard). */
    private fun sendSbs(settings: ViewerSettings) {
        val webSocket = synchronized(lock) { socket } ?: return
        val text = String.format(
            Locale.US,
            "{\"type\":\"sbs\",\"scale\":%.2f,\"distance\":%.2f}",
            settings.sbsScale,
            settings.sbsDistance,
        )
        try {
            webSocket.send(text)
        } catch (_: Exception) {
            // Rete momentaneamente non disponibile: il layout resta applicato in locale.
        }
    }

    /** Applica il layout SBS ricevuto dal server (dashboard PC) senza ritrasmetterlo. */
    fun applyRemoteSbs(scale: Double, distance: Double) {
        val updated = _viewerSettings.value.withSbsScale(scale).withSbsDistance(distance)
        if (updated == _viewerSettings.value) return
        persistViewerSettings(updated, notifyServer = false)
    }

    /** Imposta la scala degli schermi SBS (50%–200%); se connesso viene sincronizzata col server. */
    fun setSbsScale(value: Double) {
        val updated = _viewerSettings.value.withSbsScale(value)
        if (updated == _viewerSettings.value) return
        persistViewerSettings(updated)
    }

    /** Regola la scala degli schermi SBS di [steps] passi da 5 punti percentuali. */
    fun adjustSbsScale(steps: Int) {
        val updated = _viewerSettings.value.adjustedSbsScale(steps)
        if (updated == _viewerSettings.value) return
        persistViewerSettings(updated)
    }

    fun resetSbsScale() {
        setSbsScale(ViewerSettings.DEFAULT_SBS_SCALE)
    }

    /** Imposta la distanza tra gli schermi SBS (−25%…+25%); se connesso viene sincronizzata col server. */
    fun setSbsDistance(value: Double) {
        val updated = _viewerSettings.value.withSbsDistance(value)
        if (updated == _viewerSettings.value) return
        persistViewerSettings(updated)
    }

    /** Regola la distanza tra gli schermi SBS di [steps] passi da 5 punti percentuali. */
    fun adjustSbsDistance(steps: Int) {
        val updated = _viewerSettings.value.adjustedSbsDistance(steps)
        if (updated == _viewerSettings.value) return
        persistViewerSettings(updated)
    }

    fun resetSbsDistance() {
        setSbsDistance(ViewerSettings.DEFAULT_SBS_DISTANCE)
    }

    private fun loadDefaultProfile(): BindingProfile {
        return try {
            appContext.assets.open("default-profile.json").bufferedReader(Charsets.UTF_8).use {
                ProfileJson.fromJson(it.readText())
            }
        } catch (_: Exception) {
            BindingProfile()
        }
    }

    /** Avvia (o riavvia) la connessione verso il companion PC. */
    fun connect(hostRaw: String, portRaw: Int) {
        val host = normalizeHost(hostRaw)
        if (host.isEmpty()) {
            _connection.value = ConnectionState.Error("Inserisci l'indirizzo IP del PC.")
            return
        }
        if (portRaw !in 1..65535) {
            _connection.value = ConnectionState.Error("Porta non valida: usa un valore tra 1 e 65535.")
            return
        }

        synchronized(lock) {
            desiredConnected = true
            everConnected = false
            lastProblem = ""
            currentHost = host
            currentPort = portRaw
            prefs.edit().putString(KEY_HOST, host).putInt(KEY_PORT, portRaw).apply()
            reconnectJob?.cancel()
            reconnectJob = null
            startSocketLocked(host, portRaw, isRetry = false)
        }
    }

    /** Chiude la connessione e ferma i tentativi automatici. */
    fun disconnect() {
        synchronized(lock) {
            desiredConnected = false
            attemptCounter++
            attemptId = attemptCounter
            reconnectJob?.cancel()
            reconnectJob = null
            socket?.close(CLOSE_NORMAL, "disconnect")
            socket = null
            pingJob?.cancel()
            pingJob = null
            everConnected = false
            _connection.value = ConnectionState.Disconnected
            _frameFps.value = 0.0
            _networkRttMs.value = null
        }
        synchronized(frameLock) {
            fpsWindowStart = 0L
            fpsFrames = 0
        }
    }

    private fun startSocketLocked(host: String, port: Int, isRetry: Boolean) {
        val id = ++attemptCounter
        attemptId = id
        lastProblem = if (isRetry) lastProblem else ""
        _connection.value = if (isRetry) ConnectionState.Reconnecting(lastProblem) else ConnectionState.Connecting

        pingJob?.cancel()
        pingJob = null
        _networkRttMs.value = null
        socket?.cancel()
        socket = null

        val url = "ws://$host:$port/ws?role=client"
        val request = try {
            Request.Builder().url(url).build()
        } catch (_: IllegalArgumentException) {
            desiredConnected = false
            _connection.value = ConnectionState.Error("Indirizzo non valido: $url")
            return
        }

        val listener = object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                synchronized(lock) {
                    if (!isCurrentLocked(id)) {
                        webSocket.close(CLOSE_NORMAL, "stale")
                        return
                    }
                    everConnected = true
                    lastProblem = ""
                    socket = webSocket
                    _connection.value = ConnectionState.Connected(currentHost, currentPort)
                    startPingLoopLocked(webSocket, id)
                    // Ricalibra il centro dello stick destro sulla posa attuale della testa.
                    try {
                        webSocket.send(CardboardProtocol.LOOK_RECENTER_MESSAGE)
                    } catch (_: Exception) {
                    }
                }
            }

            override fun onMessage(webSocket: WebSocket, text: String) {
                if (!isCurrent(id)) return
                if (text.startsWith("{\"type\":\"pong\"")) {
                    val sentAt = try {
                        JSONObject(text).optLong("t", -1L)
                    } catch (_: Exception) {
                        -1L
                    }
                    if (sentAt > 0L) {
                        _networkRttMs.value = (SystemClock.elapsedRealtime() - sentAt).coerceAtLeast(0L).toInt()
                    }
                    return
                }
                if (text.startsWith("{\"type\":\"sbs\"")) {
                    val sbs = CardboardProtocol.parseSbs(text) ?: return
                    if (!isCurrent(id)) return
                    applyRemoteSbs(sbs.sbsScale, sbs.sbsDistance)
                    return
                }
                val parsed = CardboardProtocol.parseState(text) ?: return
                if (!isCurrent(id)) return
                val wasPaused = _status.value?.paused == true
                _status.value = parsed.status
                _snapshot.value = parsed.snapshot
                _profile.value = parsed.profile
                if (wasPaused && !parsed.status.paused) {
                    // Alla ripresa dalla pausa il server azzera la posa: ricalibra il centro
                    // sulla posizione attuale della testa.
                    try {
                        webSocket.send(CardboardProtocol.LOOK_RECENTER_MESSAGE)
                    } catch (_: Exception) {
                    }
                }
            }

            override fun onMessage(webSocket: WebSocket, bytes: ByteString) {
                if (!isCurrent(id)) return
                handleFrame(bytes.toByteArray())
            }

            override fun onClosing(webSocket: WebSocket, code: Int, reason: String) {
                webSocket.close(CLOSE_NORMAL, null)
            }

            override fun onClosed(webSocket: WebSocket, code: Int, reason: String) {
                handleSocketEnded(id, "Connessione chiusa dal server ($code).")
            }

            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
                val message = when (t) {
                    is ConnectException -> "PC non raggiungibile: controlla IP, porta e che il server sia avviato."
                    is SocketTimeoutException -> "Timeout di connessione: il PC non risponde."
                    else -> t.message?.takeIf { it.isNotBlank() } ?: "Errore di rete."
                }
                handleSocketEnded(id, message)
            }
        }

        try {
            socket = wsClient.newWebSocket(request, listener)
        } catch (e: Exception) {
            desiredConnected = false
            _connection.value = ConnectionState.Error(e.message ?: "Impossibile aprire la connessione.")
        }
    }

    private fun isCurrent(id: Int): Boolean = synchronized(lock) { isCurrentLocked(id) }

    private fun isCurrentLocked(id: Int): Boolean = desiredConnected && id == attemptId

    /**
     * Ping periodico per misurare il round-trip di rete: il server risponde subito con pong
     * (stesso "t"), così l'HUD del visore mostra la latenza reale del collegamento Wi-Fi.
     */
    private fun startPingLoopLocked(webSocket: WebSocket, id: Int) {
        pingJob?.cancel()
        pingJob = scope.launch {
            while (isActive && isCurrent(id)) {
                val now = SystemClock.elapsedRealtime()
                val sent = try {
                    webSocket.send("{\"type\":\"ping\",\"t\":$now}")
                } catch (_: Exception) {
                    false
                }
                if (!sent) break
                delay(PING_INTERVAL_MS)
            }
        }
    }

    private fun handleSocketEnded(id: Int, reason: String) {
        val retry: Boolean
        synchronized(lock) {
            if (id != attemptId) return
            socket = null
            pingJob?.cancel()
            pingJob = null
            _frameFps.value = 0.0
            _networkRttMs.value = null
            if (desiredConnected && everConnected) {
                lastProblem = reason
                _connection.value = ConnectionState.Reconnecting(reason)
                reconnectJob?.cancel()
                reconnectJob = scope.launch {
                    delay(RECONNECT_DELAY_MS)
                    synchronized(lock) {
                        if (desiredConnected && id == attemptId) {
                            startSocketLocked(currentHost, currentPort, isRetry = true)
                        }
                    }
                }
                retry = true
            } else {
                desiredConnected = false
                _connection.value = ConnectionState.Error(reason)
                retry = false
            }
        }
        if (!retry) {
            synchronized(frameLock) {
                fpsWindowStart = 0L
                fpsFrames = 0
            }
        }
    }

    private fun handleFrame(frame: ByteArray) {
        _frames.tryEmit(frame)

        val now = SystemClock.elapsedRealtime()
        synchronized(frameLock) {
            if (fpsWindowStart == 0L) {
                fpsWindowStart = now
                fpsFrames = 0
            }
            fpsFrames++
            val elapsed = now - fpsWindowStart
            if (elapsed >= 1000L) {
                _frameFps.value = fpsFrames * 1000.0 / elapsed
                fpsFrames = 0
                fpsWindowStart = now
            }
        }
    }

    /** Invia il delta di orientamento della testa (radianti) al server per lo stick destro analogico. */
    fun sendLook(dx: Double, dy: Double) {
        if (dx == 0.0 && dy == 0.0) return
        if (!dx.isFinite() || !dy.isFinite()) return
        val current = synchronized(lock) {
            if (!desiredConnected || attemptId == 0) null else socket
        } ?: return
        try {
            current.send(CardboardProtocol.lookMessage(dx, dy))
        } catch (_: Exception) {
            // La connessione verrà gestita da onFailure.
        }
    }

    /** Ricalibra il centro dello stick destro del gamepad virtuale sulla posa attuale della testa. */
    fun recenterLook() {
        val current = synchronized(lock) {
            if (!desiredConnected || attemptId == 0) null else socket
        } ?: return
        try {
            current.send(CardboardProtocol.LOOK_RECENTER_MESSAGE)
        } catch (_: Exception) {
            // La connessione verrà gestita da onFailure.
        }
    }

    suspend fun saveProfile(candidate: BindingProfile): SaveResult = withContext(Dispatchers.IO) {
        val target = synchronized(lock) { currentHost to currentPort }
        val request = Request.Builder()
            .url("http://${target.first}:${target.second}/api/profile")
            .put(ProfileJson.toJson(candidate).toRequestBody(JSON_MEDIA_TYPE))
            .build()
        executeProfileRequest(request)
    }

    suspend fun resetProfile(): SaveResult = withContext(Dispatchers.IO) {
        val target = synchronized(lock) { currentHost to currentPort }
        val request = Request.Builder()
            .url("http://${target.first}:${target.second}/api/profile/reset")
            .post("{}".toRequestBody(JSON_MEDIA_TYPE))
            .build()
        executeProfileRequest(request)
    }

    /** Mette in pausa (o riprende) il test dei binding diagnostico sul server PC. */
    suspend fun setPaused(paused: Boolean): PauseResult = withContext(Dispatchers.IO) {
        val target = synchronized(lock) { currentHost to currentPort }
        val body = JSONObject().put("paused", paused).toString().toRequestBody(JSON_MEDIA_TYPE)
        val request = Request.Builder()
            .url("http://${target.first}:${target.second}/api/pause")
            .post(body)
            .build()
        try {
            httpClient.newCall(request).execute().use { response ->
                val text = response.body?.string().orEmpty()
                if (response.isSuccessful) {
                    val actual = try {
                        JSONObject(text).optBoolean("paused", paused)
                    } catch (_: Exception) {
                        paused
                    }
                    _status.value = _status.value?.copy(paused = actual)
                    PauseResult(success = true, paused = actual)
                } else {
                    PauseResult(success = false, error = "Errore del server (HTTP ${response.code}).")
                }
            }
        } catch (e: Exception) {
            PauseResult(success = false, error = "Server non raggiungibile: ${e.message ?: "errore di rete"}.")
        }
    }

    private fun executeProfileRequest(request: Request): SaveResult {
        return try {
            httpClient.newCall(request).execute().use { response ->
                val text = response.body?.string().orEmpty()
                if (response.isSuccessful) {
                    val saved = ProfileJson.fromJson(text)
                    _profile.value = saved
                    SaveResult(success = true, profile = saved)
                } else {
                    val error = try {
                        JSONObject(text).optString("error", "Errore del server (HTTP ${response.code}).")
                    } catch (_: Exception) {
                        "Errore del server (HTTP ${response.code})."
                    }
                    SaveResult(success = false, error = error)
                }
            }
        } catch (e: Exception) {
            SaveResult(success = false, error = "Server non raggiungibile: ${e.message ?: "errore di rete"}.")
        }
    }

    private fun normalizeHost(raw: String): String {
        return raw.trim()
            .removePrefix("ws://")
            .removePrefix("wss://")
            .removePrefix("http://")
            .removePrefix("https://")
            .substringBefore('/')
            .trim()
    }

    companion object {
        const val DEFAULT_PORT = 8765
        private const val PREFS_NAME = "davids_cardboard"
        private const val KEY_HOST = "host"
        private const val KEY_PORT = "port"
        private const val KEY_SBS_SCALE = "sbs_scale"
        private const val KEY_SBS_DISTANCE = "sbs_distance"
        private const val RECONNECT_DELAY_MS = 2000L
        private const val PING_INTERVAL_MS = 1000L
        private const val CLOSE_NORMAL = 1000
        private val JSON_MEDIA_TYPE = "application/json; charset=utf-8".toMediaType()
    }
}
