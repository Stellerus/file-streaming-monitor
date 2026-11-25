package edu.ehu.fsm

import edu.ehu.fsm.data.FileRepository
import edu.ehu.fsm.data.api.FileItem
import edu.ehu.fsm.data.settings.ServerSettings
import edu.ehu.fsm.data.settings.SettingsStore
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import okhttp3.HttpUrl

val sampleFiles = listOf(
    FileItem("lecture-01.mp4", 52_428_800, "video/mp4", "2026-11-20T09:30:00+00:00"),
    FileItem("syllabus.pdf", 482_113, "application/pdf", "2026-11-18T14:05:12+00:00"),
    FileItem("archive.zip", 300_000_000, "application/zip", "2026-11-18T14:05:12+00:00"),
)

class FakeFileRepository : FileRepository {
    var files: List<FileItem> = sampleFiles
    var failure: Exception? = null
    var checkedUrls = mutableListOf<HttpUrl>()

    /** When set, listFiles() waits for it, so a test can observe the loading state. */
    var gate: CompletableDeferred<Unit>? = null

    override suspend fun listFiles(): List<FileItem> {
        gate?.await()
        failure?.let { throw it }
        return files
    }

    override suspend fun getFile(name: String): FileItem {
        failure?.let { throw it }
        return files.first { it.name == name }
    }

    override suspend fun checkServer(baseUrl: HttpUrl) {
        checkedUrls += baseUrl
        failure?.let { throw it }
    }
}

class FakeSettingsStore(initial: ServerSettings = ServerSettings(null, false, "")) : SettingsStore {
    private val flow = MutableStateFlow(initial)
    override val settings: Flow<ServerSettings> = flow

    override suspend fun save(serverUrl: String, shareClientId: Boolean): ServerSettings {
        val saved = ServerSettings(serverUrl, shareClientId, "android-test")
        flow.value = saved
        return saved
    }

    val current: ServerSettings get() = flow.value
}
