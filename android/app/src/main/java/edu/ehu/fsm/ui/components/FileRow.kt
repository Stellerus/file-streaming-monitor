package edu.ehu.fsm.ui.components

import androidx.compose.foundation.clickable
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material3.Icon
import androidx.compose.material3.ListItem
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import edu.ehu.fsm.data.api.FileItem
import edu.ehu.fsm.domain.Format

/** One catalog row: name, type and size (US-1.1). The whole row is one 48 dp+ touch target. */
@Composable
fun FileRow(file: FileItem, onClick: () -> Unit, modifier: Modifier = Modifier) {
    ListItem(
        headlineContent = { Text(file.name) },
        supportingContent = { Text("${typeLabel(file.contentType)} · ${Format.bytes(file.sizeBytes)}") },
        trailingContent = {
            if (file.isVideo) Icon(Icons.Default.PlayArrow, contentDescription = "Video")
        },
        modifier = modifier
            .clickable(onClickLabel = "Open ${file.name}", onClick = onClick)
            .testTag("file:${file.name}"),
    )
}

fun typeLabel(contentType: String): String = when {
    contentType.startsWith("video/") -> "Video"
    contentType.startsWith("audio/") -> "Audio"
    contentType.startsWith("image/") -> "Image"
    contentType == "application/pdf" -> "PDF"
    contentType.contains("zip") || contentType.contains("compressed") -> "Archive"
    else -> "File"
}
