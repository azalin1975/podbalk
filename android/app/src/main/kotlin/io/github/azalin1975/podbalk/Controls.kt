package io.github.azalin1975.podbalk

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Card
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp

private val LEVELS = listOf(100 to "Minder", 50 to "Standaard", 0 to "Meer")

@Composable
fun Controls(direct: Direct.State, send: (AapCommand) -> Unit) {
    val dim = MaterialTheme.colorScheme.onSurfaceVariant
    Column(Modifier.widthIn(max = 480.dp).fillMaxWidth(), Arrangement.spacedBy(12.dp)) {
        if (direct.status != Direct.Status.CONNECTED) {
            Card(Modifier.fillMaxWidth()) {
                Column(Modifier.padding(16.dp)) {
                    Text("Geluidsmodi", fontWeight = FontWeight.Bold)
                    Text(when (direct.status) {
                        Direct.Status.CONNECTING -> "Verbinden met je AirPods…"
                        Direct.Status.FAILED -> direct.error ?: "Verbinden lukt niet"
                        else -> "Verbind je AirPods met deze telefoon om ze te bedienen."
                    }, color = dim)
                }
            }
            return@Column
        }
        Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(8.dp)) {
            for (mode in NoiseMode.entries) Choice(
                mode == direct.mode, Modifier.weight(1f), onClick = { send(AapCommand.SetMode(mode)) },
            ) {
                Icon(painterResource(mode.icon), null, Modifier.size(24.dp))
                Text(mode.label, style = MaterialTheme.typography.labelSmall, maxLines = 1)
            }
        }
        if (direct.mode == NoiseMode.ADAPTIVE) {
            Text("Omgevingsgeluid bij Adaptief", style = MaterialTheme.typography.labelLarge, color = dim)
            Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(8.dp)) {
                for ((level, name) in LEVELS) Choice(
                    level == direct.adaptiveLevel, Modifier.weight(1f),
                    onClick = { send(AapCommand.SetAdaptiveLevel(level)) },
                ) { Text(name, style = MaterialTheme.typography.labelMedium, maxLines = 1) }
            }
        }
        Card(Modifier.fillMaxWidth()) {
            Row(
                Modifier.fillMaxWidth().toggleable(direct.conversation, role = Role.Switch) {
                    send(AapCommand.SetConversation(it))
                }.padding(16.dp, 12.dp),
                Arrangement.spacedBy(16.dp), Alignment.CenterVertically,
            ) {
                Column(Modifier.weight(1f)) {
                    Text("Gespreksdetectie")
                    Text(if (direct.speaking) "Je praat: het geluid staat zachter" else "Geluid zachter zodra je praat",
                        style = MaterialTheme.typography.bodySmall, color = dim)
                }
                Switch(direct.conversation, null)
            }
        }
    }
}

@Composable
private fun Choice(selected: Boolean, modifier: Modifier, onClick: () -> Unit, content: @Composable () -> Unit) {
    val colors = MaterialTheme.colorScheme
    val shape = RoundedCornerShape(16.dp)
    Surface(
        modifier.clip(shape).selectable(selected, role = Role.RadioButton, onClick = onClick), shape,
        if (selected) colors.primary else colors.surfaceContainerHighest,
        if (selected) colors.onPrimary else colors.onSurface,
    ) {
        Column(Modifier.padding(4.dp, 12.dp), Arrangement.spacedBy(6.dp), Alignment.CenterHorizontally) { content() }
    }
}
