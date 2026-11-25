package edu.ehu.fsm.ui.connect

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import edu.ehu.fsm.data.FileRepository
import edu.ehu.fsm.data.settings.ServerSettings
import edu.ehu.fsm.data.settings.SettingsStore
import edu.ehu.fsm.domain.AppError
import edu.ehu.fsm.domain.ErrorMapper
import edu.ehu.fsm.domain.ServerAddressValidator
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

data class ConnectUiState(
    val address: String = "",
    /** Validation message under the field; shown only after the first submit or edit of a non-empty value. */
    val addressError: String? = null,
    val shareClientId: Boolean = false,
    val isChecking: Boolean = false,
    /** Result of the connection check (server unreachable, wrong server). */
    val connectionError: AppError? = null,
    /** One-shot event: settings saved, go to the catalog. */
    val connected: Boolean = false,
)

/**
 * Connect screen (A0 + consent M0): validates the server address form, checks that the address answers
 * GET /health, and saves the settings.
 */
class ConnectViewModel(
    private val settings: SettingsStore,
    private val repository: FileRepository,
    private val onSaved: (ServerSettings) -> Unit,
) : ViewModel() {

    private val _state = MutableStateFlow(ConnectUiState())
    val state: StateFlow<ConnectUiState> = _state.asStateFlow()

    private var submitted = false

    init {
        viewModelScope.launch {
            val saved = settings.settings.first()
            _state.update {
                it.copy(address = saved.serverUrl?.removeSuffix("/").orEmpty(), shareClientId = saved.shareClientId)
            }
        }
    }

    fun onAddressChange(value: String) {
        _state.update {
            it.copy(
                address = value,
                addressError = if (submitted) validationMessage(value) else null,
                connectionError = null,
            )
        }
    }

    fun onShareClientIdChange(value: Boolean) {
        _state.update { it.copy(shareClientId = value) }
    }

    fun onConnect() {
        submitted = true
        val current = _state.value
        if (current.isChecking) return

        val result = ServerAddressValidator.validate(current.address)
        if (result is ServerAddressValidator.Result.Invalid) {
            _state.update { it.copy(addressError = result.reason.message) }
            return
        }
        val url = (result as ServerAddressValidator.Result.Valid).url

        _state.update { it.copy(addressError = null, connectionError = null, isChecking = true) }
        viewModelScope.launch {
            try {
                repository.checkServer(url)
                val saved = settings.save(url.toString(), current.shareClientId)
                onSaved(saved)
                _state.update { it.copy(isChecking = false, connected = true) }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                _state.update { it.copy(isChecking = false, connectionError = ErrorMapper.map(e)) }
            }
        }
    }

    fun onConnectedHandled() {
        _state.update { it.copy(connected = false) }
    }

    private fun validationMessage(value: String): String? =
        (ServerAddressValidator.validate(value) as? ServerAddressValidator.Result.Invalid)?.reason?.message
}
