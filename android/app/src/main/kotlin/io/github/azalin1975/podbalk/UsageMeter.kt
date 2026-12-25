package io.github.azalin1975.podbalk

import kotlin.math.roundToInt

/** Leert per geluidsmodus hoeveel uur een volle lading meegaat, net als Usage in podbalkd.py. */
class UsageMeter {
    private data class Key(val mode: NoiseMode, val left: Boolean, val right: Boolean)
    private data class Point(val time: Long, val level: Int)

    private var key: Key? = null
    private var last = 0
    private var start: Point? = null

    /** Na een pauze of onderbreking telt de verstreken tijd niet mee. */
    @Synchronized
    fun reset() {
        key = null
        start = null
    }

    /**
     * Verwerkt een batterijstand tijdens het luisteren; tijd in milliseconden.
     * Geeft de nieuwe uren per volle lading als er iets geleerd is, anders null.
     */
    @Synchronized
    fun sample(mode: NoiseMode, battery: AapEvent.Battery, now: Long, known: Double): Double? {
        val left = battery.left?.takeIf { !it.charging }?.level
        val right = battery.right?.takeIf { !it.charging }?.level
        val lowest = listOfNotNull(left, right).minOrNull() ?: return null.also { reset() }
        val current = Key(mode, left != null, right != null)
        if (current != key || lowest > last) {
            key = current
            last = lowest
            start = null
            return null
        }
        if (lowest == last) return null
        last = lowest
        // Begin te meten op het moment dat de stand net een procent is gezakt.
        val from = start ?: return null.also { start = Point(now, lowest) }
        val drop = from.level - lowest
        if (drop < LEARN_DROP) return null
        start = Point(now, lowest)
        val measured = ((now - from.time) / 3_600_000.0 * 100 / drop).coerceIn(HOURS)
        return ((known * 0.7 + measured * 0.3) * 100).roundToInt() / 100.0
    }

    companion object {
        /** Procentpunten verbruik per meting. */
        private const val LEARN_DROP = 5
        val HOURS = 1.0..15.0
    }
}
