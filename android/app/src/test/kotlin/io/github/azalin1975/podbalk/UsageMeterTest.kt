package io.github.azalin1975.podbalk

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class UsageMeterTest {
    private val minute = 60_000L
    private fun battery(left: Int?, right: Int? = null, charging: Boolean = false) =
        AapEvent.Battery(left?.let { Reading(it, charging) }, right?.let { Reading(it, false) }, null)

    @Test fun learnsFromUsage() {
        val meter = UsageMeter()
        var hours = 5.0
        // 1% per 3,6 minuten is 6 uur per volle lading.
        for (level in 100 downTo 20)
            meter.sample(NoiseMode.ANC, battery(level, 100), (100 - level) * 216_000L, hours)?.let { hours = it }
        assertEquals(6.0, hours, 0.05)
    }

    @Test fun oneMeasurementCountsForThirtyPercent() {
        val meter = UsageMeter()
        val learned = (90 downTo 84).map { meter.sample(NoiseMode.ANC, battery(it), (90 - it) * 6 * minute, 5.0) }
        assertEquals(listOf(null, null, null, null, null, null, 6.5), learned)   // 0,7 * 5 + 0,3 * 10
    }

    @Test fun interruptionsRestartTheMeasurement() {
        fun learned(interrupt: (UsageMeter) -> Unit): Double? {
            val meter = UsageMeter()
            for (level in 90 downTo 85) assertNull(meter.sample(NoiseMode.ANC, battery(level), (90 - level) * minute, 5.0))
            interrupt(meter)
            return meter.sample(NoiseMode.ANC, battery(84), 600 * minute, 5.0)
        }
        assertEquals(8.0, learned { }!!, 0.0)                                             // begrensd op 15 uur
        assertNull(learned { it.reset() })                                                // pauze
        assertNull(learned { it.sample(NoiseMode.OFF, battery(85), 6 * minute, 7.0) })    // andere modus
        assertNull(learned { it.sample(NoiseMode.ANC, battery(85, 85), 6 * minute, 5.0) })// tweede oortje erbij
        assertNull(learned { it.sample(NoiseMode.ANC, battery(95), 6 * minute, 5.0) })    // tussendoor geladen
        assertNull(learned { it.sample(NoiseMode.ANC, battery(85, charging = true), 6 * minute, 5.0) })
    }

    @Test fun learnedHoursChangeTheEstimate() {
        val state = PodState(PodState.AIRPODS_5, Reading(100, false), hours = mapOf(NoiseMode.ANC to 4.0))
        assertEquals(8..8, state.listeningTime(NoiseMode.ANC))
        assertEquals(10..10, state.listeningTime(NoiseMode.ADAPTIVE))
        assertEquals(8..14, state.listeningTime())
        // Geleerd met alles uit kan onder ANC uitkomen; het bereik blijft oplopend.
        assertEquals(6..10, state.copy(hours = mapOf(NoiseMode.OFF to 3.0)).listeningTime())
    }
}
