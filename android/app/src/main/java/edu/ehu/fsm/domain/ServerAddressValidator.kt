package edu.ehu.fsm.domain

import okhttp3.HttpUrl

/** Validation of the server address form field (connect screen). Pure Kotlin, unit-tested. */
object ServerAddressValidator {

    sealed interface Result {
        data class Valid(val url: HttpUrl) : Result
        data class Invalid(val reason: Reason) : Result
    }

    enum class Reason(val message: String) {
        EMPTY("Enter the server address, for example 192.168.1.20:8080."),
        BAD_SCHEME("Only http:// and https:// addresses are supported."),
        BAD_HOST("Enter a valid host name or IP address."),
        BAD_PORT("The port must be a number from 1 to 65535."),
        HAS_PATH("Enter only the address and port, without a path."),
    }

    private val hostLabel = Regex("^[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?$")

    fun validate(input: String): Result {
        val text = input.trim()
        if (text.isEmpty()) return Result.Invalid(Reason.EMPTY)

        val scheme: String
        val rest: String
        if (text.contains("://")) {
            scheme = text.substringBefore("://").lowercase()
            rest = text.substringAfter("://")
        } else {
            scheme = "http"
            rest = text
        }
        if (scheme != "http" && scheme != "https") return Result.Invalid(Reason.BAD_SCHEME)

        val hostPort = rest.substringBefore('/')
        val path = rest.substring(hostPort.length)
        if (path.isNotEmpty() && path != "/") return Result.Invalid(Reason.HAS_PATH)

        val host = hostPort.substringBefore(':')
        if (!isValidHost(host)) return Result.Invalid(Reason.BAD_HOST)

        val portText = if (hostPort.contains(':')) hostPort.substringAfter(':') else null
        val port = when {
            portText == null -> if (scheme == "https") 443 else 80
            portText.isEmpty() || portText.any { !it.isDigit() } || portText.length > 5 -> null
            else -> portText.toInt().takeIf { it in 1..65535 }
        } ?: return Result.Invalid(Reason.BAD_PORT)

        val url = HttpUrl.Builder().scheme(scheme).host(host).port(port).build()
        return Result.Valid(url)
    }

    private fun isValidHost(host: String): Boolean {
        if (host.isEmpty() || host.length > 253) return false
        val labels = host.split('.')
        if (labels.all { label -> label.isNotEmpty() && label.all { it.isDigit() } }) {
            return labels.size == 4 && labels.all { it.length <= 3 && it.toInt() in 0..255 }
        }
        return labels.all { hostLabel.matches(it) }
    }
}
