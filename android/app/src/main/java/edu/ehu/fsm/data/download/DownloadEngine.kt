@file:OptIn(InternalCoroutinesApi::class)

package edu.ehu.fsm.data.download

import edu.ehu.fsm.data.api.ApiException
import edu.ehu.fsm.data.api.FileStreamingApi
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.InternalCoroutinesApi
import kotlinx.coroutines.Job
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.withContext
import okhttp3.HttpUrl
import okhttp3.OkHttpClient
import okhttp3.Request
import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.io.InterruptedIOException
import java.net.SocketTimeoutException

/** The server says the partial file cannot be continued (416 with a different length); start from byte 0. */
class RestartRequiredException : IOException("Partial file does not match the server file")

/**
 * One download attempt with HTTP range resume (docs/api/guides/tutorials/01-resumable-download.md):
 * continues the partial file from its current length with `Range` + `If-Range`, and handles 206, 200 and 416.
 * The ETag of the server file is kept next to the part file, so resuming also works after an app restart.
 */
class DownloadEngine(private val http: OkHttpClient) {

    /**
     * Downloads [url] into [part]. [onProgress] gets the bytes in [part] and the full file length.
     * Returns the full file length when [part] is complete. Throws [IOException] / [ApiException] on failure;
     * the bytes already written stay in [part] for the next attempt.
     */
    suspend fun download(
        url: HttpUrl,
        part: File,
        headers: Map<String, String>,
        onProgress: (downloaded: Long, total: Long?) -> Unit,
    ): Long = withContext(Dispatchers.IO) {
        val etagFile = File(part.path + ".etag")
        val offset = if (part.exists()) part.length() else 0L
        val etag = if (offset > 0 && etagFile.exists()) etagFile.readText().trim().ifEmpty { null } else null

        val request = Request.Builder()
            .url(url)
            .apply {
                headers.forEach { (name, value) -> header(name, value) }
                if (offset > 0) header("Range", "bytes=$offset-")
                if (etag != null) header("If-Range", etag)
            }
            .build()

        val call = http.newCall(request)
        // Cancelling the coroutine (pause, cancel) must also abort a blocking network read at once,
        // so the handler runs when cancellation starts, not when the job has finished.
        val job = coroutineContext[Job]
        val handle = job?.invokeOnCompletion(onCancelling = true, invokeImmediately = true) { call.cancel() }

        try {
            val response = try {
                call.execute()
            } catch (e: SocketTimeoutException) {
                throw ApiException.Timeout(e)
            } catch (e: InterruptedIOException) {
                throw ApiException.Timeout(e)
            } catch (e: IOException) {
                throw ApiException.Network(e)
            }

            response.use {
                val append: Boolean
                val total: Long?
                when (response.code) {
                    206 -> {
                        append = true
                        total = ContentRange.total(response.header("Content-Range"))
                    }
                    200 -> {
                        append = false // whole file: new download or the file changed on the server
                        total = response.body?.contentLength()?.takeIf { it >= 0 }
                    }
                    416 -> {
                        val serverLength = ContentRange.total(response.header("Content-Range"))
                        if (serverLength != null && serverLength == offset) {
                            onProgress(offset, serverLength)
                            return@withContext serverLength // already complete
                        }
                        part.delete()
                        etagFile.delete()
                        throw RestartRequiredException()
                    }
                    else -> throw ApiException.Http(
                        response.code,
                        FileStreamingApi.parseProblem(response.body?.string()),
                    )
                }

                response.header("ETag")?.let { etagFile.writeText(it) }

                val body = response.body ?: throw ApiException.InvalidResponse("Empty body")
                var downloaded = if (append) offset else 0L
                onProgress(downloaded, total)

                try {
                    FileOutputStream(part, append).use { out ->
                        body.byteStream().use { input ->
                            val buffer = ByteArray(BUFFER_SIZE)
                            while (true) {
                                coroutineContext.ensureActive()
                                val read = input.read(buffer)
                                if (read < 0) break
                                out.write(buffer, 0, read)
                                downloaded += read
                                onProgress(downloaded, total)
                            }
                        }
                    }
                } catch (e: SocketTimeoutException) {
                    throw ApiException.Timeout(e)
                } catch (e: IOException) {
                    coroutineContext.ensureActive() // a pause/cancel closes the socket: report cancellation, not an error
                    if (e is java.io.FileNotFoundException) throw e
                    throw ApiException.Network(e)
                }

                if (total != null && downloaded != total) {
                    throw ApiException.Network(IOException("Connection closed at $downloaded of $total bytes"))
                }
                downloaded
            }
        } finally {
            handle?.dispose()
        }
    }

    companion object {
        const val BUFFER_SIZE = 64 * 1024
    }
}

/** Parses `Content-Range: bytes 100-199/1000` and the 416 form with an asterisk instead of the range (`bytes *` + `/1000`). */
object ContentRange {
    private val pattern = Regex("""^bytes\s+(?:\d+-\d+|\*)/(\d+)$""")

    fun total(header: String?): Long? =
        header?.trim()?.let { pattern.matchEntire(it)?.groupValues?.get(1)?.toLongOrNull() }
}
