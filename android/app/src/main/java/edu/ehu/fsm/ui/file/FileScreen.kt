package edu.ehu.fsm.ui.file

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import edu.ehu.fsm.domain.Format
import edu.ehu.fsm.ui.components.AppTopBar
import edu.ehu.fsm.ui.components.ConfirmDialog
import edu.ehu.fsm.ui.components.ErrorView
import edu.ehu.fsm.ui.components.LoadingView
import edu.ehu.fsm.ui.components.TransferPanel
import edu.ehu.fsm.ui.components.typeLabel

@Composable
fun FileScreen(name: String, viewModel: FileViewModel, onPlay: () -> Unit, onBack: () -> Unit) {
    val state by viewModel.state.collectAsStateWithLifecycle()

    Scaffold(topBar = { AppTopBar(name, onBack = onBack) }) { padding ->
        val file = state.file
        val error = state.error
        when {
            state.isLoading && file == null -> LoadingView("Loading file details…", Modifier.padding(padding))

            error != null && file == null -> ErrorView(error, onRetry = viewModel::load, modifier = Modifier.padding(padding))

            file != null -> Column(
                modifier = Modifier
                    .padding(padding)
                    .fillMaxSize()
                    .verticalScroll(rememberScrollState())
                    .padding(16.dp),
                verticalArrangement = Arrangement.spacedBy(16.dp),
            ) {
                Text("${typeLabel(file.contentType)} · ${Format.bytes(file.sizeBytes)}", style = MaterialTheme.typography.titleMedium)
                Text("Type: ${file.contentType}", style = MaterialTheme.typography.bodyMedium)
                Text("Modified: ${file.modifiedAt.replace('T', ' ').take(16)} UTC", style = MaterialTheme.typography.bodyMedium)

                if (file.isVideo) {
                    // US-2.2: play directly from the server, without downloading the whole file first.
                    FilledTonalButton(onClick = onPlay, modifier = Modifier.fillMaxWidth()) {
                        Icon(Icons.Default.PlayArrow, contentDescription = null)
                        Text("Play now (streaming)")
                    }
                }

                HorizontalDivider()

                TransferPanel(
                    state = state.transfer,
                    fileSize = file.sizeBytes,
                    onDownload = viewModel::download,
                    onPause = viewModel::pause,
                    onResume = viewModel::resume,
                    onCancel = viewModel::requestCancel,
                )

                state.supportCode?.let { code ->
                    SelectionContainer {
                        Text(
                            "Support code: $code",
                            style = MaterialTheme.typography.bodyMedium,
                            modifier = Modifier.testTag("supportCode"),
                        )
                    }
                }
            }
        }
    }

    if (state.confirmCancel) {
        ConfirmDialog(
            title = "Cancel the download?",
            text = "The part already downloaded will be deleted.",
            confirmLabel = "Cancel download",
            dismissLabel = "Keep downloading",
            onConfirm = viewModel::confirmCancel,
            onDismiss = viewModel::dismissCancel,
        )
    }
}
