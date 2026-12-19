package com.davidscardboard.app.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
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
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusDirection
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import com.davidscardboard.app.CardboardViewModel
import com.davidscardboard.app.net.ConnectionState
import com.davidscardboard.app.net.ServerStatus
import com.davidscardboard.app.ui.theme.Danger
import com.davidscardboard.app.ui.theme.Lime
import com.davidscardboard.app.ui.theme.TextMuted
import com.davidscardboard.app.ui.theme.TextPrimary
import com.davidscardboard.app.ui.theme.Warning
import java.util.Locale

@Composable
fun ConnectionScreen(viewModel: CardboardViewModel, modifier: Modifier = Modifier) {
    val connection by viewModel.connection.collectAsState()
    val status by viewModel.status.collectAsState()
    var host by rememberSaveable { mutableStateOf(viewModel.savedHost) }
    var port by rememberSaveable { mutableStateOf(viewModel.savedPort.toString()) }
    val keyboard = LocalSoftwareKeyboardController.current
    val focusManager = LocalFocusManager.current
    val connected = connection is ConnectionState.Connected
    val inProgress = connection is ConnectionState.Connecting || connection is ConnectionState.Reconnecting

    val connectAction = {
        focusManager.clearFocus()
        keyboard?.hide()
        viewModel.connect(host, port.trim().toIntOrNull() ?: -1)
    }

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
            ScreenHeader(
                title = "Connessione",
                subtitle = "Collega il visore al server David's Cardboard in esecuzione sul PC.",
            )
            ConnectionStateCard(connection)

            SectionCard(title = "Server PC") {
                OutlinedTextField(
                    value = host,
                    onValueChange = { host = it },
                    label = { Text("Indirizzo IP del PC") },
                    placeholder = { Text("es. 192.168.1.20") },
                    singleLine = true,
                    enabled = !inProgress,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, imeAction = ImeAction.Next),
                    keyboardActions = KeyboardActions(onNext = { focusManager.moveFocus(FocusDirection.Down) }),
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedTextField(
                    value = port,
                    onValueChange = { input -> port = input.filter { it.isDigit() }.take(5) },
                    label = { Text("Porta") },
                    singleLine = true,
                    enabled = !inProgress,
                    keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number, imeAction = ImeAction.Done),
                    keyboardActions = KeyboardActions(onDone = { connectAction() }),
                    modifier = Modifier.fillMaxWidth(),
                )

                when {
                    connected -> Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Button(
                            onClick = connectAction,
                            modifier = Modifier.weight(1f).height(50.dp),
                        ) { Text("Riconnetti") }
                        OutlinedButton(
                            onClick = { viewModel.disconnect() },
                            modifier = Modifier.weight(1f).height(50.dp),
                        ) { Text("Disconnetti") }
                    }
                    inProgress -> OutlinedButton(
                        onClick = { viewModel.disconnect() },
                        modifier = Modifier.fillMaxWidth().height(50.dp),
                    ) { Text("Annulla connessione") }
                    else -> Button(
                        onClick = connectAction,
                        modifier = Modifier.fillMaxWidth().height(50.dp),
                    ) {
                        Icon(Icons.Default.PlayArrow, contentDescription = null, modifier = Modifier.size(20.dp))
                        Spacer(Modifier.width(6.dp))
                        Text("Connetti al PC")
                    }
                }

                Text(
                    "Suggerimento: PC e visore devono stare sulla stessa rete Wi-Fi/LAN. " +
                        "L'indirizzo IP del PC si legge con «ipconfig» (es. 192.168.1.20).",
                    style = MaterialTheme.typography.bodySmall,
                    color = TextMuted,
                )
            }

            val currentStatus = status
            if (currentStatus != null) {
                ServerStatusCard(currentStatus)
                BindingPauseCard(paused = currentStatus.paused, onToggle = { viewModel.togglePause() })
            }
            if (currentStatus?.gamepadAvailable != true && connected) {
                ViGEmNotice()
            }
        }
    }
}

