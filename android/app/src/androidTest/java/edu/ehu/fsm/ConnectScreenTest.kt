package edu.ehu.fsm

import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onNodeWithTag
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTextClearance
import androidx.compose.ui.test.performTextInput
import androidx.test.ext.junit.runners.AndroidJUnit4
import edu.ehu.fsm.data.FileRepository
import edu.ehu.fsm.data.api.FileItem
import edu.ehu.fsm.data.settings.ServerSettings
import edu.ehu.fsm.data.settings.SettingsStore
import edu.ehu.fsm.ui.connect.ConnectContent
import edu.ehu.fsm.ui.connect.ConnectViewModel
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import okhttp3.HttpUrl
import org.junit.Assert.assertEquals
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith

/** UI test of the connect form: validation message, consent checkbox and a successful connection. */
@RunWith(AndroidJUnit4::class)
class ConnectScreenTest {

    @get:Rule
    val compose = createComposeRule()

    private val settings = object : SettingsStore {
        val flow = MutableStateFlow(ServerSettings(null, false, ""))
        override val settings: Flow<ServerSettings> = flow
        override suspend fun save(serverUrl: String, shareClientId: Boolean): ServerSettings =
            ServerSettings(serverUrl, shareClientId, "android-test").also { flow.value = it }
    }

    private val repository = object : FileRepository {
        override suspend fun listFiles(): List<FileItem> = emptyList()
        override suspend fun getFile(name: String): FileItem = error("not used")
        override suspend fun checkServer(baseUrl: HttpUrl) = Unit
    }

    @Test
    fun invalidPortShowsMessageAndValidAddressConnects() {
        val vm = ConnectViewModel(settings, repository) {}
        compose.setContent {
            val state by vm.state.collectAsState()
            ConnectContent(state, vm::onAddressChange, vm::onShareClientIdChange, vm::onConnect)
        }

        compose.onNodeWithTag("address").performTextInput("10.0.2.2:99999")
        compose.onNodeWithTag("connect").performClick()
        compose.onNodeWithText("The port must be a number from 1 to 65535.").assertIsDisplayed()

        compose.onNodeWithTag("address").performTextClearance()
        compose.onNodeWithTag("address").performTextInput("10.0.2.2:8080")
        compose.onNodeWithTag("consent").performClick()
        compose.onNodeWithTag("connect").performClick()

        compose.waitUntil(timeoutMillis = 5_000) { vm.state.value.connected }
        assertEquals("http://10.0.2.2:8080/", settings.flow.value.serverUrl)
        assertEquals(true, settings.flow.value.shareClientId)
    }
}
