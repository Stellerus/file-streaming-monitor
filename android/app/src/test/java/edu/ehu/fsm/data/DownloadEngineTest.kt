package edu.ehu.fsm.data

import edu.ehu.fsm.data.api.ApiException
import edu.ehu.fsm.data.download.DownloadEngine
import edu.ehu.fsm.data.download.RestartRequiredException
import kotlinx.coroutines.runBlocking
import okhttp3.OkHttpClient
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import okio.Buffer
import org.junit.After
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.fail
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.File

/** Resume logic of docs/api/guides/tutorials/01-resumable-download.md against a scripted server. */
class DownloadEngineTest {

    @get:Rule
    val temp = TemporaryFolder()

    private val server = MockWebServer()
    private val engine = DownloadEngine(OkHttpClient())
    private val content = ByteArray(1_000) { (it % 251).toByte() }
    private lateinit var part: File

    @Before
    fun setUp() {
        server.start()
        part = File(temp.root, "sample.bin.part")
    }

    @After
    fun tearDown() = server.shutdown()

    private fun url() = server.url("/api/files/sample.bin/content")

    private fun body(bytes: ByteArray) = Buffer().write(bytes)

    @Test
    fun `new download writes the whole file and stores the etag`() = runBlocking {
        server.enqueue(MockResponse().setResponseCode(200).setHeader("ETag", "\"v1\"").setBody(body(content)))

        val total = engine.download(url(), part, mapOf("X-Transfer-Id" to "dl-1")) { _, _ -> }

        assertEquals(1_000L, total)
        assertArrayEquals(content, part.readBytes())
        assertEquals("\"v1\"", File(part.path + ".etag").readText())
        val request = server.takeRequest()
        assertNull(request.getHeader("Range"))
        assertEquals("dl-1", request.getHeader("X-Transfer-Id"))
    }

    @Test
    fun `partial file is resumed with Range and If-Range and the rest is appended`() = runBlocking {
        part.writeBytes(content.copyOfRange(0, 400))
        File(part.path + ".etag").writeText("\"v1\"")
        server.enqueue(
            MockResponse().setResponseCode(206)
                .setHeader("Content-Range", "bytes 400-999/1000")
                .setBody(body(content.copyOfRange(400, 1_000))),
        )

        val progress = mutableListOf<Long>()
        val total = engine.download(url(), part, emptyMap()) { done, _ -> progress += done }

        assertEquals(1_000L, total)
        assertArrayEquals(content, part.readBytes())
        assertEquals(400L, progress.first())
        assertEquals(1_000L, progress.last())
        val request = server.takeRequest()
        assertEquals("bytes=400-", request.getHeader("Range"))
        assertEquals("\"v1\"", request.getHeader("If-Range"))
    }

    @Test
    fun `200 on a resume means the file changed, so the part is overwritten`() = runBlocking {
        part.writeBytes(ByteArray(400) { 7 })
        File(part.path + ".etag").writeText("\"old\"")
        server.enqueue(MockResponse().setResponseCode(200).setHeader("ETag", "\"new\"").setBody(body(content)))

        engine.download(url(), part, emptyMap()) { _, _ -> }

        assertArrayEquals(content, part.readBytes())
    }

    @Test
    fun `416 with the same length means the file is already complete`() = runBlocking {
        part.writeBytes(content)
        server.enqueue(MockResponse().setResponseCode(416).setHeader("Content-Range", "bytes */1000"))

        val total = engine.download(url(), part, emptyMap()) { _, _ -> }

        assertEquals(1_000L, total)
        assertArrayEquals(content, part.readBytes())
    }

    @Test
    fun `416 with another length deletes the part and asks for a restart`() {
        part.writeBytes(ByteArray(2_000))
        server.enqueue(MockResponse().setResponseCode(416).setHeader("Content-Range", "bytes */1000"))

        try {
            runBlocking { engine.download(url(), part, emptyMap()) { _, _ -> } }
            fail("expected RestartRequiredException")
        } catch (e: RestartRequiredException) {
            assertFalse(part.exists())
        }
    }

    @Test
    fun `error response is parsed as Problem Details`() {
        server.enqueue(
            MockResponse().setResponseCode(404)
                .setHeader("Content-Type", "application/problem+json")
                .setBody("""{"title":"File not found","status":404,"code":"file_not_found"}"""),
        )

        try {
            runBlocking { engine.download(url(), part, emptyMap()) { _, _ -> } }
            fail("expected ApiException.Http")
        } catch (e: ApiException.Http) {
            assertEquals(404, e.status)
            assertEquals("file_not_found", e.problem?.code)
        }
    }
}
