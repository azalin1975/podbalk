package io.github.azalin1975.podbalk

/** Apples accessoireprotocol (AAP), zoals ook podbalkd.py op Linux het gebruikt. */
enum class NoiseMode(val code: Int, val label: Int, val fullName: Int, val icon: Int) {
    OFF(1, R.string.mode_off, R.string.mode_off, R.drawable.ic_mode_off),
    ANC(2, R.string.mode_anc, R.string.mode_anc_full, R.drawable.ic_mode_anc),
    TRANSPARENCY(3, R.string.mode_transparency, R.string.mode_transparency_full, R.drawable.ic_mode_transparency),
    ADAPTIVE(4, R.string.mode_adaptive, R.string.mode_adaptive, R.drawable.ic_mode_adaptive),
}

sealed interface AapEvent {
    /** null betekent: niet bereikbaar, bijvoorbeeld het doosje als er geen oortje in ligt. */
    data class Battery(val left: Reading?, val right: Reading?, val case: Reading?) : AapEvent
    data class InEar(val count: Int) : AapEvent
    data class Mode(val mode: NoiseMode) : AapEvent
    data class Conversation(val on: Boolean) : AapEvent
    data class AdaptiveLevel(val level: Int) : AapEvent
    data class Speech(val speaking: Boolean) : AapEvent
    data class Info(val texts: List<String>) : AapEvent
    /** Hexadecimaal: irk herkent het wisselende Bluetooth-adres, enc ontsleutelt de batterij in het signaal. */
    data class Keys(val irk: String, val enc: String) : AapEvent {
        override fun toString() = "Keys"   // nooit in een logboek
    }
}

sealed interface AapCommand {
    val packet: ByteArray

    data class SetMode(val mode: NoiseMode) : AapCommand {
        override val packet get() = Aap.control(Aap.MODE, mode.code)
    }
    data class SetConversation(val on: Boolean) : AapCommand {
        override val packet get() = Aap.control(Aap.CONVERSATION, if (on) 1 else 2)
    }
    data object RequestKeys : AapCommand {
        override val packet get() = Aap.KEYS
    }
    data class SetAdaptiveLevel(val level: Int) : AapCommand {
        override val packet get() = Aap.control(Aap.ADAPTIVE_LEVEL, level)
    }
}

object Aap {
    const val MODE = 0x0D
    const val CONVERSATION = 0x28
    const val ADAPTIVE_LEVEL = 0x2E

    val HANDSHAKE = bytes(0, 0, 4, 0, 1, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0)
    val FEATURES = bytes(4, 0, 4, 0, 0x4D, 0, 0xFF, 0, 0, 0, 0, 0, 0, 0)
    val NOTIFICATIONS = bytes(4, 0, 4, 0, 0x0F, 0, 0xFF, 0xFF, 0xFF, 0xFF)

    /** Vraagt soort 1 (irk) en 4 (enc). */
    val KEYS = bytes(4, 0, 4, 0, 0x30, 0, 5, 0)

    private fun bytes(vararg values: Int) = ByteArray(values.size) { values[it].toByte() }

    fun control(id: Int, value: Int) = bytes(4, 0, 4, 0, 9, 0, id, value, 0, 0, 0)

    fun parse(packet: ByteArray): AapEvent? {
        fun byte(i: Int) = packet[i].toInt() and 0xFF
        if (packet.size < 8 || byte(0) != 4 || byte(1) != 0 || byte(2) != 4 || byte(3) != 0) return null
        return when (byte(4) or (byte(5) shl 8)) {
            0x04 -> {
                val readings = HashMap<Int, Reading>()
                for (i in 0 until byte(6)) {
                    val at = 7 + i * 5
                    if (at + 5 > packet.size) break
                    // status: 1 = laadt, 2 = laadt niet, 4 = niet bereikbaar
                    val status = byte(at + 3)
                    if (status in 1..2 && byte(at + 2) <= 100) readings[byte(at)] = Reading(byte(at + 2), status == 1)
                }
                AapEvent.Battery(readings[4], readings[2], readings[8])
            }
            0x06 -> AapEvent.InEar((6..7).count { byte(it) == 0 })
            0x09 -> when (byte(6)) {
                MODE -> NoiseMode.entries.find { it.code == byte(7) }?.let { AapEvent.Mode(it) }
                CONVERSATION -> AapEvent.Conversation(byte(7) == 1)
                ADAPTIVE_LEVEL -> AapEvent.AdaptiveLevel(byte(7))
                else -> null
            }
            0x4B -> if (packet.size > 9) AapEvent.Speech(byte(9) <= 2) else null
            // 5 bytes kop, daarna teksten die elk met een nulbyte eindigen
            0x1D -> AapEvent.Info(String(packet, 6, packet.size - 6, Charsets.ISO_8859_1).drop(5)
                .split('\u0000').take(10).map { String(it.toByteArray(Charsets.ISO_8859_1), Charsets.UTF_8) })
            0x31 -> {
                // aantal, en per sleutel: soort, 0, lengte, 0 en de sleutel zelf
                val keys = HashMap<Int, String>()
                var at = 7
                repeat(byte(6)) {
                    if (at + 4 > packet.size) return@repeat
                    val end = at + 4 + byte(at + 2)
                    if (end <= packet.size && end - at == 20) keys[byte(at)] = packet.copyOfRange(at + 4, end).toHexString()
                    at = end
                }
                keys[1]?.let { irk -> keys[4]?.let { enc -> AapEvent.Keys(irk, enc) } }
            }
            else -> null
        }
    }
}
