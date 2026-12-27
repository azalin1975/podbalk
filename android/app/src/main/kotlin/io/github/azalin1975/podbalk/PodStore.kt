package io.github.azalin1975.podbalk

import android.bluetooth.le.ScanResult
import android.content.Context
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/** Bewaart de laatste stand op het toestel zelf, zodat app en widget die na een herstart nog hebben. */
class PodStore private constructor(private val context: Context) {
    private val prefs = context.getSharedPreferences("pods", Context.MODE_PRIVATE)
    private val picker = SignalPicker()
    private val mutable = MutableStateFlow(load())
    val state: StateFlow<PodState> = mutable.asStateFlow()

    /** Met de app open kan het signaal van andermans AirPods zijn; een melding komt alleen als de eigen verbonden zijn. */
    @Synchronized
    fun handle(result: ScanResult, connected: Boolean = false) {
        val data = result.scanRecord?.getManufacturerSpecificData(ProximityPacket.APPLE) ?: return
        val packet = ProximityPacket.parse(data) ?: return
        // De rechtstreekse verbinding is nauwkeuriger dan dit signaal.
        if (Direct.state.value.status == Direct.Status.CONNECTED) return
        val now = System.currentTimeMillis()
        if (!picker.accept(result.rssi, now)) return
        update(mutable.value.merge(packet, result.rssi, now))
        if (connected) LowBattery.check(context, packet.left, packet.right, packet.case, exact = false)
    }

    fun update(new: PodState) {
        val old = mutable.value
        mutable.value = new
        // Er komen meerdere signalen per seconde binnen; schrijf alleen als er iets te melden is.
        val changed = old.copy(seen = 0, caseSeen = 0, rssi = 0) != new.copy(seen = 0, caseSeen = 0, rssi = 0)
        if (changed || new.seen - prefs.getLong("seen", 0) > 60_000) {
            save(new)
            PodWidget.updateAll(context, new)
        }
    }

    private fun save(s: PodState) = prefs.edit {
        putInt("model", s.model)
        for ((key, reading) in mapOf("left" to s.left, "right" to s.right, "case" to s.case)) {
            putInt("${key}_level", reading.level ?: -1)
            putBoolean("${key}_charging", reading.charging)
        }
        putBoolean("left_ear", s.leftInEar)
        putBoolean("right_ear", s.rightInEar)
        putLong("seen", s.seen)
        putLong("case_seen", s.caseSeen)
        putInt("rssi", s.rssi)
        putBoolean("exact", s.exact)
        for ((mode, hours) in s.hours) putFloat("hours_${mode.name}", hours.toFloat())
    }

    private fun load(): PodState {
        fun reading(key: String) = Reading(
            prefs.getInt("${key}_level", -1).takeIf { it >= 0 }, prefs.getBoolean("${key}_charging", false))
        return PodState(
            prefs.getInt("model", 0), reading("left"), reading("right"), reading("case"),
            prefs.getBoolean("left_ear", false), prefs.getBoolean("right_ear", false),
            prefs.getLong("seen", 0), prefs.getLong("case_seen", 0), prefs.getInt("rssi", 0),
            prefs.getBoolean("exact", false),
            NoiseMode.entries.mapNotNull { mode ->
                // Via tekst, zodat 5,3 niet als 5,300000190734863 terugkomt.
                prefs.getFloat("hours_${mode.name}", 0f).toString().toDouble()
                    .takeIf { it in UsageMeter.HOURS }?.let { mode to it }
            }.toMap(),
        )
    }

    companion object {
        @Volatile private var instance: PodStore? = null

        fun get(context: Context) = instance ?: synchronized(this) {
            instance ?: PodStore(context.applicationContext).also { instance = it }
        }
    }
}
