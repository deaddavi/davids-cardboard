package com.davidscardboard.app.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.focusable
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Close
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Slider
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.onPreviewKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.DialogProperties
import com.davidscardboard.app.CardboardViewModel
import com.davidscardboard.app.core.ActionCatalog
import com.davidscardboard.app.core.ActionDefinition
import com.davidscardboard.app.core.BindingEditor
import com.davidscardboard.app.core.GameAction
import com.davidscardboard.app.core.KeyCatalog
import com.davidscardboard.app.core.ProfileSettings
import com.davidscardboard.app.net.ConnectionState
import com.davidscardboard.app.ui.theme.Cyan
import com.davidscardboard.app.ui.theme.Danger
import com.davidscardboard.app.ui.theme.Lime
import com.davidscardboard.app.ui.theme.Outline
import com.davidscardboard.app.ui.theme.SurfaceHigh
import com.davidscardboard.app.ui.theme.TextMuted
import com.davidscardboard.app.ui.theme.TextPrimary
import com.davidscardboard.app.ui.theme.Warning
import kotlinx.coroutines.delay
import java.util.Locale
import kotlin.math.roundToInt

@Composable
fun BindingsScreen(viewModel: CardboardViewModel, modifier: Modifier = Modifier) {
    val profile by viewModel.profile.collectAsState()
    val connection by viewModel.connection.collectAsState()
    val snapshot by viewModel.snapshot.collectAsState()
    val busy by viewModel.busy.collectAsState()
    val connected = connection is ConnectionState.Connected
    val editable = connected && !busy
    var pickerAction by remember { mutableStateOf<GameAction?>(null) }
    var confirmReset by remember { mutableStateOf(false) }

    val ownerOf: Map<String, String> = remember(profile) {
        buildMap {
            for (def in ActionCatalog.all) {
                for (token in profile.keysFor(def.action)) put(token, def.label)
            }
        }
    }

    Box(modifier.fillMaxSize(), contentAlignment = Alignment.TopCenter) {
        LazyColumn(
            modifier = Modifier.widthIn(max = 720.dp).fillMaxSize(),
            contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            item {
                ScreenHeader(
                    title = "Binding",
                    subtitle = "Associa i tasti fisici e i pulsanti del mouse del PC alle azioni di gioco: il server li traduce in un gamepad Xbox 360 virtuale.",
                )
            }
            if (!connected) {
                item {
                    NoticeCard(
                        "Connessione al server assente: i binding sono in sola lettura finché non ti colleghi dalla scheda Connessione.",
                        Warning,
                    )
                }
            }
            if (busy) {
                item {
                    LinearProgressIndicator(
                        modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(50)),
                        color = Cyan,
                        trackColor = Cyan.copy(alpha = 0.15f),
                    )
                }
            }
            items(ActionCatalog.groups, key = { it.first }) { (title, definitions) ->
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(
                        text = title,
                        style = MaterialTheme.typography.labelLarge,
                        color = Cyan,
                        fontWeight = FontWeight.SemiBold,
                        modifier = Modifier.padding(top = 6.dp, start = 4.dp),
                    )
                    definitions.forEach { def ->
                        key(def.action.name) {
                            ActionCard(
                                definition = def,
                                keys = profile.keysFor(def.action),
                                active = def.action.name in snapshot.activeActions,
                                editable = editable,
                                onRemove = { token -> viewModel.removeKey(def.action, token) },
                                onAdd = { pickerAction = def.action },
                            )
                        }
                    }
                }
            }
            item {
                SettingsCard(viewModel, profile.settings, editable)
            }
            item {
                OutlinedButton(
                    onClick = { confirmReset = true },
                    enabled = editable,
                    modifier = Modifier.fillMaxWidth().height(50.dp),
                    colors = ButtonDefaults.outlinedButtonColors(contentColor = Danger),
                    border = BorderStroke(1.dp, if (editable) Danger.copy(alpha = 0.6f) else Outline),
                ) {
                    Text("Ripristina «WASD Classico»")
                }
            }
            item {
                Text(
                    "Un tasto o un pulsante del mouse può appartenere a una sola azione (massimo ${BindingEditor.MAX_KEYS_PER_ACTION} input per azione): " +
                        "se lo assegni altrove viene spostato. Le modifiche vengono salvate sul server e sincronizzate con la dashboard.",
                    style = MaterialTheme.typography.bodySmall,
                    color = TextMuted,
                    modifier = Modifier.padding(horizontal = 4.dp),
                )
            }
        }
    }

    val action = pickerAction
    if (action != null) {
        val definition = ActionCatalog.get(action)
        KeyPickerDialog(
            definition = definition,
            existingKeys = profile.keysFor(action),
            ownerOf = { token -> ownerOf[token]?.takeIf { it != definition.label } },
            onDismiss = { pickerAction = null },
            onPick = { token ->
                pickerAction = null
                viewModel.assignKey(action, token)
            },
        )
    }

    if (confirmReset) {
        AlertDialog(
            onDismissRequest = { confirmReset = false },
            containerColor = MaterialTheme.colorScheme.surfaceContainerHigh,
            title = { Text("Ripristinare il profilo?") },
            text = { Text("Tutti i binding e le impostazioni torneranno al profilo predefinito «WASD Classico».") },
            confirmButton = {
                TextButton(
                    onClick = {
                        confirmReset = false
                        viewModel.resetProfile()
                    },
                    colors = ButtonDefaults.textButtonColors(contentColor = Danger),
                ) { Text("Ripristina") }
            },
            dismissButton = {
                TextButton(onClick = { confirmReset = false }) { Text("Annulla") }
            },
        )
    }
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun ActionCard(
    definition: ActionDefinition,
    keys: List<String>,
    active: Boolean,
    editable: Boolean,
    onRemove: (String) -> Unit,
    onAdd: () -> Unit,
) {
    Surface(
        modifier = Modifier.fillMaxWidth(),
        shape = RoundedCornerShape(16.dp),
        color = if (active) Cyan.copy(alpha = 0.10f) else MaterialTheme.colorScheme.surfaceContainer,
        border = BorderStroke(1.dp, if (active) Lime.copy(alpha = 0.7f) else MaterialTheme.colorScheme.outlineVariant),
    ) {
        Column(Modifier.fillMaxWidth().padding(12.dp), verticalArrangement = Arrangement.spacedBy(9.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Column(Modifier.weight(1f)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Text(definition.label, style = MaterialTheme.typography.titleMedium, color = TextPrimary)
                        if (active) {
                            Spacer(Modifier.width(8.dp))
                            StatusPill("attivo", Lime)
                        }
                    }
                }
                Text(
                    text = definition.gamepadTarget,
                    style = MaterialTheme.typography.labelMedium,
                    color = Cyan,
                    modifier = Modifier
                        .clip(RoundedCornerShape(8.dp))
                        .background(Cyan.copy(alpha = 0.12f))
                        .padding(horizontal = 8.dp, vertical = 4.dp),
                )
            }
            FlowRow(
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                keys.forEach { token ->
                    KeyChip(
                        token = token,
                        removable = editable,
                        onRemove = { onRemove(token) },
                    )
                }
                if (keys.isEmpty() && !editable) {
                    Text("Nessun tasto", style = MaterialTheme.typography.bodySmall, color = TextMuted)
                }
                if (editable && keys.size < BindingEditor.MAX_KEYS_PER_ACTION) {
                    AddKeyChip(onClick = onAdd)
                }
            }
        }
    }
}

