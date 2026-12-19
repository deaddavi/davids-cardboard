package com.davidscardboard.app

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import android.view.Surface
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.State
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithCache
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.clipRect
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import com.davidscardboard.app.core.HeadTracking
import com.davidscardboard.app.core.SbsEyeRect
import com.davidscardboard.app.core.SbsLayout
import com.davidscardboard.app.core.ViewerSettings
import com.davidscardboard.app.net.CardboardRepository
import com.davidscardboard.app.net.ConnectionState
import com.davidscardboard.app.ui.theme.CardboardTheme
import com.davidscardboard.app.ui.theme.Cyan
import com.davidscardboard.app.ui.theme.Danger
import com.davidscardboard.app.ui.theme.Lime
import com.davidscardboard.app.ui.theme.TextMuted
import com.davidscardboard.app.ui.theme.TextPrimary
import com.davidscardboard.app.ui.theme.Warning
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.collect
import kotlinx.coroutines.withContext
import java.util.Locale
import kotlin.math.abs
import kotlin.math.roundToInt
import kotlin.math.sqrt

private enum class HeadTrackingStatus { STARTING, ACTIVE, NO_SENSOR }

/**
 * Visore Cardboard: schermo intero landscape, split-screen stereo del flusso del PC e
 * head tracking (rotation vector) che invia delta di imbardata/beccheggio al server per
 * inclinare lo stick destro analogico del gamepad virtuale.
 */
class HeadsetActivity : ComponentActivity(), SensorEventListener {
    private lateinit var repository: CardboardRepository
    private var sensorManager: SensorManager? = null
    private var rotationSensor: Sensor? = null

    private val trackingStatus = mutableStateOf(HeadTrackingStatus.STARTING)

    private val rotationMatrix = FloatArray(9)
    private val remappedMatrix = FloatArray(9)
    private val previousMatrix = FloatArray(9)
    private var hasLastSample = false
    private var accumulatedDx = 0.0
    private var accumulatedDy = 0.0
    private var lastSendNs = 0L
    private var wifiLock: WifiManager.WifiLock? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        repository = (application as CardboardApp).repository

        WindowCompat.setDecorFitsSystemWindows(window, false)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        hideSystemBars()

