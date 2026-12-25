package io.github.azalin1975.podbalk

import kotlin.math.roundToInt

/** Wat we het laatst van de AirPods weten. Tijden in milliseconden sinds 1970; 0 is nooit. */
data class PodState(
    val model: Int = 0,
    val left: Reading = UNKNOWN,
    val right: Reading = UNKNOWN,
    val case: Reading = UNKNOWN,
    val leftInEar: Boolean = false,
    val rightInEar: Boolean = false,
    val seen: Long = 0,
    val caseSeen: Long = 0,
    val rssi: Int = 0,
    /** Afkomstig van de rechtstreekse verbinding: per 1% in plaats van per 10%. */
    val exact: Boolean = false,
) {
    fun merge(packet: ProximityPacket, rssi: Int, now: Long): PodState {
        val caseKnown = packet.case.level != null
        // Een ander model zijn andere AirPods: dan geldt de oude doosjesstand niet meer.
        val sameModel = packet.model == model
        return PodState(
            model = packet.model,
            left = packet.left,
            right = packet.right,
            case = when {
                caseKnown -> packet.case
                sameModel -> case.copy(charging = false)
                else -> UNKNOWN
            },
            leftInEar = packet.leftInEar,
            rightInEar = packet.rightInEar,
            seen = now,
            caseSeen = if (caseKnown) now else if (sameModel) caseSeen else 0,
            rssi = rssi,
        )
    }

    fun isFresh(now: Long) = seen > 0 && now - seen < FRESH_MS
    fun caseIsFresh(now: Long) = caseSeen > 0 && now - caseSeen < FRESH_MS

    val modelName get() = if (model == AIRPODS_5) "AirPods 5 met draadloos oplaaddoosje" else "AirPods"

    fun merge(battery: AapEvent.Battery, now: Long) = copy(
        left = battery.left ?: left,
        right = battery.right ?: right,
        case = battery.case ?: case.copy(charging = false),
        caseSeen = if (battery.case != null) now else caseSeen,
        seen = now,
        exact = true,
    )

    /**
     * Luistertijd in halve uren. Zonder bekende geluidsmodus een bereik: van Apples cijfer met
     * ruisonderdrukking (5 uur) tot dat met alles uit (7 uur).
     */
    fun listeningTime(mode: NoiseMode? = null): String? {
        if (model != AIRPODS_5) return null
        val level = listOf(left, right).filter { !it.charging }.mapNotNull { it.level }.minOrNull() ?: return null
        val low = (level * (if (mode == NoiseMode.OFF) 7 else 5) / 100.0 * 2).roundToInt()
        val high = (level * (if (mode == null || mode == NoiseMode.OFF) 7 else 5) / 100.0 * 2).roundToInt()
        fun text(halves: Int) = "${halves / 2}" + if (halves % 2 == 1) ",5" else ""
        return when {
            high <= 1 -> "minder dan een half uur"
            low == high -> "${text(low)} uur"
            else -> "${text(low)} tot ${text(high)} uur"
        }
    }

    companion object {
        val UNKNOWN = Reading(null, false)
        const val AIRPODS_5 = 0x2030
        const val FRESH_MS = 3 * 60_000L
    }
}

fun age(milliseconds: Long): String {
    val minutes = milliseconds / 60_000
    return when {
        minutes < 2 -> "zojuist"
        minutes < 60 -> "$minutes min geleden"
        minutes < 24 * 60 -> "${minutes / 60} uur geleden"
        minutes < 48 * 60 -> "1 dag geleden"
        else -> "${minutes / (24 * 60)} dagen geleden"
    }
}

/** Kiest tussen signalen: de sterkste zender wint, tenzij die een tijdje stil is. */
class SignalPicker {
    private var rssi = Int.MIN_VALUE
    private var time = 0L

    fun accept(newRssi: Int, now: Long): Boolean {
        if (newRssi < MIN_RSSI) return false
        // Beide oortjes zenden uit met iets andere sterkte; die marge laten we toe.
        if (now - time < HOLD_MS && newRssi < rssi - MARGIN) return false
        rssi = newRssi
        time = now
        return true
    }

    private companion object {
        const val MIN_RSSI = -85
        const val MARGIN = 25
        const val HOLD_MS = 20_000L
    }
}
