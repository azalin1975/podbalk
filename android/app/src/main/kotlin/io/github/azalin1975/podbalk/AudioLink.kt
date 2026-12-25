package io.github.azalin1975.podbalk

import android.annotation.SuppressLint
import android.bluetooth.BluetoothA2dp
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothHeadset
import android.bluetooth.BluetoothProfile
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import androidx.core.content.ContextCompat
import androidx.core.content.IntentCompat
import kotlinx.coroutines.delay
import kotlinx.coroutines.withTimeoutOrNull
import java.util.concurrent.ConcurrentHashMap

/**
 * Weet of Android zelf geluid of gesprekken naar de AirPods heeft lopen. Podbalk mag alleen dan verbinden: een eigen
 * poging zou de AirPods bij een ander apparaat weghalen, en een open kanaal zou ze hier vasthouden.
 *
 * @param onReleased Android laat de AirPods los; sluit dan meteen de rechtstreekse verbinding
 */
@SuppressLint("MissingPermission")   // de dienst start alleen met het recht; valt het weg, dan is er geen verbinding
class AudioLink(private val context: Context, private val device: BluetoothDevice, private val onReleased: () -> Unit) {
    private val adapter = Scanner.adapter(context)
    private val proxies = ConcurrentHashMap<Int, BluetoothProfile>()
    private val listener = object : BluetoothProfile.ServiceListener {
        override fun onServiceConnected(profile: Int, proxy: BluetoothProfile) { proxies[profile] = proxy }
        override fun onServiceDisconnected(profile: Int) { proxies.remove(profile) }
    }
    private val receiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            if (intent.action == BluetoothAdapter.ACTION_STATE_CHANGED) {
                if (intent.getIntExtra(BluetoothAdapter.EXTRA_STATE, 0) != BluetoothAdapter.STATE_ON) onReleased()
                return
            }
            val changed = IntentCompat.getParcelableExtra(intent, BluetoothDevice.EXTRA_DEVICE, BluetoothDevice::class.java)
            if (changed == device && !connected()) onReleased()
        }
    }

    init {
        for (profile in PROFILES) adapter?.getProfileProxy(context, listener, profile)
        val filter = IntentFilter(BluetoothAdapter.ACTION_STATE_CHANGED)
        ACTIONS.forEach(filter::addAction)
        // Bluetooth is een eigen systeemapp; alleen die kan deze berichten sturen.
        ContextCompat.registerReceiver(context, receiver, filter, ContextCompat.RECEIVER_EXPORTED)
    }

    fun connected() = adapter?.isEnabled == true && proxies.values.any {
        try {
            it.getConnectionState(device) == BluetoothProfile.STATE_CONNECTED
        } catch (_: SecurityException) { false }
    }

    /** De audioverbinding komt vaak net na de Bluetooth-verbinding. Komt zij niet, dan hoort Podbalk er ook niet te zijn. */
    suspend fun await(): Boolean = withTimeoutOrNull(PATIENCE) {
        while (!connected()) delay(500)
        true
    } ?: false

    fun close() {
        context.unregisterReceiver(receiver)
        for ((profile, proxy) in proxies) adapter?.closeProfileProxy(profile, proxy)
        proxies.clear()
    }

    companion object {
        private const val PATIENCE = 20_000L
        private val PROFILES = listOf(BluetoothProfile.A2DP, BluetoothProfile.HEADSET)
        val ACTIONS = listOf(BluetoothA2dp.ACTION_CONNECTION_STATE_CHANGED, BluetoothHeadset.ACTION_CONNECTION_STATE_CHANGED)
    }
}