        setContent {
            CardboardTheme {
                val connection by repository.connection.collectAsState()
                val status by repository.status.collectAsState()
                val fps by repository.frameFps.collectAsState()
                val rttMs by repository.networkRttMs.collectAsState()
                val viewerSettings by repository.viewerSettings.collectAsState()
                val tracking by trackingStatus
                val paused = status?.paused == true
                // Lo stato del frame viene letto in fase di disegno (Canvas): niente recomposition
                // dell'HUD a ogni frame; solo il passaggio "in attesa -> primo frame" cambia l'UI.
                val frameState = remember { mutableStateOf<ImageBitmap?>(null) }

                LaunchedEffect(Unit) {
                    // collect (non collectLatest): ogni decodifica arriva a termine e i frame
                    // intermedi vengono saltati dal buffer DROP_OLDEST, senza lavoro sprecato.
                    val decoder = FrameDecoder()
                    repository.frames.collect { bytes ->
                        val decoded = withContext(Dispatchers.Default) { decoder.decode(bytes) }
                        if (decoded != null) frameState.value = decoded.asImageBitmap()
                    }
                }

                HeadsetViewport(
                    frameState = frameState,
                    connection = connection,
                    fps = fps,
                    rttMs = rttMs,
                    tracking = tracking,
                    paused = paused,
                    viewerSettings = viewerSettings,
                    onAdjustSbsScale = { steps -> repository.adjustSbsScale(steps) },
                    onAdjustSbsDistance = { steps -> repository.adjustSbsDistance(steps) },
                    onRecenterLook = { repository.recenterLook() },
                    onExit = { finish() },
                )
            }
        }
    }

    override fun onResume() {
        super.onResume()
        hideSystemBars()
        acquireLowLatencyWifi()
        startTracking()
    }

    override fun onPause() {
        super.onPause()
        stopTracking()
        releaseLowLatencyWifi()
    }

    /**
     * Chiede al Wi-Fi del telefono la modalità a bassa latenza (Android 10+: niente risparmio
     * energetico Wi-Fi, che aggiunge anche 100+ ms di attesa ai pacchetti) mentre il visore è aperto.
     */
    private fun acquireLowLatencyWifi() {
        if (wifiLock != null) return
        try {
            val wifi = applicationContext.getSystemService(Context.WIFI_SERVICE) as? WifiManager ?: return
            val mode = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                WifiManager.WIFI_MODE_FULL_LOW_LATENCY
            } else {
                @Suppress("DEPRECATION")
                WifiManager.WIFI_MODE_FULL_HIGH_PERF
            }
            val lock = wifi.createWifiLock(mode, "davids_cardboard_stream")
            lock.setReferenceCounted(false)
            lock.acquire()
            wifiLock = lock
        } catch (_: Exception) {
            // Permessi o driver Wi-Fi non disponibili: lo streaming funziona comunque.
        }
    }

    private fun releaseLowLatencyWifi() {
        val lock = wifiLock ?: return
        wifiLock = null
        try {
            if (lock.isHeld) lock.release()
        } catch (_: Exception) {
        }
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) hideSystemBars()
    }

    private fun hideSystemBars() {
        val controller = WindowInsetsControllerCompat(window, window.decorView)
        controller.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        controller.hide(WindowInsetsCompat.Type.systemBars())
    }

    private fun startTracking() {
        if (sensorManager == null) {
            sensorManager = getSystemService(Context.SENSOR_SERVICE) as? SensorManager
        }
        val manager = sensorManager
        if (manager == null) {
            trackingStatus.value = HeadTrackingStatus.NO_SENSOR
            return
        }
        val sensor = manager.getDefaultSensor(Sensor.TYPE_GAME_ROTATION_VECTOR)
            ?: manager.getDefaultSensor(Sensor.TYPE_ROTATION_VECTOR)
        rotationSensor = sensor
        hasLastSample = false
        accumulatedDx = 0.0
        accumulatedDy = 0.0
        if (sensor == null) {
            trackingStatus.value = HeadTrackingStatus.NO_SENSOR
            return
        }
        trackingStatus.value = HeadTrackingStatus.STARTING
        val registered = try {
            manager.registerListener(this, sensor, SensorManager.SENSOR_DELAY_FASTEST)
        } catch (_: Exception) {
            false
        }
        if (!registered) trackingStatus.value = HeadTrackingStatus.NO_SENSOR
    }

    private fun stopTracking() {
        sensorManager?.unregisterListener(this)
        hasLastSample = false
        accumulatedDx = 0.0
        accumulatedDy = 0.0
    }

    override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) = Unit

    override fun onSensorChanged(event: SensorEvent) {
        if (event.accuracy == SensorManager.SENSOR_STATUS_UNRELIABLE) return
        val values = event.values ?: return
        if (values.size < 3) return

        // Rotation vector -> matrice di rotazione nel sistema del telefono.
        SensorManager.getRotationMatrixFromVector(rotationMatrix, values)

        // Riallinea il sistema al layout corrente dello schermo (X a destra, Y in alto, Z verso l'utente).
        val (axisX, axisY) = when (currentDisplayRotation()) {
            Surface.ROTATION_90 -> SensorManager.AXIS_Y to SensorManager.AXIS_MINUS_X
            Surface.ROTATION_180 -> SensorManager.AXIS_MINUS_X to SensorManager.AXIS_MINUS_Y
            Surface.ROTATION_270 -> SensorManager.AXIS_MINUS_Y to SensorManager.AXIS_X
            else -> SensorManager.AXIS_X to SensorManager.AXIS_Y
        }
        if (!SensorManager.remapCoordinateSystem(rotationMatrix, axisX, axisY, remappedMatrix)) return
        val nowNs = SystemClock.elapsedRealtimeNanos()

        if (!hasLastSample) {
            remappedMatrix.copyInto(previousMatrix)
            hasLastSample = true
            accumulatedDx = 0.0
            accumulatedDy = 0.0
            lastSendNs = nowNs
            trackingStatus.value = HeadTrackingStatus.ACTIVE
            // Il centro dello stick destro parte dalla posa attuale della testa.
            repository.recenterLook()
            return
        }

        // Delta incrementali dalla rotazione relativa tra due matrici consecutive: niente angoli di
        // Eulero, così il verso di imbardata e beccheggio resta corretto anche oltre lo sguardo verticale.
        val delta = HeadTracking.delta(previousMatrix, remappedMatrix)
        remappedMatrix.copyInto(previousMatrix)

        if (trackingStatus.value != HeadTrackingStatus.ACTIVE) trackingStatus.value = HeadTrackingStatus.ACTIVE
        if (abs(delta.yaw) > MAX_STEP_RAD || abs(delta.pitch) > MAX_STEP_RAD) return

        // In pausa il test dei binding è sospeso: il mouse look resta fermo.
        if (repository.status.value?.paused == true) {
            accumulatedDx = 0.0
            accumulatedDy = 0.0
            lastSendNs = nowNs
            return
        }

        accumulatedDx += delta.yaw
        accumulatedDy += delta.pitch
        if (nowNs - lastSendNs >= SEND_INTERVAL_NS) {
            if (accumulatedDx != 0.0 || accumulatedDy != 0.0) {
                repository.sendLook(accumulatedDx, accumulatedDy)
            }
            accumulatedDx = 0.0
            accumulatedDy = 0.0
            lastSendNs = nowNs
        }
    }

    private fun currentDisplayRotation(): Int {
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            display?.rotation ?: Surface.ROTATION_0
        } else {
            @Suppress("DEPRECATION")
            windowManager.defaultDisplay.rotation
        }
    }

    companion object {
        private const val MAX_STEP_RAD = 0.6
        private const val SEND_INTERVAL_NS = 8_000_000L
    }
}

