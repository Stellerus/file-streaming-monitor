package edu.ehu.fsm.domain

import kotlin.math.ceil

/**
 * Current transfer speed as bytes per second over a sliding window (default 3 s), and the remaining time
 * (US-3.2). A window smooths out the jumps of single network reads.
 */
class SpeedEstimator(private val windowMillis: Long = 3_000) {

    private val samples = ArrayDeque<Pair<Long, Long>>() // time in ms to total bytes

    fun add(timeMillis: Long, totalBytes: Long) {
        samples.addLast(timeMillis to totalBytes)
        while (samples.size > 2 && timeMillis - samples.first().first > windowMillis) {
            samples.removeFirst()
        }
    }

    fun bytesPerSecond(): Double? {
        if (samples.size < 2) return null
        val (t0, b0) = samples.first()
        val (t1, b1) = samples.last()
        val elapsed = t1 - t0
        if (elapsed <= 0) return null
        return (b1 - b0) * 1000.0 / elapsed
    }

    /** Seconds until [remainingBytes] are received at the current speed, or null when the speed is unknown or zero. */
    fun etaSeconds(remainingBytes: Long): Long? {
        val speed = bytesPerSecond() ?: return null
        if (speed <= 0.0) return null
        return ceil(remainingBytes / speed).toLong()
    }

    fun reset() = samples.clear()
}
