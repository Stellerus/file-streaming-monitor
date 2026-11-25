package edu.ehu.fsm.domain

import edu.ehu.fsm.data.api.ApiException
import kotlinx.coroutines.CancellationException
import java.io.FileNotFoundException
import java.io.IOException
import java.net.ConnectException
import java.net.SocketTimeoutException
import java.net.UnknownHostException

/** A failure as the user sees it: what happened, what to do, and whether retrying can help (US-3.3). */
data class AppError(
    val kind: Kind,
    val message: String,
    val retryable: Boolean,
) {
    enum class Kind {
        NO_CONNECTION,
        TIMEOUT,
        NOT_A_SERVER,
        FILE_NOT_FOUND,
        INVALID_FILE_NAME,
        SERVER_ERROR,
        STORAGE,
        NOT_CONFIGURED,
        UNKNOWN,
    }
}

/**
 * Single place that turns any exception into an [AppError] (global error handling).
 * Messages follow the UX specification: say what happened and what the user can do; no stack traces.
 */
object ErrorMapper {

    fun map(error: Throwable): AppError = when (error) {
        is CancellationException -> throw error
        is ApiException.Timeout, is SocketTimeoutException -> AppError(
            AppError.Kind.TIMEOUT,
            "The server is taking too long to answer. Check the connection and try again.",
            retryable = true,
        )
        is ApiException.Network -> fromNetwork(error.cause)
        is ApiException.InvalidResponse -> AppError(
            AppError.Kind.NOT_A_SERVER,
            "This address answers, but not as a File Streaming server. Check the address and port.",
            retryable = false,
        )
        is ApiException.Http -> fromHttp(error)
        is FileNotFoundException -> AppError(
            AppError.Kind.STORAGE,
            "The file could not be saved on this device. Free some space and try again.",
            retryable = false,
        )
        is IOException -> fromNetwork(error)
        is IllegalStateException -> AppError(
            AppError.Kind.NOT_CONFIGURED,
            "No server is set up yet. Enter the server address in Settings.",
            retryable = false,
        )
        else -> AppError(
            AppError.Kind.UNKNOWN,
            "Something went wrong. Try again.",
            retryable = true,
        )
    }

    private fun fromNetwork(cause: Throwable?): AppError = when (cause) {
        is SocketTimeoutException -> map(cause)
        is UnknownHostException, is ConnectException -> AppError(
            AppError.Kind.NO_CONNECTION,
            "Cannot reach the server. Check the network and the server address.",
            retryable = true,
        )
        else -> AppError(
            AppError.Kind.NO_CONNECTION,
            "The connection was lost. The transfer continues when the network is back.",
            retryable = true,
        )
    }

    private fun fromHttp(error: ApiException.Http): AppError = when (error.problem?.code) {
        "file_not_found" -> AppError(
            AppError.Kind.FILE_NOT_FOUND,
            "This file is no longer on the server. Refresh the list.",
            retryable = false,
        )
        "invalid_file_name" -> AppError(
            AppError.Kind.INVALID_FILE_NAME,
            "The server does not accept this file name.",
            retryable = false,
        )
        else -> when {
            error.status == 404 -> AppError(
                AppError.Kind.NOT_A_SERVER,
                "This address answers, but not as a File Streaming server. Check the address and port.",
                retryable = false,
            )
            error.status >= 500 -> AppError(
                AppError.Kind.SERVER_ERROR,
                "The server had a problem (error ${error.status}). Try again in a moment.",
                retryable = true,
            )
            else -> AppError(
                AppError.Kind.UNKNOWN,
                error.problem?.detail ?: "The server rejected the request (error ${error.status}).",
                retryable = false,
            )
        }
    }
}
