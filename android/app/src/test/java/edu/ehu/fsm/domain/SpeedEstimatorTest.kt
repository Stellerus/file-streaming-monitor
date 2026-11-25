package edu.ehu.fsm.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class SpeedEstimatorTest {

    @Test
    fun `speed is unknown until two samples exist`() {
        val estimator = SpeedEstimator()
        assertNull(estimator.bytesPerSecond())
        estimator.add(0, 0)
        assertNull(estimator.bytesPerSecond())
    }

    @Test
    fun `speed is bytes over time inside the window`() {
        val estimator = SpeedEstimator(windowMillis = 3_000)
        estimator.add(0, 0)
        estimator.add(1_000, 1_000_000)
        estimator.add(2_000, 2_000_000)

        assertEquals(1_000_000.0, estimator.bytesPerSecond()!!, 0.001)
    }

    @Test
    fun `old samples leave the window so the speed follows changes`() {
        val estimator = SpeedEstimator(windowMillis = 2_000)
        estimator.add(0, 0)
        estimator.add(1_000, 10_000_000) // fast start
        estimator.add(5_000, 10_400_000)
        estimator.add(6_000, 10_500_000) // now slow: 100 KB/s

        assertEquals(100_000.0, estimator.bytesPerSecond()!!, 0.001)
    }

    @Test
    fun `eta is remaining bytes divided by speed, rounded up`() {
        val estimator = SpeedEstimator()
        estimator.add(0, 0)
        estimator.add(1_000, 300)

        assertEquals(4L, estimator.etaSeconds(1_000)) // 1000 / 300 = 3.33 -> 4
    }

    @Test
    fun `eta is unknown when nothing moves`() {
        val estimator = SpeedEstimator()
        estimator.add(0, 500)
        estimator.add(1_000, 500)

        assertNull(estimator.etaSeconds(1_000))
    }
}
