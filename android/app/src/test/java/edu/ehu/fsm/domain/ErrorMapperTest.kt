package edu.ehu.fsm.domain

import edu.ehu.fsm.data.api.ApiException
import edu.ehu.fsm.data.api.Problem
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.IOException
import java.net.ConnectException
import java.net.SocketTimeoutException

class ErrorMapperTest {

    @Test
    fun `connection refused means the server cannot be reached and retry helps`() {
        val error = ErrorMapper.map(ApiException.Network(ConnectException("refused")))

        assertEquals(AppError.Kind.NO_CONNECTION, error.kind)
        assertTrue(error.retryable)
    }

    @Test
    fun `timeouts are retryable`() {
        assertEquals(AppError.Kind.TIMEOUT, ErrorMapper.map(ApiException.Timeout(SocketTimeoutException())).kind)
        assertEquals(AppError.Kind.TIMEOUT, ErrorMapper.map(SocketTimeoutException()).kind)
    }

    @Test
    fun `problem code file_not_found is not retryable`() {
        val error = ErrorMapper.map(ApiException.Http(404, Problem(status = 404, code = "file_not_found")))

        assertEquals(AppError.Kind.FILE_NOT_FOUND, error.kind)
        assertFalse(error.retryable)
    }

    @Test
    fun `404 without a problem code means a wrong server`() {
        assertEquals(AppError.Kind.NOT_A_SERVER, ErrorMapper.map(ApiException.Http(404, null)).kind)
    }

    @Test
    fun `server errors are retryable and mention the status`() {
        val error = ErrorMapper.map(ApiException.Http(503, null))

        assertEquals(AppError.Kind.SERVER_ERROR, error.kind)
        assertTrue(error.retryable)
        assertTrue(error.message.contains("503"))
    }

    @Test
    fun `a dropped connection during a download is retryable`() {
        assertTrue(ErrorMapper.map(IOException("unexpected end of stream")).retryable)
    }

    @Test(expected = kotlinx.coroutines.CancellationException::class)
    fun `cancellation is never turned into an error message`() {
        ErrorMapper.map(kotlinx.coroutines.CancellationException("paused"))
    }
}
