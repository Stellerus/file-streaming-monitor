package edu.ehu.fsm

import android.content.Context
import android.os.Environment
import edu.ehu.fsm.data.ApiFileRepository
import edu.ehu.fsm.data.FileRepository
import edu.ehu.fsm.data.api.FileStreamingApi
import edu.ehu.fsm.data.api.ServerConfig
import edu.ehu.fsm.data.download.DownloadEngine
import edu.ehu.fsm.data.download.TransferManager
import edu.ehu.fsm.data.settings.DataStoreSettingsStore
import edu.ehu.fsm.data.settings.ServerSettings
import edu.ehu.fsm.data.settings.SettingsStore
import edu.ehu.fsm.domain.ErrorMapper
import edu.ehu.fsm.ui.error.ErrorBus
import kotlinx.coroutines.CoroutineExceptionHandler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import okhttp3.HttpUrl.Companion.toHttpUrlOrNull
import okhttp3.OkHttpClient
import java.util.concurrent.TimeUnit

/** Manual dependency injection: one instance of each service for the whole app. */
class AppContainer(context: Context) {

    val errorBus = ErrorBus()

    /** Scope for work that outlives screens; uncaught failures go to the global error handler. */
    val appScope = CoroutineScope(
        SupervisorJob() + Dispatchers.Default + CoroutineExceptionHandler { _, error ->
            errorBus.emit(ErrorMapper.map(error))
        },
    )

    val serverConfig = ServerConfig()

    val settingsStore: SettingsStore = DataStoreSettingsStore(context)

    private val http = OkHttpClient.Builder()
        .connectTimeout(10, TimeUnit.SECONDS)
        .readTimeout(15, TimeUnit.SECONDS)
        .build()

    val api = FileStreamingApi(http, serverConfig)

    val fileRepository: FileRepository = ApiFileRepository(api)

    val transferManager = TransferManager(
        api = api,
        engine = DownloadEngine(http),
        downloadsDir = context.getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS) ?: context.filesDir,
        scope = appScope,
        errors = errorBus,
    )

    fun applySettings(settings: ServerSettings) {
        serverConfig.baseUrl = settings.serverUrl?.toHttpUrlOrNull()
        serverConfig.clientId = settings.clientId.takeIf { settings.shareClientId && it.isNotEmpty() }
    }
}
