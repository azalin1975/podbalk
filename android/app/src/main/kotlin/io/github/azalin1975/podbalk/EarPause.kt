package io.github.azalin1975.podbalk

import android.content.Context
import androidx.core.content.edit

/**
 * Beslist wanneer de muziek pauzeert of verdergaat, op basis van het aantal oortjes in het oor.
 * De AirPods melden elke verandering precies één keer, dus die telt meteen. Gelijk aan EarPause.cs op Windows.
 */
class EarPause {
    enum class Action { NONE, PAUSE, RESUME }

    private var count: Int? = null
    private var before = 0
    private var resumeAt = 0
    private var pausedAt: Long? = null

    /** Een nieuwe verbinding: wat er daarvoor gold, zegt niets over nu. Wat er gepauzeerd is, blijft staan. */
    @Synchronized
    fun restart() { count = null }

    /** @param now looptijd in milliseconden, die ook in de slaapstand doortelt */
    @Synchronized
    fun update(inEar: Int, now: Long): Action {
        val previous = count
        count = inEar
        if (previous != null && inEar < previous) {
            before = previous
            return Action.PAUSE
        }
        val waiting = pausedAt?.let { now - it < PATIENCE } == true
        return if (waiting && inEar >= resumeAt) Action.RESUME else Action.NONE
    }

    /** Er is echt iets gepauzeerd; pas dan valt er later iets te hervatten. */
    @Synchronized
    fun paused(now: Long) {
        resumeAt = before
        pausedAt = now
    }

    @Synchronized
    fun forget() { pausedAt = null }

    companion object {
        /** Daarna begint de muziek niet meer vanzelf. */
        private const val PATIENCE = 10 * 60_000L
        private const val SETTING = "ear_pause"

        /** Overleeft de dienst: die stopt als de AirPods in het doosje gaan. */
        val current = EarPause()

        private fun prefs(context: Context) = context.getSharedPreferences("app", Context.MODE_PRIVATE)
        fun enabled(context: Context) = prefs(context).getBoolean(SETTING, true)
        fun enable(context: Context, on: Boolean) {
            prefs(context).edit { putBoolean(SETTING, on) }
            current.forget()
        }
    }
}
