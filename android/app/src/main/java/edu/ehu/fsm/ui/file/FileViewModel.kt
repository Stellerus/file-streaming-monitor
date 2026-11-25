package edu.ehu.fsm.ui.file

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import edu.ehu.fsm.data.FileRepository
import edu.ehu.fsm.data.api.FileItem
import edu.ehu.fsm.data.download.TransferController
import edu.ehu.fsm.domain.AppError
import edu.ehu.fsm.domain.ErrorMapper
import edu.ehu.fsm.domain.TransferState
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

data class FileUiState(
    val isLoading: Boolean = true,
    val file: FileItem? = null,
    val error: AppError? = null,
    val transfer: TransferState = TransferState.Idle,
    val confirmCancel: Boolean = false,
    /** Shown with the transfer so the user can quote it to the administrator (SCR-12b/c). */
    val supportCode: String? = null,
)

/** File screen (A2–A4, M1): details from GET /api/files/{name} and the download controls. */
class FileViewModel(
    private val name: String,
    private val repository: FileRepository,
    private val transfers: TransferController,
) : ViewModel() {

    private val details = MutableStateFlow(FileUiState())

    val state: StateFlow<FileUiState> = combine(details, transfers.state(name)) { d, t -> d.copy(transfer = t, supportCode = transfers.supportCode(name)) }
        .stateIn(viewModelScope, SharingStarted.WhileSubscribed(5_000), FileUiState(transfer = transfers.state(name).value))

    init {
        load()
    }

    fun load() {
        details.update { it.copy(isLoading = true, error = null) }
        viewModelScope.launch {
            try {
                val file = repository.getFile(name)
                details.update { it.copy(isLoading = false, file = file) }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                details.update { it.copy(isLoading = false, error = ErrorMapper.map(e)) }
            }
        }
    }

    fun download() = transfers.start(name)

    fun pause() = transfers.pause(name)

    fun resume() = transfers.start(name)

    /** Cancelling deletes the partial file, so it is confirmed first (M1). */
    fun requestCancel() = details.update { it.copy(confirmCancel = true) }

    fun dismissCancel() = details.update { it.copy(confirmCancel = false) }

    fun confirmCancel() {
        details.update { it.copy(confirmCancel = false) }
        transfers.cancel(name)
    }
}
