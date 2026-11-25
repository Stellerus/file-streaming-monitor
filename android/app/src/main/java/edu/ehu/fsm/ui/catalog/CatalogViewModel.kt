package edu.ehu.fsm.ui.catalog

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import edu.ehu.fsm.data.FileRepository
import edu.ehu.fsm.data.api.FileItem
import edu.ehu.fsm.domain.AppError
import edu.ehu.fsm.domain.ErrorMapper
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

data class CatalogUiState(
    val isLoading: Boolean = true,
    val isRefreshing: Boolean = false,
    val files: List<FileItem> = emptyList(),
    val error: AppError? = null,
    val query: String = "",
) {
    /** Files matching the filter field (case-insensitive, by name). */
    val visibleFiles: List<FileItem>
        get() = if (query.isBlank()) files else files.filter { it.name.contains(query.trim(), ignoreCase = true) }
}

/** Catalog screen (A1): loads GET /api/files, keeps the list on a failed refresh, filters by name. */
class CatalogViewModel(private val repository: FileRepository) : ViewModel() {

    private val _state = MutableStateFlow(CatalogUiState())
    val state: StateFlow<CatalogUiState> = _state.asStateFlow()

    private var loadJob: Job? = null

    init {
        load()
    }

    fun refresh() = load()

    fun onQueryChange(value: String) {
        _state.update { it.copy(query = value) }
    }

    private fun load() {
        if (loadJob?.isActive == true) return
        val hasData = _state.value.files.isNotEmpty()
        _state.update { it.copy(isLoading = !hasData, isRefreshing = hasData, error = null) }

        loadJob = viewModelScope.launch {
            try {
                val files = repository.listFiles()
                _state.update { it.copy(isLoading = false, isRefreshing = false, files = files, error = null) }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                _state.update { it.copy(isLoading = false, isRefreshing = false, error = ErrorMapper.map(e)) }
            }
        }
    }
}
