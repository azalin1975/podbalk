package io.github.azalin1975.podbalk

import android.Manifest
import android.annotation.SuppressLint
import android.app.PendingIntent
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothProfile
import android.bluetooth.le.BluetoothLeScanner
import android.bluetooth.le.ScanCallback
import android.bluetooth.le.ScanFilter
import android.bluetooth.le.ScanResult
import android.bluetooth.le.ScanSettings
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.os.ParcelUuid
import android.util.Log
import androidx.core.content.IntentCompat

/**
 * Luistert naar het signaal van de AirPods. Met de app open continu; op de achtergrond alleen
 * zolang de AirPods met deze telefoon verbonden zijn, zuinig en zonder permanente melding.
 */
@SuppressLint("MissingPermission")   // elke aanroep loopt via scanner(), die de rechten controleert
object Scanner {
    val PERMISSIONS = arrayOf(Manifest.permission.BLUETOOTH_SCAN, Manifest.permission.BLUETOOTH_CONNECT)
    /** Zonder deze werkt alles, maar zie je de melding met batterij en geluidsmodi niet. */
    val OPTIONAL_PERMISSIONS = if (DirectSocket.AVAILABLE && Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU)
        arrayOf(Manifest.permission.POST_NOTIFICATIONS) else emptyArray()
    private const val TAG = "Podbalk"
    private val AIRPODS_SERVICE = ParcelUuid.fromString("74ec2172-0bad-4d01-8f77-997b2be0722a")

    private val filters = listOf(
        ScanFilter.Builder().setManufacturerData(
            ProximityPacket.APPLE,
            byteArrayOf(ProximityPacket.TYPE, ProximityPacket.LENGTH),
            byteArrayOf(-1, -1),
        ).build(),
    )

    fun allowed(context: Context) = PERMISSIONS.all {
        context.checkSelfPermission(it) == PackageManager.PERMISSION_GRANTED
    }

    fun adapter(context: Context): BluetoothAdapter? =
        context.getSystemService(BluetoothManager::class.java)?.adapter

    private fun scanner(context: Context): BluetoothLeScanner? =
        if (allowed(context)) adapter(context)?.takeIf { it.isEnabled }?.bluetoothLeScanner else null

    fun startForeground(context: Context, callback: ScanCallback) {
        val settings = ScanSettings.Builder().setScanMode(ScanSettings.SCAN_MODE_LOW_LATENCY).build()
        guarded { scanner(context)?.startScan(filters, settings, callback) }
    }

    fun stopForeground(context: Context, callback: ScanCallback) =
        guarded { scanner(context)?.stopScan(callback) }

    fun startBackground(context: Context) = guarded {
        val scanner = scanner(context) ?: return@guarded
        val batching = adapter(context)?.isOffloadedScanBatchingSupported == true
        val settings = ScanSettings.Builder()
            .setScanMode(ScanSettings.SCAN_MODE_LOW_POWER)
            .setReportDelay(if (batching) 30_000 else 0)
            .build()
        scanner.stopScan(pendingIntent(context))
        val code = scanner.startScan(filters, settings, pendingIntent(context))
        if (code != 0) Log.w(TAG, "achtergrondscan niet gestart: $code")
    }

    /** Volgt verbonden AirPods: rechtstreeks als dat kan, anders via het Bluetooth-signaal. */
    fun follow(context: Context, device: BluetoothDevice) {
        if (!PodService.start(context, device)) startBackground(context)
    }

    /** Voor als de AirPods al verbonden waren toen de app werd geopend; daarna meldt Android het zelf. */
    fun followIfConnected(context: Context) = guarded {
        if (!allowed(context)) return@guarded
        val app = context.applicationContext
        val adapter = adapter(app) ?: return@guarded
        adapter.getProfileProxy(app, object : BluetoothProfile.ServiceListener {
            override fun onServiceConnected(profile: Int, proxy: BluetoothProfile) {
                guarded { proxy.connectedDevices.firstOrNull(::isAirPods)?.let { follow(app, it) } }
                adapter.closeProfileProxy(profile, proxy)
            }

            override fun onServiceDisconnected(profile: Int) = Unit
        }, BluetoothProfile.A2DP)
    }

    fun isAirPods(device: BluetoothDevice?) = device?.uuids?.contains(AIRPODS_SERVICE) == true

    fun stopBackground(context: Context) =
        guarded { scanner(context)?.stopScan(pendingIntent(context)) }

    // Moet aanpasbaar zijn: Android voegt de scanresultaten aan de intent toe.
    private fun pendingIntent(context: Context) = PendingIntent.getBroadcast(
        context, 0, Intent(context, ScanReceiver::class.java),
        PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_MUTABLE,
    )

    /** Bluetooth of rechten kunnen net tussen controle en aanroep wegvallen. */
    private inline fun guarded(action: () -> Unit) {
        try {
            action()
        } catch (e: SecurityException) {
            Log.w(TAG, "geen Bluetooth-rechten", e)
        } catch (e: IllegalStateException) {
            Log.w(TAG, "Bluetooth staat uit", e)
        }
    }
}

class ScanReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val results = IntentCompat.getParcelableArrayListExtra(
            intent, BluetoothLeScanner.EXTRA_LIST_SCAN_RESULT, ScanResult::class.java) ?: return
        val store = PodStore.get(context)
        results.sortedBy { it.timestampNanos }.takeLast(10).forEach(store::handle)
    }
}

class ConnectionReceiver : BroadcastReceiver() {
    @SuppressLint("MissingPermission")
    override fun onReceive(context: Context, intent: Intent) {
        if (!Scanner.allowed(context)) return
        val device = IntentCompat.getParcelableExtra(intent, BluetoothDevice.EXTRA_DEVICE, BluetoothDevice::class.java)
        if (!Scanner.isAirPods(device)) return
        // De zuinige LE-verbinding kan los van de audioverbinding wegvallen; die negeren we.
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU &&
            intent.getIntExtra(BluetoothDevice.EXTRA_TRANSPORT, BluetoothDevice.TRANSPORT_BREDR) ==
            BluetoothDevice.TRANSPORT_LE) return
        when (intent.action) {
            BluetoothDevice.ACTION_ACL_CONNECTED -> device?.let { Scanner.follow(context, it) }
            // Het geluid kan ook later pas verbonden worden dan Bluetooth zelf.
            in AudioLink.ACTIONS ->
                if (intent.getIntExtra(BluetoothProfile.EXTRA_STATE, 0) == BluetoothProfile.STATE_CONNECTED)
                    device?.let { Scanner.follow(context, it) }
            BluetoothDevice.ACTION_ACL_DISCONNECTED -> {
                PodService.stop(context)
                Scanner.stopBackground(context)
            }
        }
    }
}
