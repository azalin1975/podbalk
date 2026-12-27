package io.github.azalin1975.podbalk

import android.annotation.SuppressLint
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Card
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.core.content.edit

enum class Pod(val label: Int) { LEFT(R.string.left), RIGHT(R.string.right), CASE(R.string.case_name) }

/** Grenzen in procenten, één voor beide oortjes en één voor het doosje; 0 is geen melding. */
data class LowSettings(val enabled: Boolean = true, val pods: Int = DEFAULT, val case: Int = DEFAULT) {
    fun limit(pod: Pod) = if (pod == Pod.CASE) case else pods

    companion object {
        const val DEFAULT = 10
        val CHOICES = listOf(0, 5, 10, 15, 20, 25, 30, 40, 50)
    }
}

/** Meldt per oortje en voor het doosje één keer dat de batterij bijna leeg is. */
object LowBattery {
    private const val CHANNEL = "batterij_laag"
    /** Van 0.8.0 tot en met 0.8.2; het belang van een bestaand kanaal kan een app niet meer verhogen. */
    private const val OLD_CHANNEL = "batterij"
    private const val NOTIFICATION = 2
    /** Zoveel punten boven de grens mag er later weer een melding komen. */
    private const val MARGIN = 5
    /** Daarna zegt de stand in de melding niets meer. */
    private const val EXPIRES_MS = 3_600_000L

    // Op schijf, want tussen twee signalen door kan Android de app afsluiten.
    private fun prefs(context: Context) = context.getSharedPreferences("low", Context.MODE_PRIVATE)

    fun settings(context: Context): LowSettings = prefs(context).let { prefs ->
        // Tot en met 0.8.1 hadden links en rechts een eigen grens; de hoogste telt, dan komt de melding nooit later.
        val before = maxOf(prefs.getInt("LEFT", LowSettings.DEFAULT), prefs.getInt("RIGHT", LowSettings.DEFAULT))
        LowSettings(prefs.getBoolean("enabled", true), prefs.getInt("PODS", before), prefs.getInt("CASE", LowSettings.DEFAULT))
    }

    @Synchronized
    fun save(context: Context, new: LowSettings) {
        val old = settings(context)
        prefs(context).edit {
            putBoolean("enabled", new.enabled)
            putInt("PODS", new.pods)
            putInt("CASE", new.case)
            // Een nieuwe grens begint opnieuw.
            putStringSet("warned", warned(context).filter { old.limit(Pod.valueOf(it)) == new.limit(Pod.valueOf(it)) }.toSet())
        }
    }

    private fun warned(context: Context): Set<String> = prefs(context).getStringSet("warned", null).orEmpty()

    /** Alleen met metingen van dit moment; wat niet bereikbaar is, telt niet mee. */
    fun check(context: Context, left: Reading?, right: Reading?, case: Reading?, exact: Boolean) {
        val low = update(context, mapOf(Pod.LEFT to left, Pod.RIGHT to right, Pod.CASE to case), exact)
        if (low.isNotEmpty()) notify(context, low)
    }

    /**
     * Na een andere instelling: vergelijkt meteen met de stand die op het scherm staat. Een nieuwe meting kan lang duren, vooral
     * van het doosje, dat zich alleen meldt met een oortje erin. Daarvan telt dus ook de laatst bekende stand.
     */
    fun changed(context: Context, new: LowSettings, state: PodState, now: Long, connected: Boolean) {
        save(context, new)
        val near = connected || state.isFresh(now)
        check(context, state.left.takeIf { near }, state.right.takeIf { near },
            state.case.copy(charging = state.case.charging && state.caseIsFresh(now)), state.exact)
    }

    @Synchronized
    internal fun update(context: Context, readings: Map<Pod, Reading?>, exact: Boolean): Map<Pod, Int> {
        val settings = settings(context)
        val before = warned(context)
        val after = before.toMutableSet()
        val low = mutableMapOf<Pod, Int>()
        for ((pod, reading) in readings) {
            val level = reading?.level ?: continue
            val chosen = settings.limit(pod)
            // Het gewone signaal meet per 10%; een lagere grens zou pas bij 0% melden.
            val limit = if (exact || chosen == 0) chosen else maxOf(chosen, 10)
            if (level >= limit + MARGIN) after -= pod.name
            else if (settings.enabled && limit > 0 && level <= limit && !reading.charging && after.add(pod.name)) low[pod] = level
        }
        if (after != before) prefs(context).edit { putStringSet("warned", after) }
        return low
    }

