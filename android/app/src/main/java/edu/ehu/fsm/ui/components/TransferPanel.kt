package edu.ehu.fsm.ui.components

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.Button
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import edu.ehu.fsm.domain.Format
import edu.ehu.fsm.domain.TransferState
import edu.ehu.fsm.ui.theme.StatusColors

/**
 * Transfer status and controls (US-2.1, US-2.4, US-2.5, US-3.1–3.3): progress as percent and bytes,
 * current speed, remaining time, errors, and the buttons that make sense in each state.
 */
@Composable
fun TransferPanel(
    state: TransferState,
    fileSize: Long,
    onDownload: () -> Unit,
    onPause: () -> Unit,
    onResume: () -> Unit,
    onCancel: () -> Unit,
    modifier: Modifier = Modifier,
) {
    Column(modifier.testTag("transfer"), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        when (state) {
            TransferState.Idle -> Button(onClick = onDownload, modifier = Modifier.fillMaxWidth()) {
                Text("Download (${Format.bytes(fileSize)})")
            }

            is TransferState.Running -> {
                Progress(state.downloaded, state.total ?: fileSize)
                Text(
                    "Speed ${Format.speed(state.bytesPerSecond)} · ${Format.duration(state.etaSeconds)} left",
                    style = MaterialTheme.typography.bodyMedium,
                )
                Buttons(primary = "Pause" to onPause, secondary = "Cancel" to onCancel)
            }

            is TransferState.Reconnecting -> {
                Progress(state.downloaded, state.total ?: fileSize)
                Text(
                    "Connection lost. Retrying in ${state.retryInSeconds} s " +
                        "(attempt ${state.attempt} of ${state.maxAttempts}). Downloaded data is kept.",
                    color = StatusColors.warning,
                    modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite },
                )
                Buttons(primary = "Pause" to onPause, secondary = "Cancel" to onCancel)
            }

            is TransferState.Paused -> {
                Progress(state.downloaded, state.total ?: fileSize)
                Text("Paused. Downloaded data is kept.")
                Buttons(primary = "Resume" to onResume, secondary = "Cancel" to onCancel)
            }

            is TransferState.Failed -> {
                Progress(state.downloaded, state.total ?: fileSize)
                Text(
                    state.error.message,
                    color = MaterialTheme.colorScheme.error,
                    modifier = Modifier.semantics { liveRegion = LiveRegionMode.Assertive },
                )
                Buttons(primary = "Try again" to onResume, secondary = "Cancel" to onCancel)
            }

            is TransferState.Completed -> Text(
                "Downloaded · ${Format.bytes(state.total)} · saved in the app's Downloads folder",
                color = StatusColors.success,
                modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite },
            )
        }
    }
}

@Composable
private fun Progress(done: Long, total: Long) {
    val percent = Format.percent(done, total) ?: 0
    val summary = "$percent % · ${Format.bytes(done)} of ${Format.bytes(total)}"
    LinearProgressIndicator(
        progress = { percent / 100f },
        modifier = Modifier
            .fillMaxWidth()
            .semantics { contentDescription = "Download progress $summary" },
    )
    Text(summary, style = MaterialTheme.typography.titleMedium)
}

@Composable
private fun Buttons(primary: Pair<String, () -> Unit>, secondary: Pair<String, () -> Unit>) {
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp), modifier = Modifier.fillMaxWidth()) {
        Button(onClick = primary.second, modifier = Modifier.weight(1f)) { Text(primary.first) }
        OutlinedButton(onClick = secondary.second, modifier = Modifier.weight(1f)) { Text(secondary.first) }
    }
}
