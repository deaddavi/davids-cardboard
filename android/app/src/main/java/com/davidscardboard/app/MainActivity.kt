package com.davidscardboard.app

import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.lifecycle.viewmodel.compose.viewModel
import com.davidscardboard.app.net.ConnectionState
import com.davidscardboard.app.ui.CardboardRoot
import com.davidscardboard.app.ui.theme.CardboardTheme

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        handleAutomationIntent(intent)
        enableEdgeToEdge()
        setContent {
            CardboardTheme {
                val viewModel: CardboardViewModel = viewModel()
                CardboardRoot(viewModel = viewModel)
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handleAutomationIntent(intent)
    }

    /**
     * Avvio automatico per test/debug da adb (senza injection di tocchi, utile su MIUI):
     * `adb shell am start -n com.davidscardboard.app/.MainActivity --es host 192.168.1.20 --ei port 8765 --ez open_headset true`
     * Senza extra non fa nulla e l'app parte normalmente.
     */
    private fun handleAutomationIntent(intent: Intent?) {
        intent ?: return
        val repository = (application as CardboardApp).repository
        val host = intent.getStringExtra(EXTRA_HOST)?.trim().orEmpty()
        val port = intent.getIntExtra(EXTRA_PORT, repository.savedPort)
        val openHeadset = intent.getBooleanExtra(EXTRA_OPEN_HEADSET, false)

        if (host.isNotEmpty()) {
            repository.connect(host, port)
        }

        if (openHeadset) {
            val targetHost = host.ifEmpty { repository.savedHost }
            if (targetHost.isNotEmpty()) {
                if (host.isEmpty() && repository.connection.value !is ConnectionState.Connected) {
                    repository.connect(targetHost, port)
                }
                startActivity(Intent(this, HeadsetActivity::class.java))
            }
        }
    }

    private companion object {
        const val EXTRA_HOST = "host"
        const val EXTRA_PORT = "port"
        const val EXTRA_OPEN_HEADSET = "open_headset"
    }
}
