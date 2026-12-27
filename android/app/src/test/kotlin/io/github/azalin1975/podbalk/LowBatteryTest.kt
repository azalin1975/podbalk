package io.github.azalin1975.podbalk

import android.Manifest
import android.app.Application
import android.app.Notification
import android.app.NotificationManager
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.RuntimeEnvironment
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36], qualifiers = "nl")
class LowBatteryTest {
    private val context: Application = RuntimeEnvironment.getApplication()

    private fun left(level: Int?, charging: Boolean = false, exact: Boolean = true) =
        LowBattery.update(context, mapOf(Pod.LEFT to Reading(level, charging), Pod.RIGHT to null), exact)[Pod.LEFT]

    @Test fun warnsOnceUntilChargedAgain() {
        assertEquals(listOf(null, null, 10, null, null, null, null, null, 9),
            listOf(left(25), left(11), left(10), left(9), left(14), left(8), left(null), left(60, true), left(9)))
    }

    @Test fun neverWhileCharging() = assertNull(left(5, charging = true))

    @Test fun followsSettings() {
        val limits = LowSettings().limits
        LowBattery.save(context, LowSettings(enabled = false))
        assertNull(left(5))
        LowBattery.save(context, LowSettings(limits = limits + (Pod.LEFT to 0)))
        assertNull(left(5))
        LowBattery.save(context, LowSettings(limits = limits + (Pod.LEFT to 40)))
        assertEquals(40, left(40))
        assertNull(left(39))
        val changed = LowSettings(limits = limits + (Pod.LEFT to 45))
        LowBattery.save(context, changed)
        assertEquals(changed, LowBattery.settings(context))
        assertEquals(39, left(39))
    }

    /** Het gewone signaal meet per 10%, dus daar meldt een grens van 5% al bij 10%. */
    @Test fun coarseSignal() {
        LowBattery.save(context, LowSettings(limits = Pod.entries.associateWith { 5 }))
        assertNull(left(10))
        assertEquals(10, left(10, exact = false))
    }

    @Test fun notificationIsSilentAndNamesThePods() {
        shadowOf(context).grantPermissions(Manifest.permission.POST_NOTIFICATIONS)
        LowBattery.check(context, Reading(8, false), Reading(50, false), Reading(10, false), exact = true)
        val manager = context.getSystemService(NotificationManager::class.java)
        val shown = shadowOf(manager).allNotifications.single()
        assertEquals("Batterij bijna leeg", shown.extras.getString(Notification.EXTRA_TITLE))
        assertEquals("Links 8% · Doosje 10%", shown.extras.getString(Notification.EXTRA_TEXT))
        assertNull(manager.getNotificationChannel(shown.channelId).sound)
    }
}
