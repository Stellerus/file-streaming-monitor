package edu.ehu.fsm.data.api

/** Every failure of an API call is one of these; [edu.ehu.fsm.domain.ErrorMapper] turns them into user messages. */
sealed class ApiException(message: String, cause: Throwable? = null) : Exception(message, cause) {

    /** The server answered with an error status; [problem] is the parsed Problem Details body, if any. */
    class Http(val status: Int, val problem: Problem?) :
        ApiException("HTTP $status ${problem?.code.orEmpty()}".trim())

    /** No connection, connection refused or dropped. */
    class Network(cause: Throwable) : ApiException("Network error: ${cause.message}", cause)

    /** The server did not answer in time. */
    class Timeout(cause: Throwable) : ApiException("Timeout: ${cause.message}", cause)

    /** The answer is not what the API specification describes (wrong server or broken body). */
    class InvalidResponse(message: String, cause: Throwable? = null) : ApiException(message, cause)
}
