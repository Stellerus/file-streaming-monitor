package edu.ehu.fsm.ui

import edu.ehu.fsm.FakeFileRepository
import edu.ehu.fsm.MainDispatcherRule
import edu.ehu.fsm.data.api.ApiException
import edu.ehu.fsm.domain.AppError
import edu.ehu.fsm.ui.catalog.CatalogViewModel
import kotlinx.coroutines.CompletableDeferred
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import java.net.ConnectException

class CatalogViewModelTest {

    @get:Rule
    val main = MainDispatcherRule()

    private val repository = FakeFileRepository()

    @Test
    fun `shows loading, then the files`() {
        repository.gate = CompletableDeferred()
        val vm = CatalogViewModel(repository)
        assertTrue(vm.state.value.isLoading)

        repository.gate!!.complete(Unit)

        assertFalse(vm.state.value.isLoading)
        assertEquals(3, vm.state.value.files.size)
        assertNull(vm.state.value.error)
    }

    @Test
    fun `network failure becomes a retryable error`() {
        repository.failure = ApiException.Network(ConnectException())

        val vm = CatalogViewModel(repository)

        assertEquals(AppError.Kind.NO_CONNECTION, vm.state.value.error?.kind)
        assertTrue(vm.state.value.error!!.retryable)
    }

    @Test
    fun `failed refresh keeps the old list`() {
        val vm = CatalogViewModel(repository)
        repository.failure = ApiException.Network(ConnectException())

        vm.refresh()

        assertEquals(3, vm.state.value.files.size)
        assertEquals(AppError.Kind.NO_CONNECTION, vm.state.value.error?.kind)
    }

    @Test
    fun `filter matches names case-insensitively`() {
        val vm = CatalogViewModel(repository)

        vm.onQueryChange("  LECTURE ")

        assertEquals(listOf("lecture-01.mp4"), vm.state.value.visibleFiles.map { it.name })
    }
}
