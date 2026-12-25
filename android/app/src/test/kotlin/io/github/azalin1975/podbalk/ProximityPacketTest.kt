package io.github.azalin1975.podbalk

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** Signalen van echte AirPods 5; het versleutelde deel is vervangen door nullen. */
class ProximityPacketTest {
    private fun packet(hex: String) = (hex.split(" ").map { it.toInt(16).toByte() } + List(16) { 0 }).toByteArray()
    private val bothInEar = packet("07 19 01 30 20 0b 88 8f 13 00 05")
    private val rightSends = packet("07 19 01 30 20 13 88 a5 13 00 05")   // links laadt in het doosje
    private val leftSends = packet("07 19 01 30 20 73 88 95 53 00 05")    // zelfde moment, ander oortje

    @Test fun bothInEar() {
        val p = ProximityPacket.parse(bothInEar)!!
        assertEquals(PodState.AIRPODS_5, p.model)
        assertEquals(Reading(80, false), p.left)
        assertEquals(Reading(80, false), p.right)
        assertNull(p.case.level)
        assertTrue(p.leftInEar && p.rightInEar)
    }

    @Test fun bothSendersDescribeTheSameSituation() {
        val p = ProximityPacket.parse(rightSends)!!
        assertEquals(p, ProximityPacket.parse(leftSends))
        assertEquals(Reading(80, true), p.left)
        assertEquals(Reading(80, false), p.right)
        assertEquals(Reading(50, false), p.case)
        assertFalse(p.leftInEar)
        assertTrue(p.rightInEar)
    }

    @Test fun rejectsOtherData() {
        assertNull(ProximityPacket.parse(byteArrayOf()))
        assertNull(ProximityPacket.parse(byteArrayOf(0x10, 0x05, 1, 2, 3, 4, 5, 6, 7)))
        assertNull(ProximityPacket.parse(bothInEar.copyOf(8)))
    }

    @Test fun caseLevelIsRemembered() {
        val first = PodState().merge(ProximityPacket.parse(rightSends)!!, -50, 1_000)
        val later = first.merge(ProximityPacket.parse(bothInEar)!!, -50, 600_000)
        assertEquals(50, later.case.level)
        assertEquals(1_000, later.caseSeen)
        assertFalse(later.caseIsFresh(600_000))
        val other = later.merge(ProximityPacket.parse(bothInEar)!!.copy(model = 1), -50, 700_000)
        assertNull(other.case.level)
    }

    @Test fun listeningTime() {
        fun time(level: Int?) = PodState(PodState.AIRPODS_5, Reading(level, false), Reading(100, false)).listeningTime()
        assertEquals("5 tot 7 uur", time(100))
        assertEquals("4 tot 5,5 uur", time(80))
        assertEquals("minder dan een half uur", time(0))
        assertNull(PodState(1, Reading(80, false)).listeningTime())
        assertNull(PodState(PodState.AIRPODS_5).listeningTime())
    }

    @Test fun strongestSignalWins() {
        val picker = SignalPicker()
        assertFalse(picker.accept(-95, 0))
        assertTrue(picker.accept(-45, 100_000))
        assertTrue(picker.accept(-68, 101_000))
        assertTrue(picker.accept(-45, 102_000))
        assertFalse(picker.accept(-80, 103_000))
        assertTrue(picker.accept(-80, 130_000))
    }
}