@Composable
private fun HeadsetViewport(
    frameState: State<ImageBitmap?>,
    connection: ConnectionState,
    fps: Double,
    rttMs: Int?,
    tracking: HeadTrackingStatus,
    paused: Boolean,
    viewerSettings: ViewerSettings,
    onAdjustSbsScale: (Int) -> Unit,
    onAdjustSbsDistance: (Int) -> Unit,
    onRecenterLook: () -> Unit,
    onExit: () -> Unit,
) {
    // Come in un player video: un tocco sull'immagine nasconde l'HUD, un altro lo riporta.
    var hudVisible by remember { mutableStateOf(true) }
    // Si ricompone solo quando arriva il primo frame (o si torna in attesa), non a ogni frame.
    val hasFrame by remember { derivedStateOf { frameState.value != null } }

    Box(Modifier.fillMaxSize().background(Color.Black)) {
        Spacer(
            Modifier
                .fillMaxSize()
                .drawWithCache {
                    val w = size.width
                    val h = size.height
                    val half = halfWidth(w)
                    // I pennelli della vignettatura dipendono solo dalla geometria: creati una volta
                    // per dimensione invece di allocare due shader radiali a ogni frame.
                    val leftShade = eyeShadeBrush(0f, half, h)
                    val rightShade = eyeShadeBrush(half, w - half, h)
                    onDrawBehind {
                        if (w <= 1f || h <= 1f) return@onDrawBehind
                        // Lettura in fase di disegno: niente recomposition dell'HUD a ogni frame.
                        val frame = frameState.value
                        if (frame != null) {
                            val leftEye = SbsLayout.eyeRect(w, h, 0, viewerSettings.sbsScale, viewerSettings.sbsDistance)
                            val rightEye = SbsLayout.eyeRect(w, h, 1, viewerSettings.sbsScale, viewerSettings.sbsDistance)
                            // Ogni occhio resta ritagliato nella propria metà anche quando la distanza lo sposta.
                            clipRect(left = 0f, top = 0f, right = half, bottom = h) {
                                drawEye(frame, leftEye.left, leftEye.top, leftEye.width, leftEye.height)
                            }
                            clipRect(left = half, top = 0f, right = w, bottom = h) {
                                drawEye(frame, rightEye.left, rightEye.top, rightEye.width, rightEye.height)
                            }
                        }
                        if (leftShade != null) {
                            drawRect(brush = leftShade, topLeft = Offset(0f, 0f), size = Size(half, h))
                        }
                        if (rightShade != null) {
                            drawRect(brush = rightShade, topLeft = Offset(half, 0f), size = Size(w - half, h))
                        }
                        drawLine(Color(0xFF02040A), Offset(half, 0f), Offset(half, h), strokeWidth = 3f)
                    }
                },
        )

        if (!hasFrame) {
            Row(Modifier.fillMaxSize()) {
                WaitingPanel(connection, Modifier.weight(1f).fillMaxHeight())
                WaitingPanel(connection, Modifier.weight(1f).fillMaxHeight())
            }
        }

        // Livello trasparente a tutto schermo: un tocco fuori dalle scritte nasconde o rimostra l'HUD.
        Box(
            Modifier
                .fillMaxSize()
                .pointerInput(Unit) {
                    detectTapGestures { hudVisible = !hudVisible }
                },
        )

        if (hudVisible) {
            // HUD duplicato in entrambi gli occhi, così è leggibile con il visore.
            Row(Modifier.fillMaxSize()) {
                EyeHud(
                    modifier = Modifier.weight(1f).fillMaxHeight(),
                    connection = connection,
                    fps = fps,
                    rttMs = rttMs,
                    tracking = tracking,
                    paused = paused,
                    viewerSettings = viewerSettings,
                    onAdjustSbsScale = onAdjustSbsScale,
                    onAdjustSbsDistance = onAdjustSbsDistance,
                    onRecenterLook = onRecenterLook,
                    onExit = onExit,
                )
                EyeHud(
                    modifier = Modifier.weight(1f).fillMaxHeight(),
                    connection = connection,
                    fps = fps,
                    rttMs = rttMs,
                    tracking = tracking,
                    paused = paused,
                    viewerSettings = viewerSettings,
                    onAdjustSbsScale = onAdjustSbsScale,
                    onAdjustSbsDistance = onAdjustSbsDistance,
                    onRecenterLook = onRecenterLook,
                    onExit = onExit,
                )
            }
        }
    }
}

