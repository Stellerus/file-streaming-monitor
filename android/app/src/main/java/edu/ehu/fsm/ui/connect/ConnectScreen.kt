package edu.ehu.fsm.ui.connect

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.error
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import edu.ehu.fsm.ui.components.AppTopBar

@Composable
fun ConnectScreen(viewModel: ConnectViewModel, onConnected: () -> Unit, onBack: (() -> Unit)?) {
    val state by viewModel.state.collectAsStateWithLifecycle()

    LaunchedEffect(state.connected) {
        if (state.connected) {
            viewModel.onConnectedHandled()
            onConnected()
        }
    }

    ConnectContent(
        state = state,
        onAddressChange = viewModel::onAddressChange,
        onShareClientIdChange = viewModel::onShareClientIdChange,
        onConnect = viewModel::onConnect,
        onBack = onBack,
    )
}

/** Stateless form, used directly by the UI tests. */
@Composable
fun ConnectContent(
    state: ConnectUiState,
    onAddressChange: (String) -> Unit,
    onShareClientIdChange: (Boolean) -> Unit,
    onConnect: () -> Unit,
    onBack: (() -> Unit)? = null,
) {
    Scaffold(topBar = { AppTopBar("Connect to server", onBack = onBack) }) { padding ->
        Column(
            modifier = Modifier
                .padding(padding)
                .fillMaxSize()
                .verticalScroll(rememberScrollState())
                .padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp),
        ) {
            Text(
                "Enter the address of the File Streaming server, for example 192.168.1.20:8080. " +
                    "On the Android emulator the computer is 10.0.2.2.",
                style = MaterialTheme.typography.bodyMedium,
            )

            OutlinedTextField(
                value = state.address,
                onValueChange = onAddressChange,
                label = { Text("Server address") },
                placeholder = { Text("192.168.1.20:8080") },
                singleLine = true,
                isError = state.addressError != null,
                supportingText = { state.addressError?.let { Text(it) } },
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri, imeAction = ImeAction.Done),
                keyboardActions = KeyboardActions(onDone = { onConnect() }),
                enabled = !state.isChecking,
                modifier = Modifier
                    .fillMaxWidth()
                    .testTag("address")
                    .semantics { state.addressError?.let { error(it) } },
            )

            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .fillMaxWidth()
                    .toggleable(
                        value = state.shareClientId,
                        onValueChange = onShareClientIdChange,
                        role = Role.Checkbox,
                        enabled = !state.isChecking,
                    )
                    .testTag("consent"),
            ) {
                Checkbox(checked = state.shareClientId, onCheckedChange = null)
                Spacer(Modifier.width(8.dp))
                Text(
                    "Send an anonymous device ID with my transfers so the administrator can group them " +
                        "in statistics. Optional; can be changed at any time.",
                    style = MaterialTheme.typography.bodyMedium,
                )
            }

            state.connectionError?.let { error ->
                Text(
                    error.message,
                    color = MaterialTheme.colorScheme.error,
                    modifier = Modifier
                        .testTag("connectionError")
                        .semantics { liveRegion = LiveRegionMode.Assertive },
                )
            }

            Button(
                onClick = onConnect,
                enabled = !state.isChecking,
                modifier = Modifier
                    .fillMaxWidth()
                    .testTag("connect"),
            ) {
                if (state.isChecking) {
                    CircularProgressIndicator(strokeWidth = 2.dp, modifier = Modifier.size(18.dp))
                    Spacer(Modifier.width(8.dp))
                    Text("Checking connection…")
                } else {
                    Text("Connect")
                }
            }
        }
    }
}
