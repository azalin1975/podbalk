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
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp

private val LEVELS = listOf(100 to R.string.level_less, 50 to R.string.level_default, 0 to R.string.level_more)

@Composable
fun Controls(
    direct: Direct.State, earPause: Boolean, onEarPause: (Boolean) -> Unit, onSaveKey: () -> Unit,
    send: (AapCommand) -> Unit,
) {
    val dim = MaterialTheme.colorScheme.onSurfaceVariant
    Column(Modifier.widthIn(max = 480.dp).fillMaxWidth(), Arrangement.spacedBy(12.dp)) {
        if (direct.status != Direct.Status.CONNECTED) {
            Card(Modifier.fillMaxWidth()) {
                Column(Modifier.padding(16.dp)) {
                    Text(stringResource(R.string.modes), fontWeight = FontWeight.Bold)
                    Text(when (direct.status) {
                        Direct.Status.CONNECTING -> stringResource(R.string.connecting_long)
                        Direct.Status.FAILED -> direct.error ?: stringResource(R.string.connect_failed)
                        else -> stringResource(R.string.connect_first)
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
                Text(stringResource(mode.label), style = MaterialTheme.typography.labelSmall, maxLines = 1)
            }
        }
        if (direct.mode == NoiseMode.ADAPTIVE) {
            Text(stringResource(R.string.adaptive_level), style = MaterialTheme.typography.labelLarge, color = dim)
            Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(8.dp)) {
                for ((level, name) in LEVELS) Choice(
                    level == direct.adaptiveLevel, Modifier.weight(1f),
                    onClick = { send(AapCommand.SetAdaptiveLevel(level)) },
                ) { Text(stringResource(name), style = MaterialTheme.typography.labelMedium, maxLines = 1) }
            }
        }
        Toggle(stringResource(R.string.conversation),
            stringResource(if (direct.speaking) R.string.conversation_speaking else R.string.conversation_text),
            direct.conversation) { send(AapCommand.SetConversation(it)) }
        Toggle(stringResource(R.string.ear_pause), stringResource(R.string.ear_pause_text), earPause, onEarPause)
        Card(onSaveKey, Modifier.fillMaxWidth()) {
            Column(Modifier.padding(16.dp, 12.dp)) {
                Text(stringResource(R.string.key_save))
                Text(stringResource(R.string.key_save_text), style = MaterialTheme.typography.bodySmall, color = dim)
            }
        }
    }
}

@Composable
private fun Toggle(title: String, text: String, on: Boolean, onChange: (Boolean) -> Unit) = Card(Modifier.fillMaxWidth()) {
    Row(
        Modifier.fillMaxWidth().toggleable(on, role = Role.Switch, onValueChange = onChange).padding(16.dp, 12.dp),
        Arrangement.spacedBy(16.dp), Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f)) {
            Text(title)
            Text(text, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
        Switch(on, null)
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
