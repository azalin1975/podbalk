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
        LowBattery.save(context, LowSettings(enabled = false))
        assertNull(left(5))
        LowBattery.save(context, LowSettings(pods = 0))
        assertNull(left(5))
        LowBattery.save(context, LowSettings(pods = 40))
        assertEquals(40, left(40))
        assertNull(left(39))
        val changed = LowSettings(pods = 45, case = 20)
        LowBattery.save(context, changed)
        assertEquals(changed, LowBattery.settings(context))
        assertEquals(39, left(39))
    }

    /** Eén grens voor beide oortjes, maar elk meldt zich zelf. */
    @Test fun podsWarnSeparately() {
        LowBattery.save(context, LowSettings(pods = 20, case = 0))
        fun update(left: Int, right: Int) = LowBattery.update(context,
            mapOf(Pod.LEFT to Reading(left, false), Pod.RIGHT to Reading(right, false), Pod.CASE to Reading(1, false)), true)
        assertEquals(mapOf(Pod.LEFT to 20), update(20, 30))
        assertEquals(mapOf(Pod.RIGHT to 20), update(15, 20))
    }

    @Test fun keepsHighestOldLimit() {
        val prefs = context.getSharedPreferences("low", 0)
        fun pods(left: Int, right: Int): Int {
            prefs.edit().clear().putInt("LEFT", left).putInt("RIGHT", right).putInt("CASE", 30).commit()
            return LowBattery.settings(context).also { assertEquals(30, it.case) }.pods
        }
        assertEquals(listOf(25, 40, 0), listOf(pods(25, 5), pods(0, 40), pods(0, 0)))
        LowBattery.save(context, LowSettings(pods = 5))
        assertEquals(5, LowBattery.settings(context).pods)
    }

    /** Het doosje meldde 25%; wie de grens dan op 25% zet, krijgt meteen een melding, één keer. */
    @Test fun checksShownLevelsWhenLimitChanges() {
        shadowOf(context).grantPermissions(Manifest.permission.POST_NOTIFICATIONS)
        val manager = context.getSystemService(NotificationManager::class.java)
        fun shown() = shadowOf(manager).allNotifications.map { it.extras.getString(Notification.EXTRA_TEXT) }.also { manager.cancelAll() }
        val now = 1_800_000_000_000
        val state = PodState(left = Reading(20, false), right = Reading(60, false), case = Reading(25, true),
            seen = now - 3_600_000, caseSeen = now - 3_600_000, exact = true)
        LowBattery.changed(context, LowSettings(case = 20), state, now, connected = false)
        assertEquals(emptyList<String>(), shown())
        LowBattery.changed(context, LowSettings(case = 25), state, now, connected = false)
        assertEquals(listOf("Doosje 25%"), shown())
        LowBattery.check(context, null, null, Reading(24, false), exact = true)
        assertEquals(emptyList<String>(), shown())
        LowBattery.changed(context, LowSettings(pods = 25, case = 25), state, now, connected = false)   // oortjes buiten bereik
        assertEquals(emptyList<String>(), shown())
        LowBattery.changed(context, LowSettings(pods = 20, case = 25), state, now, connected = true)
        assertEquals(listOf("Links 20%"), shown())
        LowBattery.changed(context, LowSettings(pods = 20, case = 30), state.copy(caseSeen = now), now, connected = true)   // laadt nu
        assertEquals(emptyList<String>(), shown())
    }

    /** Het gewone signaal meet per 10%, dus daar meldt een grens van 5% al bij 10%. */
    @Test fun coarseSignal() {
        LowBattery.save(context, LowSettings(pods = 5))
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
        val channel = manager.getNotificationChannel(shown.channelId)
        assertNull(channel.sound)
        assertEquals(false, channel.shouldVibrate())
        // Alleen een hoog belang laat hem in beeld springen; zonder eigen groep verdwijnt hij onder de vaste melding.
        assertEquals(NotificationManager.IMPORTANCE_HIGH, channel.importance)
        assertEquals("batterij_laag", shown.group)
        assertEquals(true, LowBattery.allowed(context))
        channel.importance = NotificationManager.IMPORTANCE_NONE
        assertEquals(false, LowBattery.allowed(context))
    }
}
