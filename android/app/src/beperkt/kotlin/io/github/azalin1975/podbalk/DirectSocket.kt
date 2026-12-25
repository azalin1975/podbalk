package io.github.azalin1975.podbalk

import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothSocket

/** De beperkte versie gebruikt alleen officiële Android-functies en kan dus niet rechtstreeks verbinden. */
object DirectSocket {
    const val AVAILABLE = false
    fun create(device: BluetoothDevice): BluetoothSocket = throw UnsupportedOperationException(device.address)
}
