package io.github.azalin1975.podbalk

import android.media.AudioAttributes
import android.media.AudioManager
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.shadows.ShadowSystemClock
import java.time.Duration

/** De dienst mag alleen leren terwijl er echt geluisterd wordt. */
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [36])
class LearningTest {
    private val service = Robolectric.buildService(PodService::class.java).create().get()
    private val store = PodStore.get(service)
    private val handle = PodService::class.java.getDeclaredMethod("handle", AapEvent::class.java)
        .apply { isAccessible = true }

    @After fun clean() {
        Direct.set(Direct.State())
        store.update(PodState())
    }

    private fun play(vararg usages: Int) {
        shadowOf(service.getSystemService(AudioManager::class.java)).setActivePlaybackConfigurationsFor(
            usages.map { AudioAttributes.Builder().setUsage(it).build() }, true)
    }

    private fun listen(inEar: Int = 2) {
        store.update(PodState(PodState.AIRPODS_5))
        Direct.set(Direct.State(Direct.Status.CONNECTED, mode = NoiseMode.ANC, inEar = inEar))
        for (level in 90 downTo 84) {
            handle.invoke(service, AapEvent.Battery(Reading(level, false), Reading(95, false), null))
            ShadowSystemClock.advanceBy(Duration.ofMinutes(6))
        }
    }

    @Test fun learnsWhileMusicPlays() {
        play(AudioAttributes.USAGE_MEDIA)
        listen()
        assertEquals(mapOf(NoiseMode.ANC to 6.5), store.state.value.hours)
    }

    @Test fun ignoresSilenceOtherSoundsAndEmptyEars() {
        play()
        listen()
        play(AudioAttributes.USAGE_NOTIFICATION)
        listen()
        play(AudioAttributes.USAGE_MEDIA)
        listen(inEar = 0)
        assertEquals(emptyMap<NoiseMode, Double>(), store.state.value.hours)
    }
}
