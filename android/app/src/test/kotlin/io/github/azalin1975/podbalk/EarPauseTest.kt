package io.github.azalin1975.podbalk

import io.github.azalin1975.podbalk.EarPause.Action.NONE
import io.github.azalin1975.podbalk.EarPause.Action.PAUSE
import io.github.azalin1975.podbalk.EarPause.Action.RESUME
import org.junit.Assert.assertEquals
import org.junit.Test

class EarPauseTest {
    private val ear = EarPause()
    private fun at(minutes: Int, count: Int) = ear.update(count, minutes * 60_000L)

    @Test fun pausesAtOnceAndResumesWithBoth() {
        assertEquals(NONE, at(0, 2))
        assertEquals(PAUSE, at(30, 1))
        ear.paused(30 * 60_000L)
        assertEquals(PAUSE, at(31, 0))   // er speelt niets meer, dus paused blijft uit
        assertEquals(NONE, at(32, 1))
        assertEquals(RESUME, at(33, 2))
        assertEquals(RESUME, at(33, 2))  // blijft vragen tot het gelukt is
        ear.forget()
        assertEquals(NONE, at(34, 2))
    }

    @Test fun resumesAfterReconnectingFromCase() {
        at(0, 2); at(1, 0); ear.paused(60_000)
        ear.restart()
        assertEquals(NONE, at(2, 0))
        assertEquals(RESUME, at(3, 2))
    }

    @Test fun doesNotResumeLateOrPauseOnConnecting() {
        at(0, 2); at(1, 1); ear.paused(60_000)
        assertEquals(NONE, at(12, 2))
        ear.restart()
        assertEquals(NONE, at(13, 0))
    }
}