    /**
     * Springt kort in beeld, zonder geluid of trilling. Een eigen groep, want anders verdwijnt hij onder de vaste melding van
     * [PodService] en zie je hem niet.
     */
    @SuppressLint("MissingPermission", "NotificationPermission")   // zonder toestemming laat Android hem gewoon weg
    private fun notify(context: Context, low: Map<Pod, Int>) {
        val manager = context.getSystemService(NotificationManager::class.java)
        manager.deleteNotificationChannel(OLD_CHANNEL)
        manager.createNotificationChannel(
            NotificationChannel(CHANNEL, context.getString(R.string.low_title), NotificationManager.IMPORTANCE_HIGH).apply {
                setSound(null, null)
                enableVibration(false)
            })
        manager.notify(NOTIFICATION, Notification.Builder(context, CHANNEL)
            .setSmallIcon(R.drawable.ic_pods)
            .setContentTitle(context.getString(R.string.low_title))
            .setContentText(low.entries.joinToString(" · ") { (pod, level) -> "${context.getString(pod.label)} $level%" })
            .setGroup(CHANNEL)
            .setAutoCancel(true)
            .setTimeoutAfter(EXPIRES_MS)
            .setContentIntent(PendingIntent.getActivity(
                context, 0, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE))
            .build())
    }

    /** False als de gebruiker alle meldingen van Podbalk uitzette, of alleen deze soort. */
    fun allowed(context: Context) = context.getSystemService(NotificationManager::class.java).let {
        it.areNotificationsEnabled() && it.getNotificationChannel(CHANNEL)?.importance != NotificationManager.IMPORTANCE_NONE
    }
}

@Composable
fun LowBatteryCard(settings: LowSettings, blocked: Boolean, onAllow: () -> Unit, onChange: (LowSettings) -> Unit) {
    val colors = MaterialTheme.colorScheme
    Card(Modifier.widthIn(max = 480.dp).fillMaxWidth()) {
        Row(
            Modifier.fillMaxWidth()
                .toggleable(settings.enabled, role = Role.Switch) { onChange(settings.copy(enabled = it)) }
                .padding(16.dp, 12.dp),
            Arrangement.spacedBy(16.dp), Alignment.CenterVertically,
        ) {
            Column(Modifier.weight(1f)) {
                Text(stringResource(R.string.low_alert))
                Text(stringResource(R.string.low_alert_text), style = MaterialTheme.typography.bodySmall, color = colors.onSurfaceVariant)
            }
            Switch(settings.enabled, null)
        }
        if (!settings.enabled) return@Card
        if (blocked) Text(stringResource(R.string.low_blocked),
            Modifier.fillMaxWidth().clickable(role = Role.Button, onClick = onAllow).padding(16.dp, 12.dp),
            color = colors.error, style = MaterialTheme.typography.bodyMedium)
        LimitRow(stringResource(R.string.pods), settings.pods) { onChange(settings.copy(pods = it)) }
        LimitRow(stringResource(R.string.case_name), settings.case) { onChange(settings.copy(case = it)) }
        Spacer(Modifier.height(8.dp))
    }
}

/** De keuze staat in een vak met rand en pijltje, zodat je ziet dat je hem kunt aanpassen. */
@Composable
private fun LimitRow(name: String, limit: Int, onChoose: (Int) -> Unit) {
    var open by remember { mutableStateOf(false) }
    @Composable fun label(value: Int) = if (value == 0) stringResource(R.string.mode_off) else stringResource(R.string.low_limit, value)
    Row(
        Modifier.fillMaxWidth().clickable(role = Role.DropdownList) { open = true }.padding(16.dp, 6.dp),
        Arrangement.SpaceBetween, Alignment.CenterVertically,
    ) {
        Text(name)
        Box {
            Surface(shape = RoundedCornerShape(8.dp), color = MaterialTheme.colorScheme.surface,
                border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline)) {
                Row(Modifier.width(204.dp).padding(start = 12.dp, top = 8.dp, end = 8.dp, bottom = 8.dp),
                    Arrangement.SpaceBetween, Alignment.CenterVertically) {
                    Text(label(limit), Modifier.weight(1f))
                    Icon(painterResource(R.drawable.ic_arrow_down), null)
                }
            }
            DropdownMenu(open, { open = false }) {
                for (choice in LowSettings.CHOICES) DropdownMenuItem(
                    { Text(label(choice), fontWeight = if (choice == limit) FontWeight.Bold else null) },
                    {
                        open = false
                        onChoose(choice)
                    }, Modifier.width(204.dp))
            }
        }
    }
}
