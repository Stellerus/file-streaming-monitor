package edu.ehu.fsm.ui.catalog

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import edu.ehu.fsm.data.api.FileItem
import edu.ehu.fsm.ui.components.AppTopBar
import edu.ehu.fsm.ui.components.EmptyView
import edu.ehu.fsm.ui.components.ErrorView
import edu.ehu.fsm.ui.components.FileRow
import edu.ehu.fsm.ui.components.LoadingView

@Composable
fun CatalogScreen(viewModel: CatalogViewModel, onOpenFile: (FileItem) -> Unit, onSettings: () -> Unit) {
    val state by viewModel.state.collectAsStateWithLifecycle()
    CatalogContent(
        state = state,
        onQueryChange = viewModel::onQueryChange,
        onRefresh = viewModel::refresh,
        onOpenFile = onOpenFile,
        onSettings = onSettings,
    )
}

/** Stateless catalog: loading, error, empty and list states. */
@Composable
fun CatalogContent(
    state: CatalogUiState,
    onQueryChange: (String) -> Unit,
    onRefresh: () -> Unit,
    onOpenFile: (FileItem) -> Unit,
    onSettings: () -> Unit,
) {
    Scaffold(
        topBar = {
            AppTopBar(
                title = "Files",
                actions = {
                    IconButton(onClick = onRefresh, enabled = !state.isLoading && !state.isRefreshing) {
                        Icon(Icons.Default.Refresh, contentDescription = "Refresh list")
                    }
                    IconButton(onClick = onSettings) {
                        Icon(Icons.Default.Settings, contentDescription = "Server settings")
                    }
                },
            )
        },
    ) { padding ->
        Column(
            Modifier
                .padding(padding)
                .fillMaxSize(),
        ) {
            if (state.isRefreshing) {
                LinearProgressIndicator(Modifier.fillMaxWidth().testTag("refreshing"))
            }

            when {
                state.isLoading -> LoadingView("Loading the file list…")

                state.error != null && state.files.isEmpty() -> ErrorView(state.error, onRetry = onRefresh)

                state.files.isEmpty() -> EmptyView("The server has no files yet. Add files on the server and refresh.")

                else -> {
                    if (state.error != null) {
                        // A failed refresh keeps the old list and explains the problem above it.
                        Text(
                            state.error.message,
                            color = MaterialTheme.colorScheme.error,
                            modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp),
                        )
                    }
                    OutlinedTextField(
                        value = state.query,
                        onValueChange = onQueryChange,
                        label = { Text("Filter by name") },
                        leadingIcon = { Icon(Icons.Default.Search, contentDescription = null) },
                        singleLine = true,
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(horizontal = 16.dp, vertical = 8.dp)
                            .testTag("filter"),
                    )
                    val visible = state.visibleFiles
                    if (visible.isEmpty()) {
                        EmptyView("No files match “${state.query.trim()}”.")
                    } else {
                        LazyColumn(Modifier.testTag("fileList")) {
                            items(visible, key = { it.name }) { file ->
                                FileRow(file, onClick = { onOpenFile(file) })
                                HorizontalDivider()
                            }
                        }
                    }
                }
            }
        }
    }
}
