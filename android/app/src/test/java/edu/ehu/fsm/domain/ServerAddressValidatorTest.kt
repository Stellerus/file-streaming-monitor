package edu.ehu.fsm.domain

import edu.ehu.fsm.domain.ServerAddressValidator.Reason
import edu.ehu.fsm.domain.ServerAddressValidator.Result
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class ServerAddressValidatorTest {

    private fun valid(input: String): String {
        val result = ServerAddressValidator.validate(input)
        assertTrue("expected valid: $input, got $result", result is Result.Valid)
        return (result as Result.Valid).url.toString()
    }

    private fun reason(input: String): Reason {
        val result = ServerAddressValidator.validate(input)
        assertTrue("expected invalid: $input", result is Result.Invalid)
        return (result as Result.Invalid).reason
    }

    @Test
    fun `host and port without scheme become an http url`() {
        assertEquals("http://192.168.1.20:8080/", valid("192.168.1.20:8080"))
        assertEquals("http://10.0.2.2:8080/", valid("  10.0.2.2:8080  "))
    }

    @Test
    fun `scheme, host names and default ports are accepted`() {
        assertEquals("https://files.example.org/", valid("https://files.example.org"))
        assertEquals("http://localhost:8080/", valid("http://localhost:8080/"))
        assertEquals("http://server/", valid("server"))
    }

    @Test
    fun `empty input asks for an address`() {
        assertEquals(Reason.EMPTY, reason(""))
        assertEquals(Reason.EMPTY, reason("   "))
    }

    @Test
    fun `unsupported scheme is rejected`() {
        assertEquals(Reason.BAD_SCHEME, reason("ftp://server:21"))
    }

    @Test
    fun `invalid hosts are rejected`() {
        assertEquals(Reason.BAD_HOST, reason("http://:8080"))
        assertEquals(Reason.BAD_HOST, reason("300.1.1.1:8080"))
        assertEquals(Reason.BAD_HOST, reason("my_server:8080"))
        assertEquals(Reason.BAD_HOST, reason("-bad.example:8080"))
    }

    @Test
    fun `port must be a number from 1 to 65535`() {
        assertEquals(Reason.BAD_PORT, reason("server:0"))
        assertEquals(Reason.BAD_PORT, reason("server:65536"))
        assertEquals(Reason.BAD_PORT, reason("server:80a"))
        assertEquals(Reason.BAD_PORT, reason("server:"))
    }

    @Test
    fun `a path is not allowed`() {
        assertEquals(Reason.HAS_PATH, reason("server:8080/api/files"))
    }
}