@Composable
private fun KeyChip(token: String, removable: Boolean, onRemove: () -> Unit) {
    Surface(
        shape = RoundedCornerShape(10.dp),
        color = MaterialTheme.colorScheme.surfaceContainerHigh,
        border = BorderStroke(1.dp, Outline),
    ) {
        Row(
            modifier = Modifier
                .height(36.dp)
                .padding(start = 11.dp, end = if (removable) 4.dp else 11.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text(KeyCatalog.label(token), style = MaterialTheme.typography.labelLarge, color = TextPrimary)
            if (removable) {
                Spacer(Modifier.width(2.dp))
                Box(
                    modifier = Modifier
                        .size(28.dp)
                        .clip(CircleShape)
                        .clickable(onClick = onRemove),
                    contentAlignment = Alignment.Center,
                ) {
                    Icon(
                        imageVector = Icons.Default.Close,
                        contentDescription = "Rimuovi ${KeyCatalog.label(token)}",
                        tint = TextMuted,
                        modifier = Modifier.size(15.dp),
                    )
                }
            }
        }
    }
}

@Composable
private fun AddKeyChip(onClick: () -> Unit) {
    Row(
        modifier = Modifier
            .height(36.dp)
            .clip(RoundedCornerShape(10.dp))
            .border(1.dp, Cyan.copy(alpha = 0.5f), RoundedCornerShape(10.dp))
            .clickable(onClick = onClick)
            .padding(horizontal = 11.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(4.dp),
    ) {
        Icon(Icons.Default.Add, contentDescription = null, tint = Cyan, modifier = Modifier.size(16.dp))
        Text("Tasto", style = MaterialTheme.typography.labelLarge, color = Cyan)
    }
}

@Composable
private fun SettingsCard(viewModel: CardboardViewModel, settings: ProfileSettings, editable: Boolean) {
    var sliderValue by remember(settings.lookSensitivity) { mutableStateOf(settings.lookSensitivity.toFloat()) }
    SectionCard(title = "Impostazioni di gioco") {
        Column {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Text(
                    "Sensibilità visuale (stick destro)",
                    style = MaterialTheme.typography.bodyMedium,
                    color = TextPrimary,
                    modifier = Modifier.weight(1f),
                )
                Text(
                    String.format(Locale.US, "%.2f×", sliderValue),
                    style = MaterialTheme.typography.labelLarge,
                    color = Cyan,
                )
            }
            Slider(
                value = sliderValue,
                onValueChange = { sliderValue = it },
                valueRange = 0.1f..3.0f,
                enabled = editable,
                onValueChangeFinished = {
                    val rounded = (sliderValue.coerceIn(0.1f, 3.0f) * 100f).roundToInt() / 100.0
                    viewModel.setLookSensitivity(rounded)
                },
            )
            Text(
                "Velocità dello stick destro per le azioni di sguardo (0.10× – 3.00×).",
                style = MaterialTheme.typography.bodySmall,
                color = TextMuted,
            )
        }
        HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
        SettingSwitchRow(
            title = "Inverti asse Y",
            description = "Inverte su/giù per le azioni di sguardo (stick destro).",
            checked = settings.invertY,
            enabled = editable,
            onChange = { viewModel.setInvertY(it) },
        )
        HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
        SettingSwitchRow(
            title = "Sopprimi tasti bindati",
            description = "Il PC blocca tasti e click del mouse bindati così non arrivano alle altre app. La modalità ascolto dell'editor web li lascia passare per 15 secondi.",
            checked = settings.suppressBoundKeys,
            enabled = editable,
            onChange = { viewModel.setSuppressBoundKeys(it) },
        )
        HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
        InfoRow(
            label = "Zona morta stick",
            value = String.format(Locale.US, "%.2f", settings.deadzone),
            valueColor = Cyan,
            supporting = "Valore fisso del profilo corrente.",
        )
    }
}

@Composable
private fun SettingSwitchRow(
    title: String,
    description: String,
    checked: Boolean,
    enabled: Boolean,
    onChange: (Boolean) -> Unit,
) {
    Row(
        modifier = Modifier.fillMaxWidth(),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Column(Modifier.weight(1f)) {
            Text(title, style = MaterialTheme.typography.bodyMedium, color = TextPrimary, fontWeight = FontWeight.Medium)
            Spacer(Modifier.height(2.dp))
            Text(description, style = MaterialTheme.typography.bodySmall, color = TextMuted)
        }
        Switch(
            checked = checked,
            onCheckedChange = onChange,
            enabled = enabled,
            colors = SwitchDefaults.colors(
                checkedThumbColor = Color(0xFF06202A),
                checkedTrackColor = Cyan,
                uncheckedThumbColor = TextMuted,
                uncheckedTrackColor = SurfaceHigh,
                uncheckedBorderColor = Outline,
            ),
        )
    }
}

@OptIn(ExperimentalLayoutApi::class, ExperimentalMaterial3Api::class)
@Composable
private fun KeyPickerDialog(
    definition: ActionDefinition,
    existingKeys: List<String>,
    ownerOf: (String) -> String?,
    onDismiss: () -> Unit,
    onPick: (String) -> Unit,
) {
    var selected by remember { mutableStateOf<String?>(null) }
    var hardwareMessage by remember { mutableStateOf("Premi un tasto sulla tastiera fisica collegata al telefono…") }
    val focusRequester = remember { FocusRequester() }
    val keyboard = LocalSoftwareKeyboardController.current

    LaunchedEffect(Unit) {
        keyboard?.hide()
        delay(150)
        runCatching { focusRequester.requestFocus() }
    }

    AlertDialog(
        onDismissRequest = onDismiss,
        properties = DialogProperties(usePlatformDefaultWidth = true),
        containerColor = MaterialTheme.colorScheme.surfaceContainerHigh,
        title = { Text("Tasto per «${definition.label}»") },
        text = {
            Column(
                modifier = Modifier.verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                Surface(
                    modifier = Modifier
                        .fillMaxWidth()
                        .height(76.dp)
                        .focusRequester(focusRequester)
                        .focusable()
                        .onPreviewKeyEvent { event ->
                            when (event.type) {
                                KeyEventType.KeyDown -> {
                                    if (event.nativeKeyEvent.repeatCount == 0) {
                                        val token = KeyCatalog.androidKeyCodeToToken(event.nativeKeyEvent.keyCode)
                                        if (token != null) {
                                            selected = token
                                            hardwareMessage = "Tasto rilevato: ${KeyCatalog.label(token)}"
                                        } else {
                                            hardwareMessage = "Tasto non supportato dal catalogo."
                                        }
                                    }
                                    true
                                }
                                KeyEventType.KeyUp -> true
                                else -> false
                            }
                        },
                    shape = RoundedCornerShape(16.dp),
                    color = MaterialTheme.colorScheme.surface,
                    border = BorderStroke(1.dp, if (selected != null) Lime else Cyan.copy(alpha = 0.45f)),
                ) {
                    Box(Modifier.fillMaxSize().padding(horizontal = 12.dp), contentAlignment = Alignment.Center) {
                        Column(horizontalAlignment = Alignment.CenterHorizontally) {
                            Text(
                                text = selected?.let { "Selezionato: ${KeyCatalog.label(it)}" } ?: "In ascolto…",
                                style = MaterialTheme.typography.titleMedium,
                                color = if (selected != null) Lime else TextPrimary,
                                textAlign = TextAlign.Center,
                            )
                            Spacer(Modifier.height(2.dp))
                            Text(
                                text = selected?.let { it } ?: hardwareMessage,
                                style = MaterialTheme.typography.bodySmall,
                                color = TextMuted,
                                textAlign = TextAlign.Center,
                            )
                        }
                    }
                }
                Text(
                    "Oppure scegli dalla griglia. «↺» indica un input già assegnato a un'altra azione: verrà spostato qui. " +
                        "I pulsanti e la rotellina del mouse si riferiscono al mouse del PC. Per catturare direttamente un tasto " +
                        "o un click del PC usa la dashboard sul PC («+ Tasto» → modalità ascolto).",
                    style = MaterialTheme.typography.bodySmall,
                    color = TextMuted,
                )
                Text(
                    "Mouse (PC)",
                    style = MaterialTheme.typography.labelLarge,
                    color = Cyan,
                    fontWeight = FontWeight.SemiBold,
                )
                PickerChips(
                    tokens = KeyCatalog.mouseKeys,
                    selected = selected,
                    existingKeys = existingKeys,
                    ownerOf = ownerOf,
                    onSelect = { selected = it },
                )
                Text(
                    "Tastiera",
                    style = MaterialTheme.typography.labelLarge,
                    color = Cyan,
                    fontWeight = FontWeight.SemiBold,
                )
                PickerChips(
                    tokens = KeyCatalog.quickKeys,
                    selected = selected,
                    existingKeys = existingKeys,
                    ownerOf = ownerOf,
                    onSelect = { selected = it },
                )
            }
        },
        confirmButton = {
            TextButton(
                onClick = { selected?.let(onPick) },
                enabled = selected != null,
            ) { Text("Assegna") }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) { Text("Annulla") }
        },
    )
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun PickerChips(
    tokens: List<String>,
    selected: String?,
    existingKeys: List<String>,
    ownerOf: (String) -> String?,
    onSelect: (String) -> Unit,
) {
    FlowRow(
        horizontalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        tokens.forEach { token ->
            val alreadyHere = token in existingKeys
            val owner = ownerOf(token)
            FilterChip(
                selected = selected == token,
                onClick = { onSelect(token) },
                enabled = !alreadyHere,
                label = {
                    Text(if (owner != null) "${KeyCatalog.label(token)} ↺" else KeyCatalog.label(token))
                },
            )
        }
    }
}
