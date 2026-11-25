package edu.ehu.fsm.domain

import java.io.File

/** State of one file's download as the transfer panel shows it (US-2.1, US-2.4, US-2.5, US-3.1–3.3). */
sealed interface TransferState {
    data object Idle : TransferState

    data class Running(
        val downloaded: Long,
        val total: Long?,
        val bytesPerSecond: Double?,
        val etaSeconds: Long?,
    ) : TransferState

    data class Paused(val downloaded: Long, val total: Long?) : TransferState

    /** The connection dropped; the transfer resumes by itself after [retryInSeconds]. */
    data class Reconnecting(
        val downloaded: Long,
        val total: Long?,
        val attempt: Int,
        val maxAttempts: Int,
        val retryInSeconds: Long,
    ) : TransferState

    data class Completed(val file: File, val total: Long) : TransferState

    data class Failed(val error: AppError, val downloaded: Long, val total: Long?) : TransferState
}
