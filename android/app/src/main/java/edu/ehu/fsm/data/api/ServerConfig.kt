package edu.ehu.fsm.data.api

import okhttp3.HttpUrl

/** Current server address and optional client id, shared by every API call. */
class ServerConfig {
    @Volatile
    var baseUrl: HttpUrl? = null

    /** Sent as X-Client-Id only when the user agreed to share it (consent on the connect screen). */
    @Volatile
    var clientId: String? = null
}