private fun halfWidth(totalWidth: Float): Float = totalWidth / 2f

@Composable
private fun WaitingPanel(connection: ConnectionState, modifier: Modifier = Modifier) {
    Column(
        modifier = modifier.padding(horizontal = 20.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.Center,
    ) {
        Text(
            text = "In attesa del flusso video…",
            style = MaterialTheme.typography.titleMedium,
            color = TextPrimary,
            textAlign = TextAlign.Center,
        )
        Spacer(Modifier.height(6.dp))
        Text(
            text = when (connection) {
                is ConnectionState.Connected -> "Il server non sta ancora inviando frame dello schermo."
                is ConnectionState.Reconnecting -> "Connessione persa: riconnessione in corso…"
                is ConnectionState.Connecting -> "Connessione al server in corso…"
                else -> "Server non connesso. Esci e controlla la scheda Connessione."
            },
            style = MaterialTheme.typography.bodySmall,
            color = TextMuted,
            textAlign = TextAlign.Center,
        )
    }
}

@Composable
private fun EyeHud(
    modifier: Modifier,
    connection: ConnectionState,
    fps: Double,
    rttMs: Int?,
    tracking: HeadTrackingStatus,
    paused: Boolean,
    viewerSettings: ViewerSettings,
    onAdjustSbsScale: (Int) -> Unit,
    onAdjustSbsDistance: (Int) -> Unit,
    onRecenterLook: () -> Unit,
    onExit: () -> Unit,
) {
    Box(modifier = modifier.padding(horizontal = 14.dp, vertical = 12.dp)) {
        Row(
            modifier = Modifier
                .align(Alignment.TopCenter)
                // Assorbe i tocchi sulle scritte: solo quelli fuori dall'HUD lo nascondono.
                .pointerInput(Unit) { detectTapGestures { } },
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            HudPill(
                text = String.format(Locale.US, "%.0f fps", fps),
                accent = if (fps > 0.5) Lime else TextMuted,
            )
            when (connection) {
                is ConnectionState.Connected -> HudPill("Connesso", Lime)
                is ConnectionState.Reconnecting -> HudPill("Riconnessione…", Warning)
                is ConnectionState.Connecting -> HudPill("Connessione…", Warning)
                else -> HudPill("Disconnesso", Danger)
            }
            if (rttMs != null) {
                // Latenza di andata/ritorno del Wi-Fi misurata con ping/pong WebSocket.
                val accent = when {
                    rttMs < 40 -> Lime
                    rttMs < 90 -> Warning
                    else -> Danger
                }
                HudPill("Rete $rttMs ms", accent)
            }
            if (paused) {
                HudPill("Test binding in pausa", Warning)
            }
        }

        Column(
            modifier = Modifier
                .align(Alignment.BottomCenter)
                // Assorbe i tocchi su pillole e controlli (i pulsanti restano cliccabili).
                .pointerInput(Unit) { detectTapGestures { } },
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                when (tracking) {
                    HeadTrackingStatus.ACTIVE -> HudPill("Head tracking attivo", Cyan)
                    HeadTrackingStatus.STARTING -> HudPill("Calibrazione sensore…", Warning)
                    HeadTrackingStatus.NO_SENSOR ->
                        HudPill("Sensore di rotazione assente: head tracking non disponibile", Danger)
                }
                if (tracking == HeadTrackingStatus.ACTIVE) {
                    HudActionPill(text = "Ricentra", onClick = onRecenterLook)
                }
            }
            HudSbsControls(
                label = "SBS",
                valueText = "${viewerSettings.sbsPercent}%",
                canDecrease = viewerSettings.sbsPercent > ViewerSettings.MIN_SBS_PERCENT,
                canIncrease = viewerSettings.sbsPercent < ViewerSettings.MAX_SBS_PERCENT,
                onDecrease = { onAdjustSbsScale(-1) },
                onIncrease = { onAdjustSbsScale(1) },
            )
            HudSbsControls(
                label = "DIST",
                valueText = viewerSettings.sbsDistanceLabel,
                canDecrease = viewerSettings.sbsDistancePercent > ViewerSettings.MIN_SBS_DISTANCE_PERCENT,
                canIncrease = viewerSettings.sbsDistancePercent < ViewerSettings.MAX_SBS_DISTANCE_PERCENT,
                onDecrease = { onAdjustSbsDistance(-1) },
                onIncrease = { onAdjustSbsDistance(1) },
            )
            Box(
                modifier = Modifier
                    .clip(RoundedCornerShape(50))
                    .background(Color(0xE6121C2C))
                    .border(1.dp, Danger.copy(alpha = 0.85f), RoundedCornerShape(50))
                    .clickable(onClick = onExit)
                    .height(46.dp)
                    .padding(horizontal = 26.dp),
                contentAlignment = Alignment.Center,
            ) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    Spacer(Modifier.width(2.dp))
                    Text(
                        text = "Esci",
                        style = MaterialTheme.typography.titleMedium,
                        color = TextPrimary,
                        fontWeight = FontWeight.SemiBold,
                    )
                }
            }
        }
    }
}

