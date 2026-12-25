package io.github.azalin1975.podbalk

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

/** Pakketten zoals AirPods 5 ze op Linux stuurden. */
class AapTest {
    private fun hex(text: String) = text.split(" ").map { it.toInt(16).toByte() }.toByteArray()

    @Test fun battery() {
        val event = Aap.parse(hex("04 00 04 00 04 00 03 02 01 63 02 01 04 01 64 01 01 08 01 00 04 01"))
        assertEquals(AapEvent.Battery(Reading(100, true), Reading(99, false), null), event)
        val before = PodState(case = Reading(53, true), caseSeen = 5)
        val after = before.merge(event as AapEvent.Battery, 9)
        assertEquals(Reading(53, false), after.case)
        assertEquals(5, after.caseSeen)
    }

    @Test fun controls() {
        assertEquals(AapEvent.Mode(NoiseMode.TRANSPARENCY), Aap.parse(hex("04 00 04 00 09 00 0d 03 00 00 00")))
        assertEquals(AapEvent.Conversation(false), Aap.parse(hex("04 00 04 00 09 00 28 02 00 00 00")))
        assertEquals(AapEvent.AdaptiveLevel(50), Aap.parse(hex("04 00 04 00 09 00 2e 32 00 00 00")))
        assertEquals(AapEvent.InEar(2), Aap.parse(hex("04 00 04 00 06 00 00 00")))
        assertEquals(AapEvent.InEar(1), Aap.parse(hex("04 00 04 00 06 00 00 02")))
        assertEquals(AapEvent.Speech(true), Aap.parse(hex("04 00 04 00 4b 00 02 00 01 01")))
        assertEquals(AapEvent.Speech(false), Aap.parse(hex("04 00 04 00 4b 00 02 00 01 09")))
        assertArrayEquals(hex("04 00 04 00 09 00 0d 04 00 00 00"), AapCommand.SetMode(NoiseMode.ADAPTIVE).packet)
        assertArrayEquals(hex("04 00 04 00 09 00 28 01 00 00 00"), AapCommand.SetConversation(true).packet)
    }

    @Test fun info() {
        val texts = listOf("AirPods", "A3439", "Apple Inc.", "SERIE", "90.1", "90.1", "1.0.0", "x", "LINKS", "RECHTS")
        val packet = hex("04 00 04 00 1d 00 02 d5 00 04 00") + (texts.joinToString("\u0000") + "\u0000rest").toByteArray()
        assertEquals(AapEvent.Info(texts), Aap.parse(packet))
        Direct.handle(Aap.parse(packet)!!)
        assertEquals("RECHTS", Direct.state.value.info.last().second)
        Direct.set(Direct.State())
    }

    @Test fun keys() {
        val irk = (0..15).joinToString(" ") { "%02x".format(it) }
        val enc = List(16) { "aa" }.joinToString(" ")
        val packet = hex("04 00 04 00 31 00 02 01 00 10 00 $irk 04 00 10 00 $enc")
        val keys = AapEvent.Keys(irk.replace(" ", ""), enc.replace(" ", ""))
        assertEquals(keys, Aap.parse(packet))
        assertEquals("Keys", keys.toString())
        for (size in 0 until packet.size) assertNull(Aap.parse(packet.copyOf(size)))
        assertArrayEquals(hex("04 00 04 00 30 00 05 00"), AapCommand.RequestKeys.packet)
        // Precies wat PodKey.cs op Windows verwacht
        assertEquals("""{"podbalk_sleutel": 1, "irk": "000102030405060708090a0b0c0d0e0f", "enc": "${"aa".repeat(16)}"}""",
            KeyExport.json(keys))
    }

    @Test fun incompletePacketsAreHarmless() {
        val battery = hex("04 00 04 00 04 00 03 02 01 63 02 01 04 01 64 01 01 08 01 00 04 01")
        for (size in 0..battery.size) Aap.parse(battery.copyOf(size))
        assertNull(Aap.parse(hex("01 00 04 00 00 00 01 00")))
        for (op in 0..0x60) for (size in 0..9) Aap.parse(ByteArray(size) { hex("04 00 04 00 00 00 00 00 00")[minOf(it, 8)] }
            .also { if (it.size > 4) it[4] = op.toByte() })
    }

    @Test fun listeningTimeKnowsTheMode() {
        val state = PodState(PodState.AIRPODS_5, Reading(80, false), Reading(80, false))
        assertEquals(8..8, state.listeningTime(NoiseMode.ANC))
        assertEquals(11..11, state.listeningTime(NoiseMode.OFF))
    }
}
