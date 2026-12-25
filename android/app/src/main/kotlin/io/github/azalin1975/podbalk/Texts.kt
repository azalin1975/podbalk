package io.github.azalin1975.podbalk

import android.content.res.Resources
import java.text.NumberFormat

fun Resources.modelName(model: Int): String =
    if (model == PodState.AIRPODS_5) getString(R.string.model_airpods_5) else "AirPods"

/** Bijvoorbeeld "4 tot 5,5 uur"; de invoer is in halve uren. */
fun Resources.listeningTime(halves: IntRange): String {
    val format = NumberFormat.getInstance(configuration.locales[0])
    fun text(value: Int) = format.format(value / 2.0)
    return when {
        halves.last <= 1 -> getString(R.string.less_than_half_hour)
        halves.first == halves.last -> getString(R.string.hours, text(halves.first))
        else -> getString(R.string.hours, getString(R.string.hours_range, text(halves.first), text(halves.last)))
    }
}

/** Bijvoorbeeld "5,3 uur (gemeten)". */
fun Resources.fullCharge(state: PodState, mode: NoiseMode): String {
    val hours = NumberFormat.getInstance(configuration.locales[0]).apply { maximumFractionDigits = 1 }
        .format(state.fullCharge(mode))
    return getString(R.string.with_source, getString(R.string.hours, hours), getString(when {
        mode in state.hours -> R.string.source_measured
        mode == NoiseMode.ANC || mode == NoiseMode.OFF -> R.string.source_apple
        else -> R.string.source_estimate
    }))
}

fun Resources.age(milliseconds: Long): String {
    val minutes = (milliseconds / 60_000).toInt()
    val days = minutes / (24 * 60)
    return when {
        minutes < 2 -> getString(R.string.just_now)
        minutes < 60 -> getString(R.string.minutes_ago, minutes)
        days < 1 -> getString(R.string.hours_ago, minutes / 60)
        else -> getQuantityString(R.plurals.days_ago, days, days)
    }
}
