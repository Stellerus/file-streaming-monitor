package edu.ehu.fsm.domain

import java.util.Locale

/** Human-readable sizes, speeds and times for the transfer panel. */
object Format {

    fun bytes(value: Long): String {
        if (value < 1024) return "$value B"
        val units = listOf("KB", "MB", "GB", "TB")
        var size = value / 1024.0
        var unit = 0
        while (size >= 1024 && unit < units.lastIndex) {
            size /= 1024
            unit++
        }
        return String.format(Locale.US, if (size < 10) "%.1f %s" else "%.0f %s", size, units[unit])
    }

    fun speed(bytesPerSecond: Double?): String =
        if (bytesPerSecond == null) "—" else bytes(bytesPerSecond.toLong()) + "/s"

    fun duration(seconds: Long?): String {
        if (seconds == null || seconds < 0) return "—"
        val h = seconds / 3600
        val m = (seconds % 3600) / 60
        val s = seconds % 60
        return when {
            h > 0 -> String.format(Locale.US, "%d h %02d min", h, m)
            m > 0 -> String.format(Locale.US, "%d min %02d s", m, s)
            else -> "$s s"
        }
    }

    fun percent(done: Long, total: Long?): Int? =
        if (total == null || total <= 0) null else ((done * 100) / total).toInt().coerceIn(0, 100)
}
