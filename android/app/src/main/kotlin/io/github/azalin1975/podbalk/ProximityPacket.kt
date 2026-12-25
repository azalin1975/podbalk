package io.github.azalin1975.podbalk

/** Stand van één oortje of het doosje; level is null als die niet is meegezonden. */
data class Reading(val level: Int?, val charging: Boolean)

/**
 * Het open deel van het Bluetooth-signaal dat AirPods uitzenden (Apple, type 0x07).
 * Elk oortje zendt zelf uit en beschrijft zichzelf eerst, dus links en rechts kunnen omgedraaid zijn.
 */
data class ProximityPacket(
    val model: Int,
    val left: Reading,
    val right: Reading,
    val case: Reading,
    val leftInEar: Boolean,
    val rightInEar: Boolean,
) {
    companion object {
        const val APPLE = 0x004C
        const val TYPE: Byte = 0x07
        const val LENGTH: Byte = 0x19

        fun parse(data: ByteArray): ProximityPacket? {
            if (data.size < 9 || data[0] != TYPE || data[1] != LENGTH || data[2] != 0x01.toByte()) return null
            fun byte(i: Int) = data[i].toInt() and 0xFF
            val status = byte(5)
            val battery = byte(6)
            val flags = byte(7) shr 4
            val flipped = status and 0x20 == 0
            val senderInCase = status and 0x40 != 0
            // Per 10%; 0..10 is geldig, 15 betekent onbekend.
            fun level(nibble: Int) = nibble.takeIf { it <= 10 }?.times(10)
            fun pod(first: Boolean) = Reading(
                level(if (first) battery shr 4 else battery and 0x0F),
                flags and (if (first) 0b10 else 0b01) != 0,
            )
            val earFlipped = flipped != senderInCase
            return ProximityPacket(
                model = byte(3) or (byte(4) shl 8),
                left = pod(first = flipped),
                right = pod(first = !flipped),
                case = Reading(level(byte(7) and 0x0F), flags and 0b100 != 0),
                leftInEar = status and (if (earFlipped) 0x08 else 0x02) != 0,
                rightInEar = status and (if (earFlipped) 0x02 else 0x08) != 0,
            )
        }
    }
}
