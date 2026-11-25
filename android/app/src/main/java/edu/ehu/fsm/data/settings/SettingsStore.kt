package edu.ehu.fsm.data.settings

import android.content.Context
import androidx.datastore.core.DataStore
import androidx.datastore.preferences.core.Preferences
import androidx.datastore.preferences.core.booleanPreferencesKey
import androidx.datastore.preferences.core.edit
import androidx.datastore.preferences.core.stringPreferencesKey
import androidx.datastore.preferences.preferencesDataStore
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.map
import java.util.UUID

data class ServerSettings(
    val serverUrl: String?,
    val shareClientId: Boolean,
    val clientId: String,
)

interface SettingsStore {
    val settings: Flow<ServerSettings>
    suspend fun save(serverUrl: String, shareClientId: Boolean): ServerSettings
}

private val Context.dataStore: DataStore<Preferences> by preferencesDataStore(name = "settings")

/** Settings kept on the device only (no account, no server-side profile). */
class DataStoreSettingsStore(private val context: Context) : SettingsStore {

    override val settings: Flow<ServerSettings> = context.dataStore.data.map { prefs ->
        ServerSettings(
            serverUrl = prefs[SERVER_URL],
            shareClientId = prefs[SHARE_CLIENT_ID] ?: false,
            clientId = prefs[CLIENT_ID].orEmpty(),
        )
    }

    override suspend fun save(serverUrl: String, shareClientId: Boolean): ServerSettings {
        context.dataStore.edit { prefs ->
            prefs[SERVER_URL] = serverUrl
            prefs[SHARE_CLIENT_ID] = shareClientId
            if (prefs[CLIENT_ID].isNullOrEmpty()) {
                prefs[CLIENT_ID] = "android-" + UUID.randomUUID().toString().take(8)
            }
        }
        return settings.first()
    }

    private companion object {
        val SERVER_URL = stringPreferencesKey("server_url")
        val SHARE_CLIENT_ID = booleanPreferencesKey("share_client_id")
        val CLIENT_ID = stringPreferencesKey("client_id")
    }
}
