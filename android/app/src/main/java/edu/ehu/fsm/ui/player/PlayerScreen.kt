package edu.ehu.fsm.ui.player

import androidx.annotation.OptIn
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Scaffold
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.viewinterop.AndroidView
import androidx.media3.common.MediaItem
import androidx.media3.common.PlaybackException
import androidx.media3.common.Player
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.DefaultHttpDataSource
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.exoplayer.source.DefaultMediaSourceFactory
import androidx.media3.ui.PlayerView
import edu.ehu.fsm.domain.AppError
import edu.ehu.fsm.ui.components.AppTopBar
import edu.ehu.fsm.ui.components.ErrorView

/**
 * Video playback straight from GET /api/files/{name}/content (US-2.2). The player sends HTTP range requests
 * itself, so seeking works and playback starts before the whole file is received.
 */
@OptIn(UnstableApi::class)
@Composable
fun PlayerScreen(name: String, url: String, headers: Map<String, String>, onBack: () -> Unit) {
    val context = LocalContext.current
    var buffering by remember { mutableStateOf(true) }
    var error by remember { mutableStateOf<AppError?>(null) }
    var attempt by remember { mutableStateOf(0) }

    val player = remember(attempt) {
        val http = DefaultHttpDataSource.Factory()
            .setDefaultRequestProperties(headers)
            .setAllowCrossProtocolRedirects(true)
        ExoPlayer.Builder(context)
            .setMediaSourceFactory(DefaultMediaSourceFactory(http))
            .build()
            .apply {
                setMediaItem(MediaItem.fromUri(url))
                prepare()
                playWhenReady = true
            }
    }

    DisposableEffect(player) {
        val listener = object : Player.Listener {
            override fun onPlaybackStateChanged(playbackState: Int) {
                buffering = playbackState == Player.STATE_BUFFERING
            }

            override fun onPlayerError(e: PlaybackException) {
                error = playbackError(e)
            }
        }
        player.addListener(listener)
        onDispose {
            player.removeListener(listener)
            player.release()
        }
    }

    Scaffold(topBar = { AppTopBar(name, onBack = onBack) }) { padding ->
        Box(Modifier.padding(padding).fillMaxSize(), contentAlignment = Alignment.Center) {
            val current = error
            if (current != null) {
                ErrorView(current, onRetry = {
                    error = null
                    buffering = true
                    attempt++
                })
            } else {
                AndroidView(
                    factory = { PlayerView(it) },
                    update = { it.player = player },
                    modifier = Modifier.fillMaxSize(),
                )
                if (buffering) CircularProgressIndicator()
            }
        }
    }
}

private fun playbackError(e: PlaybackException): AppError = when (e.errorCode) {
    PlaybackException.ERROR_CODE_IO_NETWORK_CONNECTION_FAILED,
    PlaybackException.ERROR_CODE_IO_NETWORK_CONNECTION_TIMEOUT,
    -> AppError(AppError.Kind.NO_CONNECTION, "Cannot reach the server. Check the network and try again.", retryable = true)

    PlaybackException.ERROR_CODE_IO_BAD_HTTP_STATUS,
    PlaybackException.ERROR_CODE_IO_FILE_NOT_FOUND,
    -> AppError(AppError.Kind.FILE_NOT_FOUND, "The server could not deliver this video. Go back and refresh the list.", retryable = true)

    PlaybackException.ERROR_CODE_DECODING_FORMAT_UNSUPPORTED,
    PlaybackException.ERROR_CODE_PARSING_CONTAINER_UNSUPPORTED,
    -> AppError(AppError.Kind.UNKNOWN, "This video format cannot be played on this device. Download the file instead.", retryable = false)

    else -> AppError(AppError.Kind.UNKNOWN, "Playback stopped because of an error. Try again.", retryable = true)
}