@Composable
private fun ConnectionStateCard(connection: ConnectionState) {
    val title: String
    val subtitle: String
    val color = when (connection) {
        ConnectionState.Disconnected -> {
            title = "Non connesso"
            subtitle = "Inserisci l'indirizzo del PC e premi «Connetti al PC»."
            TextMuted
        }
        ConnectionState.Connecting -> {
            title = "Connessione in corso…"
            subtitle = "Attendo la risposta del server PC."
            Warning
        }
        is ConnectionState.Connected -> {
            title = "Connesso a ${connection.host}:${connection.port}"
            subtitle = "Stream, stato e binding sono sincronizzati con il PC."
            Lime
        }
        is ConnectionState.Reconnecting -> {
            title = "Riconnessione in corso…"
            subtitle = connection.reason
            Warning
        }
        is ConnectionState.Error -> {
            title = "Connessione non riuscita"
            subtitle = connection.message
            Danger
        }
    }

    Surface(
        modifier = Modifier.fillMaxWidth(),
        shape = RoundedCornerShape(20.dp),
        color = color.copy(alpha = 0.10f),
        border = BorderStroke(1.dp, color.copy(alpha = 0.45f)),
    ) {
        Row(
            modifier = Modifier.padding(16.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            Box(Modifier.size(12.dp).clip(CircleShape).background(color))
            Column(Modifier.weight(1f)) {
                Text(title, style = MaterialTheme.typography.titleMedium, color = TextPrimary)
                Spacer(Modifier.height(2.dp))
                Text(subtitle, style = MaterialTheme.typography.bodySmall, color = TextMuted)
            }
        }
    }
}

@Composable
private fun ServerStatusCard(status: ServerStatus) {
    SectionCard(title = "Stato del server") {
        InfoRow("Versione", status.version.ifEmpty { "—" })
        InfoRow(
            label = "Hook tastiera",
            value = if (status.keyboardHookActive) "Attivo" else "Non attivo",
            valueColor = if (status.keyboardHookActive) Lime else Danger,
            supporting = status.keyboardHookError,
        )
        InfoRow(
            label = "Hook mouse",
            value = if (status.mouseHookActive) "Attivo" else "Non attivo",
            valueColor = if (status.mouseHookActive) Lime else Danger,
            supporting = status.mouseHookError,
        )
        InfoRow(
            label = "Gamepad virtuale",
            value = if (status.gamepadAvailable) "Disponibile" else "Non disponibile",
            valueColor = if (status.gamepadAvailable) Lime else Warning,
            supporting = if (status.gamepadAvailable) status.gamepadName else status.gamepadError,
        )
        InfoRow(
            label = "Stream schermo",
            value = if (status.streamingEnabled) "Attivo" else "Disattivo",
            valueColor = if (status.streamingEnabled) Lime else Danger,
            supporting = if (status.frameWidth > 0) {
                "${status.frameWidth}×${status.frameHeight} px · ${String.format(Locale.US, "%.0f", status.streamFps)} fps"
            } else {
                null
            },
        )
        InfoRow(
            label = "Head tracking → stick destro",
            value = if (status.headLookEnabled) "Attivo" else "Disattivo",
            valueColor = if (status.headLookEnabled) Lime else TextMuted,
            supporting = if (status.mouseLookEnabled) "Mouse look attivo" else null,
        )
        InfoRow(
            label = "Test dei binding",
            value = if (status.paused) "In pausa" else "Attivo",
            valueColor = if (status.paused) Warning else Lime,
        )
        InfoRow("Profilo attivo", status.profileName.ifEmpty { "—" })
    }
}

@Composable
private fun BindingPauseCard(paused: Boolean, onToggle: () -> Unit) {
    SectionCard(title = "Test dei binding diagnostico") {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            Column(Modifier.weight(1f)) {
                Text(
                    text = if (paused) "In pausa" else "Attivo",
                    style = MaterialTheme.typography.titleMedium,
                    color = if (paused) Warning else Lime,
                )
                Spacer(Modifier.height(2.dp))
                Text(
                    text = if (paused) {
                        "Tasti e pulsanti del mouse arrivano direttamente al PC, il gamepad virtuale resta neutro e l'head tracking è sospeso."
                    } else {
                        "I tasti e il mouse bindati diventano azioni e gamepad virtuale; l'head tracking inclina lo stick destro del visore. Metti in pausa per usare il PC normalmente."
                    },
                    style = MaterialTheme.typography.bodySmall,
                    color = TextMuted,
                )
            }
            OutlinedButton(onClick = onToggle) {
                Text(if (paused) "Riprendi" else "Pausa")
            }
        }
    }
}

@Composable
private fun ViGEmNotice() {
    SectionCard(title = "Gamepad virtuale") {
        Text(
            "Il driver ViGEmBus non è disponibile sul PC: il server funziona in modalità diagnostica " +
                "(dashboard, streaming e binding restano attivi, ma nessun gioco riceverà un gamepad).",
            style = MaterialTheme.typography.bodyMedium,
            color = TextPrimary,
        )
        Text(
            "Per attivarlo: installa ViGEmBus da github.com/nefarius/ViGEmBus/releases, " +
                "riavvia il PC se richiesto e poi riavvia il server.",
            style = MaterialTheme.typography.bodySmall,
            color = TextMuted,
            fontWeight = FontWeight.Normal,
        )
    }
}
