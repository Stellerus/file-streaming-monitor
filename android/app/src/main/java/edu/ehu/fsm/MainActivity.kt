package edu.ehu.fsm

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Surface
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import edu.ehu.fsm.ui.components.LoadingView
import edu.ehu.fsm.ui.navigation.AppNavHost
import edu.ehu.fsm.ui.theme.FileStreamingTheme
import kotlinx.coroutines.flow.first

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        val container = (application as FileStreamingApp).container
        setContent {
            FileStreamingTheme {
                Surface(Modifier.fillMaxSize()) {
                    AppRoot(container)
                }
            }
        }
    }
}

/** Loads the saved settings, picks the first screen and shows global errors (ErrorBus) as snackbars. */
@Composable
fun AppRoot(container: AppContainer) {
    var startWithConnect by remember { mutableStateOf<Boolean?>(null) }
    val snackbar = remember { SnackbarHostState() }

    LaunchedEffect(Unit) {
        val settings = container.settingsStore.settings.first()
        container.applySettings(settings)
        startWithConnect = settings.serverUrl == null
    }

    LaunchedEffect(Unit) {
        container.errorBus.errors.collect { error -> snackbar.showSnackbar(error.message) }
    }

    Box(Modifier.fillMaxSize()) {
        when (val start = startWithConnect) {
            null -> LoadingView("Starting…")
            else -> AppNavHost(container, startWithConnect = start)
        }
        SnackbarHost(
            hostState = snackbar,
            modifier = Modifier
                .align(Alignment.BottomCenter)
                .navigationBarsPadding(),
        )
    }
}
