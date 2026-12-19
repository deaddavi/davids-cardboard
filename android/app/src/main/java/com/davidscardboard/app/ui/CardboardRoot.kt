package com.davidscardboard.app.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Build
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.NavigationBarItemDefaults
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Snackbar
import androidx.compose.material3.SnackbarDuration
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.unit.dp
import com.davidscardboard.app.CardboardViewModel
import com.davidscardboard.app.ui.theme.Cyan
import com.davidscardboard.app.ui.theme.Danger
import com.davidscardboard.app.ui.theme.Lime
import com.davidscardboard.app.ui.theme.TextMuted
import com.davidscardboard.app.ui.theme.TextPrimary

private data class AppTab(val label: String, val icon: ImageVector)

private val tabs = listOf(
    AppTab("Visore", Icons.Default.PlayArrow),
    AppTab("Binding", Icons.Default.Build),
    AppTab("Connessione", Icons.Default.Settings),
)

@Composable
fun CardboardRoot(viewModel: CardboardViewModel) {
    val snackbarHostState = remember { SnackbarHostState() }
    var selectedTab by rememberSaveable { mutableStateOf(0) }
    var snackbarKind by remember { mutableStateOf(CardboardViewModel.MessageKind.INFO) }

    LaunchedEffect(viewModel) {
        viewModel.messages.collect { message ->
            snackbarKind = message.kind
            snackbarHostState.currentSnackbarData?.dismiss()
            snackbarHostState.showSnackbar(message = message.text, duration = SnackbarDuration.Short)
        }
    }

    val snackbarAccent = when (snackbarKind) {
        CardboardViewModel.MessageKind.SUCCESS -> Lime
        CardboardViewModel.MessageKind.ERROR -> Danger
        CardboardViewModel.MessageKind.INFO -> Cyan
    }

    Scaffold(
        modifier = Modifier.fillMaxSize(),
        containerColor = MaterialTheme.colorScheme.background,
        snackbarHost = {
            SnackbarHost(snackbarHostState) { data ->
                Surface(
                    shape = RoundedCornerShape(14.dp),
                    color = MaterialTheme.colorScheme.surfaceContainerHigh,
                    contentColor = TextPrimary,
                    border = BorderStroke(1.dp, snackbarAccent.copy(alpha = 0.55f)),
                ) {
                    Snackbar(
                        snackbarData = data,
                        containerColor = Color.Transparent,
                        contentColor = TextPrimary,
                    )
                }
            }
        },
        bottomBar = {
            NavigationBar(
                containerColor = MaterialTheme.colorScheme.surfaceContainerLow,
                tonalElevation = 0.dp,
            ) {
                tabs.forEachIndexed { index, tab ->
                    NavigationBarItem(
                        selected = selectedTab == index,
                        onClick = { selectedTab = index },
                        icon = { Icon(tab.icon, contentDescription = tab.label) },
                        label = { Text(tab.label) },
                        colors = NavigationBarItemDefaults.colors(
                            selectedIconColor = Color(0xFF00202B),
                            selectedTextColor = Cyan,
                            indicatorColor = Cyan,
                            unselectedIconColor = TextMuted,
                            unselectedTextColor = TextMuted,
                        ),
                    )
                }
            }
        },
    ) { padding ->
        Box(Modifier.fillMaxSize().padding(padding)) {
            when (selectedTab) {
                0 -> HeadsetScreen(
                    viewModel = viewModel,
                    onGoToConnection = { selectedTab = 2 },
                    modifier = Modifier.fillMaxSize(),
                )
                1 -> BindingsScreen(viewModel = viewModel, modifier = Modifier.fillMaxSize())
                else -> ConnectionScreen(viewModel = viewModel, modifier = Modifier.fillMaxSize())
            }
        }
    }
}
