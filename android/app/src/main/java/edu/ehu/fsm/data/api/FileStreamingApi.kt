package edu.ehu.fsm.data.api

import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.KSerializer
import kotlinx.serialization.SerializationException
import kotlinx.serialization.builtins.ListSerializer
import okhttp3.HttpUrl
import okhttp3.OkHttpClient
import okhttp3.Request
import java.io.IOException
import java.io.InterruptedIOException
import java.net.SocketTimeoutException

/**
 * Service for the JSON endpoints of the File Streaming Monitor API (docs/api/reference/openapi.yaml).
 * File content is streamed by [edu.ehu.fsm.data.download.DownloadEngine] and the video player.
 */
class FileStreamingApi(
    private val http: OkHttpClient,
    private val config: ServerConfig,
) {
    /** GET /health on an address that is not saved yet; used to test a server address. */
    suspend fun health(baseUrl: HttpUrl): Health =
        get(baseUrl.newBuilder().addPathSegment("health").build(), Health.serializer())

    /** GET /api/files */
    suspend fun listFiles(): List<FileItem> =
        get(filesUrl(), ListSerializer(FileItem.serializer()))

    /** GET /api/files/{name} */
    suspend fun getFile(name: String): FileItem =
        get(fileUrl(name), FileItem.serializer())

    /** URL of GET /api/files/{name}/content */
    fun contentUrl(name: String): HttpUrl = fileUrl(name).newBuilder().addPathSegment("content").build()

    /** Headers every request of this installation carries. */
    fun commonHeaders(): Map<String, String> =
        config.clientId?.let { mapOf("X-Client-Id" to it) } ?: emptyMap()

    private fun requireBase(): HttpUrl =
        config.baseUrl ?: throw IllegalStateException("Server address is not configured")

    private fun filesUrl(): HttpUrl = requireBase().newBuilder().addPathSegments("api/files").build()

    private fun fileUrl(name: String): HttpUrl = filesUrl().newBuilder().addPathSegment(name).build()

    private suspend fun <T> get(url: HttpUrl, serializer: KSerializer<T>): T = withContext(Dispatchers.IO) {
        val request = Request.Builder()
            .url(url)
            .header("Accept", "application/json")
            .apply { commonHeaders().forEach { (name, value) -> header(name, value) } }
            .build()

        val (code, body) = try {
            http.newCall(request).execute().use { response ->
                response.code to response.body?.string().orEmpty()
            }
        } catch (e: SocketTimeoutException) {
            throw ApiException.Timeout(e)
        } catch (e: InterruptedIOException) {
            throw ApiException.Timeout(e)
        } catch (e: IOException) {
            throw ApiException.Network(e)
        }

        if (code !in 200..299) {
            throw ApiException.Http(code, parseProblem(body))
        }

        try {
            ApiJson.decodeFromString(serializer, body)
        } catch (e: SerializationException) {
            throw ApiException.InvalidResponse("Unexpected response from $url", e)
        } catch (e: IllegalArgumentException) {
            throw ApiException.InvalidResponse("Unexpected response from $url", e)
        }
    }

    companion object {
        fun parseProblem(body: String?): Problem? {
            if (body.isNullOrBlank()) return null
            return try {
                ApiJson.decodeFromString(Problem.serializer(), body)
            } catch (e: SerializationException) {
                null
            } catch (e: IllegalArgumentException) {
                null
            }
        }
    }
}
