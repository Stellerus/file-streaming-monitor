package edu.ehu.fsm.ui.error

import edu.ehu.fsm.domain.AppError
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.asSharedFlow

/**
 * Application-wide channel for errors that are not tied to the current screen (a background download failed,
 * an unexpected exception in the application scope). The root scaffold shows them as snackbars.
 */
class ErrorBus {
    private val events = MutableSharedFlow<AppError>(extraBufferCapacity = 16)

    val errors: SharedFlow<AppError> = events.asSharedFlow()

    fun emit(error: AppError) {
        events.tryEmit(error)
    }
}
