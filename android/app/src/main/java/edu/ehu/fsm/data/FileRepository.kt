package edu.ehu.fsm.data

import edu.ehu.fsm.data.api.ApiException
import edu.ehu.fsm.data.api.FileItem
import edu.ehu.fsm.data.api.FileStreamingApi
import okhttp3.HttpUrl

/** Catalog and server checks; the ViewModels depend on this interface, the tests on a fake. */
interface FileRepository {
    suspend fun listFiles(): List<FileItem>
    suspend fun getFile(name: String): FileItem

    /** Throws [ApiException] when [baseUrl] is not a reachable File Streaming server. */
    suspend fun checkServer(baseUrl: HttpUrl)
}

class ApiFileRepository(private val api: FileStreamingApi) : FileRepository {
    override suspend fun listFiles(): List<FileItem> = api.listFiles()

    override suspend fun getFile(name: String): FileItem = api.getFile(name)

    override suspend fun checkServer(baseUrl: HttpUrl) {
        val health = api.health(baseUrl)
        if (health.status != "ok") {
            throw ApiException.InvalidResponse("Health check answered '${health.status}'")
        }
    }
}
