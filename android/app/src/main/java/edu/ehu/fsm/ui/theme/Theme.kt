package edu.ehu.fsm.ui.theme

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color

// Colours of the UX specification (contrast checked against WCAG 2.1 AA).
private val Primary = Color(0xFF1E40AF)
private val Success = Color(0xFF15803D)
private val Warning = Color(0xFFB45309)
private val Error = Color(0xFFB91C1C)

object StatusColors {
    val success = Success
    val warning = Warning
}

private val Light = lightColorScheme(
    primary = Primary,
    onPrimary = Color.White,
    error = Error,
    onError = Color.White,
)

private val Dark = darkColorScheme(
    primary = Color(0xFF93C5FD),
    onPrimary = Color(0xFF0B1F4D),
    error = Color(0xFFFCA5A5),
    onError = Color(0xFF450A0A),
)

@Composable
fun FileStreamingTheme(content: @Composable () -> Unit) {
    MaterialTheme(colorScheme = if (isSystemInDarkTheme()) Dark else Light, content = content)
}