/** Controlli compatti per grandezza e distanza degli schermi SBS: − / valore / + (passi del 5%). */
@Composable
private fun HudSbsControls(
    label: String,
    valueText: String,
    canDecrease: Boolean,
    canIncrease: Boolean,
    onDecrease: () -> Unit,
    onIncrease: () -> Unit,
) {
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        HudRoundButton(
            label = "−",
            enabled = canDecrease,
            onClick = onDecrease,
        )
        HudPill(text = "$label $valueText", accent = Cyan)
        HudRoundButton(
            label = "+",
            enabled = canIncrease,
            onClick = onIncrease,
        )
    }
}

@Composable
private fun HudRoundButton(label: String, enabled: Boolean, onClick: () -> Unit) {
    val borderColor = if (enabled) Cyan.copy(alpha = 0.6f) else TextMuted.copy(alpha = 0.35f)
    val textColor = if (enabled) TextPrimary else TextMuted.copy(alpha = 0.6f)
    Box(
        modifier = Modifier
            .size(40.dp)
            .clip(CircleShape)
            .background(Color(0xE6121C2C))
            .border(1.dp, borderColor, CircleShape)
            .clickable(enabled = enabled, onClick = onClick),
        contentAlignment = Alignment.Center,
    ) {
        Text(
            text = label,
            style = MaterialTheme.typography.titleMedium,
            color = textColor,
            fontWeight = FontWeight.SemiBold,
        )
    }
}

@Composable
private fun HudPill(text: String, accent: Color) {
    Text(
        text = text,
        style = MaterialTheme.typography.labelMedium,
        color = TextPrimary,
        textAlign = TextAlign.Center,
        modifier = Modifier
            .clip(RoundedCornerShape(50))
            .background(Color(0xB30A1220))
            .border(1.dp, accent.copy(alpha = 0.55f), RoundedCornerShape(50))
            .padding(horizontal = 12.dp, vertical = 6.dp),
    )
}

