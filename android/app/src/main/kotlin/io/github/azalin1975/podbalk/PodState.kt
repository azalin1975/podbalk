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
    /** Gemeten uren per volle lading; alleen modi waarvoor al iets geleerd is. */
    val hours: Map<NoiseMode, Double> = emptyMap(),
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
            hours = hours,
        )
    }

    fun isFresh(now: Long) = seen > 0 && now - seen < FRESH_MS
    fun caseIsFresh(now: Long) = caseSeen > 0 && now - caseSeen < FRESH_MS

    fun merge(battery: AapEvent.Battery, now: Long) = copy(
        left = battery.left ?: left,
        right = battery.right ?: right,
        case = battery.case ?: case.copy(charging = false),
        caseSeen = if (battery.case != null) now else caseSeen,
        seen = now,
        exact = true,
    )

    /** Uren per volle lading: gemeten, of anders Apples cijfer. Voor transparantie en adaptief geldt dat met ANC. */
    fun fullCharge(mode: NoiseMode) = hours[mode] ?: if (mode == NoiseMode.OFF) 7.0 else 5.0

    /** Luistertijd in halve uren, van en tot. Zonder bekende geluidsmodus een bereik: van ANC tot alles uit. */
    fun listeningTime(mode: NoiseMode? = null): IntRange? {
        if (model != AIRPODS_5) return null
        val level = listOf(left, right).filter { !it.charging }.mapNotNull { it.level }.minOrNull() ?: return null
        val times = (if (mode != null) listOf(mode) else listOf(NoiseMode.ANC, NoiseMode.OFF))
            .map { (level * fullCharge(it) / 100 * 2).roundToInt() }
        return times.min()..times.max()
    }

    companion object {
        val UNKNOWN = Reading(null, false)
        const val AIRPODS_5 = 0x2030
        const val FRESH_MS = 3 * 60_000L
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
