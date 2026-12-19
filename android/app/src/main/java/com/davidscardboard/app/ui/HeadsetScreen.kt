package com.davidscardboard.app.ui

import android.content.Intent
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.davidscardboard.app.CardboardViewModel
import com.davidscardboard.app.HeadsetActivity
import com.davidscardboard.app.core.ActionCatalog
import com.davidscardboard.app.core.ViewerSettings
import com.davidscardboard.app.net.ConnectionState
import com.davidscardboard.app.ui.theme.Cyan
import com.davidscardboard.app.ui.theme.Danger
import com.davidscardboard.app.ui.theme.Lime
import com.davidscardboard.app.ui.theme.SurfaceHigh
import com.davidscardboard.app.ui.theme.TextMuted
import com.davidscardboard.app.ui.theme.TextPrimary
import com.davidscardboard.app.ui.theme.Warning
import java.util.Locale

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun HeadsetScreen(
    viewModel: CardboardViewModel,
    onGoToConnection: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val connection by viewModel.connection.collectAsState()
    val status by viewModel.status.collectAsState()
    val snapshot by viewModel.snapshot.collectAsState()
    val frameFps by viewModel.frameFps.collectAsState()
    val viewerSettings by viewModel.viewerSettings.collectAsState()
    val context = LocalContext.current
    val connected = connection is ConnectionState.Connected

    Box(modifier.fillMaxSize(), contentAlignment = Alignment.TopCenter) {
        Column(
            modifier = Modifier
                .widthIn(max = 720.dp)
                .fillMaxSize()
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 16.dp)
                .padding(bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp),
        ) {
            Surface(
                modifier = Modifier.fillMaxWidth().padding(top = 8.dp),
                shape = RoundedCornerShape(24.dp),
                color = Color.Transparent,
                border = BorderStroke(1.dp, Cyan.copy(alpha = 0.25f)),
            ) {
                Column(
                    modifier = Modifier
                        .background(
                            Brush.linearGradient(
                                listOf(Color(0xFF0F2A3A), Color(0xFF0B1422), Color(0xFF111C10)),
                            ),
                        )
                        .padding(20.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Text("Visore Cardboard", style = MaterialTheme.typography.headlineMedium, color = TextPrimary)
                    Text(
                        "Split-screen stereo con lente per ogni occhio, grandezza e distanza degli schermi regolabili, " +
                            "stream dello schermo del PC e head tracking per muovere la visuale del gioco.",
                        style = MaterialTheme.typography.bodyMedium,
                        color = TextMuted,
                    )
                    Spacer(Modifier.height(4.dp))
                    Button(
                        onClick = {
                            context.startActivity(Intent(context, HeadsetActivity::class.java))
                        },
                        enabled = connected,
                        modifier = Modifier.fillMaxWidth().height(56.dp),
                        colors = ButtonDefaults.buttonColors(
                            containerColor = Lime,
                            contentColor = Color(0xFF102000),
                            disabledContainerColor = SurfaceHigh,
                            disabledContentColor = TextMuted,
                        ),
                    ) {
                        Icon(Icons.Default.PlayArrow, contentDescription = null, modifier = Modifier.size(24.dp))
                        Spacer(Modifier.width(8.dp))
                        Text("Entra nel visore", style = MaterialTheme.typography.titleMedium)
                    }
                    if (!connected) {
                        Text(
                            "Collega prima il visore al server PC: senza connessione non arriva il flusso video.",
                            style = MaterialTheme.typography.bodySmall,
                            color = Warning,
                        )
                        TextButton(onClick = onGoToConnection, contentPadding = androidx.compose.foundation.layout.PaddingValues(0.dp)) {
                            Text("Vai a Connessione →", color = Cyan)
                        }
                    }
                }
            }

            SectionCard(title = "Grandezza e distanza schermi SBS") {
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        "Scala degli schermi",
                        style = MaterialTheme.typography.bodyMedium,
                        color = TextPrimary,
                        modifier = Modifier.weight(1f),
                    )
                    Text(
                        text = "${viewerSettings.sbsPercent}%",
                        style = MaterialTheme.typography.titleMedium,
                        color = Cyan,
                        fontWeight = FontWeight.SemiBold,
                    )
                }
                Slider(
                    value = viewerSettings.sbsScale.toFloat(),
                    onValueChange = { viewModel.setSbsScale(it.toDouble()) },
                    valueRange = ViewerSettings.MIN_SBS_SCALE.toFloat()..ViewerSettings.MAX_SBS_SCALE.toFloat(),
                    steps = ViewerSettings.MAX_SBS_PERCENT - ViewerSettings.MIN_SBS_PERCENT - 1,
                    colors = SliderDefaults.colors(
                        thumbColor = Cyan,
                        activeTrackColor = Cyan,
                        inactiveTrackColor = SurfaceHigh,
                        activeTickColor = Color.Transparent,
                        inactiveTickColor = Color.Transparent,
                    ),
                )
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text("50%", style = MaterialTheme.typography.labelSmall, color = TextMuted)
                    Spacer(Modifier.weight(1f))
                    Text("100%", style = MaterialTheme.typography.labelSmall, color = TextMuted)
                    Spacer(Modifier.weight(1f))
                    Text("200%", style = MaterialTheme.typography.labelSmall, color = TextMuted)
                }
                Text(
                    "Sotto il 100% riduce proporzionalmente i due schermi stereo, che restano centrati in " +
                        "ciascuna metà; sopra il 100% ingrandisce l'immagine e la ritaglia al centro (fino a " +
                        "200%, zoom 2×) per riempire completamente i due lati del display SBS. Si regola anche " +
                        "dall'HUD nel visore con − e + (passi del 5%).",
                    style = MaterialTheme.typography.bodySmall,
                    color = TextMuted,
                )
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        "Condivisa con la dashboard PC",
                        style = MaterialTheme.typography.bodySmall,
                        color = TextMuted,
                        modifier = Modifier.weight(1f),
                    )
                    val isDefault = viewerSettings.sbsPercent == ViewerSettings.DEFAULT_SBS_PERCENT
                    TextButton(
                        onClick = { viewModel.resetSbsScale() },
                        enabled = !isDefault,
                        contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 8.dp),
                    ) {
                        Text("Ripristina 100%", color = if (isDefault) TextMuted else Cyan)
                    }
                }

                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        "Distanza tra gli schermi",
                        style = MaterialTheme.typography.bodyMedium,
                        color = TextPrimary,
                        modifier = Modifier.weight(1f),
                    )
                    Text(
                        text = viewerSettings.sbsDistanceLabel,
                        style = MaterialTheme.typography.titleMedium,
                        color = Cyan,
                        fontWeight = FontWeight.SemiBold,
                    )
                }
                Slider(
                    value = viewerSettings.sbsDistance.toFloat(),
                    onValueChange = { viewModel.setSbsDistance(it.toDouble()) },
                    valueRange = ViewerSettings.MIN_SBS_DISTANCE.toFloat()..ViewerSettings.MAX_SBS_DISTANCE.toFloat(),
                    steps = 49,
                    colors = SliderDefaults.colors(
                        thumbColor = Cyan,
                        activeTrackColor = Cyan,
                        inactiveTrackColor = SurfaceHigh,
                        activeTickColor = Color.Transparent,
                        inactiveTickColor = Color.Transparent,
                    ),
                )
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        "−25% (più vicini)",
                        style = MaterialTheme.typography.labelSmall,
                        color = TextMuted,
                        modifier = Modifier.weight(1f),
                    )
                    Text("0%", style = MaterialTheme.typography.labelSmall, color = TextMuted)
                    Spacer(Modifier.weight(1f))
                    Text("+25% (più lontani)", style = MaterialTheme.typography.labelSmall, color = TextMuted)
                }
                Text(
                    "Allontana o avvicina i due schermi in modo simmetrico rispetto al divisore centrale " +
                        "(valori positivi = più spazio al centro, negativi = schermi più vicini). " +
                        "Oltre i bordi della propria metà l'immagine viene ritagliata; si regola anche dall'HUD " +
                        "con i controlli DIST (passi del 5%).",
                    style = MaterialTheme.typography.bodySmall,
                    color = TextMuted,
                )
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        "Condivisa con la dashboard PC",
                        style = MaterialTheme.typography.bodySmall,
                        color = TextMuted,
                        modifier = Modifier.weight(1f),
                    )
                    val isDistanceDefault = viewerSettings.sbsDistancePercent == 0
                    TextButton(
                        onClick = { viewModel.resetSbsDistance() },
                        enabled = !isDistanceDefault,
                        contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 8.dp),
                    ) {
                        Text("Ripristina 0%", color = if (isDistanceDefault) TextMuted else Cyan)
                    }
                }
            }

            SectionCard(title = "Requisiti di sessione") {
                RequirementRow("Server PC connesso", connected, if (connected) "Collegato" else "Non collegato")
                RequirementRow(
                    label = "Stream schermo attivo",
                    ok = status?.streamingEnabled == true,
                    text = when {
                        status == null -> "In attesa di dati…"
                        status?.streamingEnabled != true -> "Disattivato sul server"
                        frameFps > 0.5 -> String.format(Locale.US, "%.0f fps in arrivo", frameFps)
                        (status?.frameWidth ?: 0) > 0 -> "${status?.frameWidth}×${status?.frameHeight} px, in attesa di frame"
                        else -> "Attivo"
                    },
                )
                RequirementRow(
                    label = "Hook tastiera sul PC",
                    ok = status?.keyboardHookActive == true,
                    text = if (status?.keyboardHookActive == true) "Attivo" else "Non attivo",
                )
                RequirementRow(
                    label = "Test dei binding sul PC",
                    ok = status != null && status?.paused != true,
                    text = when {
                        status == null -> "In attesa di dati…"
                        status?.paused == true -> "In pausa: i tasti tornano al PC e l'head tracking è sospeso"
                        else -> "Attivo"
                    },
                    warnOnly = status == null || status?.paused == true,
                )
                RequirementRow(
                    label = "Gamepad virtuale (ViGEmBus)",
                    ok = status?.gamepadAvailable == true,
                    text = when {
                        status == null -> "In attesa di dati…"
                        status?.gamepadAvailable == true -> status?.gamepadName ?: "Disponibile"
                        else -> "Non disponibile: il server è in modalità diagnostica"
                    },
                    warnOnly = status != null && status?.gamepadAvailable != true,
                )
            }

            SectionCard(title = "Stato live") {
                val activeLabels = snapshot.activeActions.mapNotNull { id -> ActionCatalog.byId(id)?.label }
                if (status?.paused == true) {
                    Text(
                        "Test dei binding in pausa: i tasti arrivano direttamente al PC. Riprendilo dalla scheda Connessione o con Ctrl+Alt+P sul PC.",
                        style = MaterialTheme.typography.bodySmall,
                        color = Warning,
                    )
                } else if (activeLabels.isEmpty()) {
                    Text("Nessuna azione attiva: premi un tasto bindato sulla tastiera del PC.", style = MaterialTheme.typography.bodySmall, color = TextMuted)
                } else {
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        activeLabels.forEach { label -> StatusPill(label, Lime) }
                    }
                }
                val pad = snapshot.gamepad
                InfoRow(
                    label = "Stick sinistro (WASD)",
                    value = String.format(Locale.US, "X %+.2f · Y %+.2f", pad.leftStickX, pad.leftStickY),
                    valueColor = Cyan,
                )
                InfoRow(
                    label = "Stick destro (sguardo)",
                    value = String.format(Locale.US, "X %+.2f · Y %+.2f", pad.rightStickX, pad.rightStickY),
                    valueColor = Cyan,
                )
            }

            SectionCard(title = "Come si usa") {
                BulletRow("1", "Inserisci il telefono nel visore Cardboard in orizzontale e premi «Entra nel visore».")
                BulletRow("2", "Ruota la testa lentamente: il movimento inclina lo stick destro analogico del gamepad virtuale (destra/sinistra = X, su/giù = Y).")
                BulletRow("3", "Usa la tastiera del PC: i tasti bindati diventano azioni e gamepad virtuale per il gioco.")
                BulletRow("4", "Se gli schermi risultano troppo grandi, tagliati o troppo distanti tra loro, regola grandezza (SBS) e distanza (DIST) con − / + nell'HUD o con gli slider nella scheda Visore.")
                BulletRow("5", "Tocca l'immagine fuori dalle scritte per nascondere l'HUD (come in un player video); tocca di nuovo per riportarlo.")
                BulletRow("6", "Premi «Esci» (o Indietro) per tornare qui; la connessione resta attiva.")
            }
        }
    }
}

@Composable
private fun RequirementRow(label: String, ok: Boolean, text: String, warnOnly: Boolean = false) {
    val color = when {
        ok -> Lime
        warnOnly -> Warning
        else -> Danger
    }
    Row(
        modifier = Modifier.fillMaxWidth(),
        verticalAlignment = Alignment.Top,
        horizontalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Box(Modifier.padding(top = 6.dp).size(8.dp).clip(CircleShape).background(color))
        Column(Modifier.weight(1f)) {
            Text(label, style = MaterialTheme.typography.bodyMedium, color = TextPrimary, fontWeight = FontWeight.Medium)
            Text(text, style = MaterialTheme.typography.bodySmall, color = TextMuted)
        }
    }
}

@Composable
private fun BulletRow(number: String, text: String) {
    Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.Top) {
        Box(
            modifier = Modifier.size(22.dp).clip(CircleShape).background(Cyan.copy(alpha = 0.15f)),
            contentAlignment = Alignment.Center,
        ) {
            Text(number, style = MaterialTheme.typography.labelMedium, color = Cyan)
        }
        Text(text, style = MaterialTheme.typography.bodyMedium, color = TextPrimary, modifier = Modifier.weight(1f))
    }
}