@Composable
private fun HudActionPill(text: String, onClick: () -> Unit) {
    Text(
        text = text,
        style = MaterialTheme.typography.labelMedium,
        color = Cyan,
        fontWeight = FontWeight.SemiBold,
        textAlign = TextAlign.Center,
        modifier = Modifier
            .clip(RoundedCornerShape(50))
            .background(Color(0xE6121C2C))
            .border(1.dp, Cyan.copy(alpha = 0.85f), RoundedCornerShape(50))
            .clickable(onClick = onClick)
            .padding(horizontal = 14.dp, vertical = 6.dp),
    )
}

/**
 * Disegna un occhio riempiendo l'area indicata (center-crop) senza deformare il frame.
 * L'area è centrata nella metà dell'occhio e scalata in base alla scala SBS scelta: sotto il
 * 100% resta dentro la metà (intero schermo visibile con bande), sopra il 100% la supera e il
 * clipRect del Canvas ne mostra solo la porzione centrale, riempiendo i due lati del display.
 */
private fun DrawScope.drawEye(
    frame: ImageBitmap,
    dstLeft: Float,
    dstTop: Float,
    dstWidth: Float,
    dstHeight: Float,
) {
    val imgW = frame.width
    val imgH = frame.height
    if (imgW <= 0 || imgH <= 0 || dstWidth <= 0f || dstHeight <= 0f) return

    // Adatta l'intero schermo del PC dentro l'area dell'occhio senza tagliarlo: le eventuali
    // bande nere riempiono lo spazio in eccesso, nessun bordo o menu viene perso.
    val area = SbsEyeRect(dstLeft, dstTop, dstWidth, dstHeight)
    val fitted = SbsLayout.fitRect(imgW, imgH, area)
    if (fitted.width <= 0f || fitted.height <= 0f) return

    drawImage(
        image = frame,
        srcOffset = IntOffset.Zero,
        srcSize = IntSize(imgW, imgH),
        dstOffset = IntOffset(fitted.left.roundToInt(), fitted.top.roundToInt()),
        dstSize = IntSize(
            fitted.width.roundToInt().coerceAtLeast(1),
            fitted.height.roundToInt().coerceAtLeast(1),
        ),
        filterQuality = FilterQuality.Low,
    )
}

/** Pennello della vignettatura radiale per mascherare i bordi dello schermo dentro il visore. */
private fun eyeShadeBrush(left: Float, width: Float, height: Float): Brush? {
    if (width <= 0f || height <= 0f) return null
    val center = Offset(left + width / 2f, height / 2f)
    val radius = sqrt((width / 2f) * (width / 2f) + (height / 2f) * (height / 2f))
    return Brush.radialGradient(
        colorStops = arrayOf(
            0.0f to Color.Transparent,
            0.55f to Color.Transparent,
            0.82f to Color.Black.copy(alpha = 0.35f),
            1.0f to Color.Black.copy(alpha = 0.92f),
        ),
        center = center,
        radius = radius,
    )
}

/**
 * Decodifica i frame JPEG in RGB_565 riusando a rotazione tre bitmap: niente allocazioni
 * (e garbage collection) per frame, e nessuna sovrascrittura dell'immagine ancora in disegno.
 */
private class FrameDecoder {
    private val buffers = arrayOfNulls<Bitmap>(3)
    private val options = BitmapFactory.Options().apply {
        inPreferredConfig = Bitmap.Config.RGB_565
    }
    private var nextSlot = 0

    fun decode(bytes: ByteArray): Bitmap? {
        val slot = nextSlot
        nextSlot = (nextSlot + 1) % buffers.size
        val reusable = buffers[slot]?.takeIf { !it.isRecycled }
        options.inMutable = reusable != null
        options.inBitmap = reusable
        val decoded = try {
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size, options)
        } catch (_: IllegalArgumentException) {
            // Bitmap non riutilizzabile (es. dimensioni cambiate): decodifica in una nuova.
            buffers[slot] = null
            options.inMutable = false
            options.inBitmap = null
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size, options)
        }
        options.inBitmap = null
        options.inMutable = false
        buffers[slot] = decoded?.takeIf { !it.isRecycled }
        return decoded
    }
}
