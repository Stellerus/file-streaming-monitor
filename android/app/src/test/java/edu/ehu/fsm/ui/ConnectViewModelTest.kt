package edu.ehu.fsm.ui

import edu.ehu.fsm.FakeFileRepository
import edu.ehu.fsm.FakeSettingsStore
import edu.ehu.fsm.MainDispatcherRule
import edu.ehu.fsm.data.api.ApiException
import edu.ehu.fsm.data.settings.ServerSettings
import edu.ehu.fsm.domain.ServerAddressValidator
import edu.ehu.fsm.ui.connect.ConnectViewModel
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import java.net.ConnectException

class ConnectViewModelTest {

    @get:Rule
    val main = MainDispatcherRule()

    private val repository = FakeFileRepository()
    private val settings = FakeSettingsStore()
    private val saved = mutableListOf<ServerSettings>()

    private fun viewModel() = ConnectViewModel(settings, repository) { saved += it }

    @Test
    fun `invalid address shows the validation message and does not call the server`() {
        val vm = viewModel()
        vm.onAddressChange("server:99999")

        vm.onConnect()

        assertEquals(ServerAddressValidator.Reason.BAD_PORT.message, vm.state.value.addressError)
        assertTrue(repository.checkedUrls.isEmpty())
    }

    @Test
    fun `message is shown only after the first submit and updates while typing`() {
        val vm = viewModel()
        vm.onAddressChange("server:")
        assertNull(vm.state.value.addressError)

        vm.onConnect()
        assertNotNull(vm.state.value.addressError)

        vm.onAddressChange("server:8080")
        assertNull(vm.state.value.addressError)
    }

    @Test
    fun `valid reachable address is saved with the consent choice`() {
        val vm = viewModel()
        vm.onAddressChange("10.0.2.2:8080")
        vm.onShareClientIdChange(true)

        vm.onConnect()

        assertEquals("http://10.0.2.2:8080/", repository.checkedUrls.single().toString())
        assertEquals("http://10.0.2.2:8080/", settings.current.serverUrl)
        assertTrue(settings.current.shareClientId)
        assertEquals(1, saved.size)
        assertTrue(vm.state.value.connected)
        assertFalse(vm.state.value.isChecking)
    }

    @Test
    fun `unreachable server keeps the form and explains the problem`() {
        repository.failure = ApiException.Network(ConnectException())
        val vm = viewModel()
        vm.onAddressChange("10.0.2.2:8080")

        vm.onConnect()

        assertNotNull(vm.state.value.connectionError)
        assertFalse(vm.state.value.connected)
        assertNull(settings.current.serverUrl)
    }
}
