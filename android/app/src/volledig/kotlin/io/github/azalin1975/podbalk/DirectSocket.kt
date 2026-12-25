package io.github.azalin1975.podbalk

import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothSocket
import org.lsposed.hiddenapibypass.HiddenApiBypass
import org.lsposed.hiddenapibypass.LSPass
import java.lang.reflect.InvocationTargetException

/**
 * Opent het kanaal van Apples accessoireprotocol. Android heeft daar geen officiële functie voor:
 * BluetoothSocketSettings staat alleen PSM 128 t/m 255 toe. De functie hieronder is verborgen en kan
 * in een volgende Android-versie verdwijnen.
 */
object DirectSocket {
    const val AVAILABLE = true
    private const val PSM = 0x1001

    fun create(device: BluetoothDevice): BluetoothSocket {
        val type = BluetoothDevice::class.java
        return try {
            HiddenApiBypass.invoke(type, device, "createL2capSocket", PSM)
        } catch (first: Throwable) {
            try {
                LSPass.invoke(type, device, "createL2capSocket", PSM)
            } catch (second: Throwable) {
                val cause = (second as? InvocationTargetException)?.targetException ?: second
                cause.addSuppressed(first)
                throw UnsupportedOperationException(cause.toString(), cause)
            }
        } as BluetoothSocket
    }
}
