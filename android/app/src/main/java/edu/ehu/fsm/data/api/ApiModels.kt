package edu.ehu.fsm.data.api

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

/** Models of docs/api/reference/openapi.yaml used by the client. */

@Serializable
data class FileItem(
    val name: String,
    val sizeBytes: Long,
    val contentType: String,
    val modifiedAt: String,
) {
    val isVideo: Boolean get() = contentType.startsWith("video/")
}

@Serializable
data class Health(val status: String)

/** Error body of every failed API call (RFC 9457 Problem Details with a stable [code]). */
@Serializable
data class Problem(
    val type: String? = null,
    val title: String? = null,
    val status: Int? = null,
    val detail: String? = null,
    val code: String? = null,
)

val ApiJson: Json = Json {
    ignoreUnknownKeys = true
    explicitNulls = false
}
