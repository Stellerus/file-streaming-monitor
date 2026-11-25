package edu.ehu.fsm.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class FormatTest {
    @Test
    fun bytes() {
        assertEquals("512 B", Format.bytes(512))
        assertEquals("1.5 KB", Format.bytes(1536))
        assertEquals("50 MB", Format.bytes(52_428_800))
        assertEquals("2.0 GB", Format.bytes(2_147_483_648))
    }

    @Test
    fun durationAndPercent() {
        assertEquals("45 s", Format.duration(45))
        assertEquals("3 min 05 s", Format.duration(185))
        assertEquals("1 h 02 min", Format.duration(3_720))
        assertEquals("—", Format.duration(null))
        assertEquals(25, Format.percent(250, 1_000))
        assertNull(Format.percent(250, null))
    }
}
