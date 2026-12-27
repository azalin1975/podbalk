package io.github.azalin1975.podbalk

import android.bluetooth.BluetoothAdapter
import android.bluetooth.le.ScanCallback
import android.bluetooth.le.ScanResult
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Bundle
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.material3.dynamicLightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalResources
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.collapse
import androidx.compose.ui.semantics.expand
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.core.content.edit
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import kotlinx.coroutines.delay

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent { PodbalkTheme { App() } }
    }
}

@Composable
fun PodbalkTheme(content: @Composable () -> Unit) {
    val context = LocalContext.current
    MaterialTheme(
        if (isSystemInDarkTheme()) dynamicDarkColorScheme(context) else dynamicLightColorScheme(context),
        content = content,
    )
}

private enum class Setup { PERMISSION, BLUETOOTH_OFF, READY }

@Composable
private fun App() {
    val context = LocalContext.current
    fun check() = when {
        !Scanner.allowed(context) -> Setup.PERMISSION
        Scanner.adapter(context)?.isEnabled != true -> Setup.BLUETOOTH_OFF
        else -> Setup.READY
    }
    var setup by remember { mutableStateOf(check()) }
    var denied by remember { mutableStateOf(false) }
    var about by remember { mutableStateOf(false) }
    val openAbout = { about = true }
    var saveKey by rememberSaveable { mutableStateOf(false) }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) {
        setup = check()
        denied = setup == Setup.PERMISSION
    }
    val bluetooth = rememberLauncherForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        setup = check()
    }
    val store = remember { PodStore.get(context) }

    // Wie Podbalk al gebruikte, heeft Bluetooth al toegestaan; vraag dan één keer apart om meldingen.
    var blocked by remember { mutableStateOf(!LowBattery.allowed(context)) }
    val optional = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) {
        blocked = !LowBattery.allowed(context)
    }
    LaunchedEffect(setup) {
        val prefs = context.getSharedPreferences("app", Context.MODE_PRIVATE)
        val missing = Scanner.OPTIONAL_PERMISSIONS.filter {
            context.checkSelfPermission(it) != PackageManager.PERMISSION_GRANTED
        }
        if (setup == Setup.READY && missing.isNotEmpty() && !prefs.getBoolean("asked", false)) {
            prefs.edit { putBoolean("asked", true) }
            optional.launch(missing.toTypedArray())
        }
    }

    LifecycleResumeEffect(setup) {
        setup = check()
        blocked = !LowBattery.allowed(context)
        val callback = object : ScanCallback() {
            override fun onScanResult(type: Int, result: ScanResult) = store.handle(result)
        }
        if (setup == Setup.READY) {
            Scanner.startForeground(context, callback)
            Scanner.followIfConnected(context)
        }
        onPauseOrDispose { Scanner.stopForeground(context, callback) }
    }

    Surface(Modifier.fillMaxSize()) {
        when (setup) {
            Setup.PERMISSION -> Message(
                stringResource(R.string.bluetooth_title),
                stringResource(R.string.bluetooth_text),
                openAbout,
                stringResource(if (denied) R.string.open_settings else R.string.allow),
            ) {
                if (denied) context.startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS,
                    Uri.fromParts("package", context.packageName, null)))
                else permission.launch(Scanner.PERMISSIONS + Scanner.OPTIONAL_PERMISSIONS)
            }
            Setup.BLUETOOTH_OFF -> Message(
                stringResource(R.string.bluetooth_off), stringResource(R.string.bluetooth_off_text),
                openAbout, stringResource(R.string.turn_on),
            ) { bluetooth.launch(Intent(BluetoothAdapter.ACTION_REQUEST_ENABLE)) }
            Setup.READY -> {
                val state by store.state.collectAsStateWithLifecycle()
                var now by remember { mutableLongStateOf(System.currentTimeMillis()) }
                LaunchedEffect(state) {
                    while (true) {
                        now = System.currentTimeMillis()
                        delay(15_000)
                    }
                }
                if (state.seen == 0L) Message(
                    stringResource(R.string.searching), stringResource(R.string.searching_text), openAbout)
                else {
                    val direct by Direct.state.collectAsStateWithLifecycle()
                    var earPause by remember { mutableStateOf(EarPause.enabled(context)) }
                    var low by remember { mutableStateOf(LowBattery.settings(context)) }
                    PodScreen(state, now, direct, openAbout, { saveKey = true }, earPause, {
                        EarPause.enable(context, it)
                        earPause = it
                    }, low, {
                        LowBattery.changed(context, it, store.state.value, System.currentTimeMillis(),
                            connected = direct.status == Direct.Status.CONNECTED)
                        low = it
                    }, blocked, {
                        context.startActivity(Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS)
                            .putExtra(Settings.EXTRA_APP_PACKAGE, context.packageName))
                    }) { Direct.send(it) }
                }
            }
        }
    }
    if (about) AboutDialog { about = false }
    if (saveKey) KeyExportDialog { saveKey = false }
}

@Composable
private fun Message(
    title: String, text: String, onAbout: () -> Unit, button: String? = null, onClick: () -> Unit = {},
) {
    Column(
        Modifier.fillMaxSize().safeDrawingPadding().padding(32.dp),
        Arrangement.spacedBy(16.dp, Alignment.CenterVertically),
        Alignment.CenterHorizontally,
    ) {
        Badge()
        Text(title, style = MaterialTheme.typography.headlineSmall, textAlign = TextAlign.Center)
        Text(text, textAlign = TextAlign.Center, color = MaterialTheme.colorScheme.onSurfaceVariant)
        if (button != null) Button(onClick) { Text(button) }
        TextButton(onAbout) { Text(stringResource(R.string.about)) }
    }
}

@Composable
internal fun Badge() = Box(
    Modifier.size(56.dp).background(MaterialTheme.colorScheme.primary, CircleShape), Alignment.Center,
) {
    Icon(painterResource(R.drawable.ic_pods), null, Modifier.size(28.dp), MaterialTheme.colorScheme.onPrimary)
}

@Composable
fun PodScreen(
    state: PodState, now: Long, direct: Direct.State = Direct.State(), onAbout: () -> Unit = {},
    onSaveKey: () -> Unit = {}, earPause: Boolean = true, onEarPause: (Boolean) -> Unit = {},
    low: LowSettings = LowSettings(), onLow: (LowSettings) -> Unit = {}, blocked: Boolean = false, onAllow: () -> Unit = {},
    infoOpen: Boolean = false, send: (AapCommand) -> Unit = {},
) {
    val dim = MaterialTheme.colorScheme.onSurfaceVariant
    val connected = direct.status == Direct.Status.CONNECTED
    val fresh = state.isFresh(now)
    val texts = LocalResources.current
    Column(
        Modifier.fillMaxSize().verticalScroll(rememberScrollState()).safeDrawingPadding().padding(24.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Row(
            Modifier.fillMaxWidth(), Arrangement.spacedBy(16.dp), Alignment.CenterVertically,
        ) {
            Badge()
            Column(Modifier.weight(1f)) {
                Text("AirPods", style = MaterialTheme.typography.headlineMedium, fontWeight = FontWeight.Bold)
                Text(if (connected) texts.getString(R.string.connected)
                    else if (fresh) texts.getString(R.string.nearby)
                    else texts.getString(R.string.last_seen, texts.age(now - state.seen)), color = dim)
            }
        }
        Spacer(Modifier.height(32.dp))
        Row(Modifier.widthIn(max = 420.dp).fillMaxWidth(), Arrangement.SpaceEvenly) {
            Pod(R.drawable.ic_left, stringResource(R.string.left), state.left, fresh)
            Pod(R.drawable.ic_right, stringResource(R.string.right), state.right, fresh)
            Pod(R.drawable.ic_case, stringResource(R.string.case_name), state.case, state.caseIsFresh(now))
        }
        Spacer(Modifier.height(24.dp))
        state.listeningTime(direct.mode.takeIf { connected })?.let {
            Text(texts.getString(R.string.time_left, texts.listeningTime(it)), textAlign = TextAlign.Center)
        }
        if (state.case.level == null) {
            Text(stringResource(R.string.case_unknown),
                style = MaterialTheme.typography.bodySmall, color = dim, textAlign = TextAlign.Center)
        } else if (!state.caseIsFresh(now)) {
            Text(texts.getString(R.string.case_measured, texts.age(now - state.caseSeen)),
                style = MaterialTheme.typography.bodySmall, color = dim)
        }
        Spacer(Modifier.height(24.dp))
        if (DirectSocket.AVAILABLE) {
            Controls(direct, send)
            Spacer(Modifier.height(20.dp))
        }
        Text(stringResource(R.string.settings), Modifier.widthIn(max = 480.dp).fillMaxWidth().semantics { heading() },
            style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold)
        Spacer(Modifier.height(12.dp))
        if (DirectSocket.AVAILABLE && connected) {
            DirectSettings(direct, earPause, onEarPause, send)
            Spacer(Modifier.height(12.dp))
        }
        LowBatteryCard(low, blocked, onAllow, onLow)
        Spacer(Modifier.height(12.dp))
        var open by rememberSaveable { mutableStateOf(infoOpen) }
        Card(Modifier.widthIn(max = 480.dp).fillMaxWidth()) {
            Row(
                Modifier.fillMaxWidth().clickable { open = !open }.semantics {
                    if (open) collapse { open = false; true } else expand { open = true; true }
                }.padding(16.dp),
                Arrangement.SpaceBetween, Alignment.CenterVertically,
            ) {
                Text(stringResource(R.string.all_info))
                Icon(painterResource(R.drawable.ic_arrow_down), null, Modifier.rotate(if (open) 180f else 0f))
            }
            if (!open) return@Card
            fun ear(inEar: Boolean, reading: Reading) = texts.getString(when {
                inEar -> R.string.in_ear
                reading.charging -> R.string.charging
                else -> R.string.not_in_ear
            })
            val rows = buildList {
                add(R.string.model to texts.modelName(state.model))
                if (connected) {
                    direct.inEar?.let {
                        add(R.string.in_ears to texts.getString(
                            listOf(R.string.ears_none, R.string.ears_one, R.string.ears_both)[it]))
                    }
                    if (state.model == PodState.AIRPODS_5) direct.mode?.let {
                        add(R.string.full_charge to texts.fullCharge(state, it))
                    }
                    direct.info.forEach { add(it) }
                } else {
                    add(R.string.left to ear(state.leftInEar, state.left))
                    add(R.string.right to ear(state.rightInEar, state.right))
                    add(R.string.signal to "${state.rssi} dBm")
                }
                add(R.string.precision to texts.getString(if (state.exact) R.string.precision_1 else R.string.precision_10))
            }
            rows.forEach { (name, value) ->
                HorizontalDivider(Modifier.padding(horizontal = 16.dp))
                Row(Modifier.fillMaxWidth().padding(16.dp, 12.dp), Arrangement.spacedBy(16.dp)) {
                    Text(stringResource(name), color = dim)
                    Text(value, Modifier.weight(1f), textAlign = TextAlign.End)
                }
            }
        }
        // Alleen voor wie ook Windows gebruikt, dus onder de informatie. De sleutel komt van de AirPods zelf.
        if (DirectSocket.AVAILABLE && connected) {
            Spacer(Modifier.height(12.dp))
            Card(onSaveKey, Modifier.widthIn(max = 480.dp).fillMaxWidth()) {
                Column(Modifier.padding(16.dp, 12.dp)) {
                    Text(stringResource(R.string.key_save))
                    Text(stringResource(R.string.key_save_text), style = MaterialTheme.typography.bodySmall, color = dim)
                }
            }
        }
        Spacer(Modifier.height(12.dp))
        Card(onAbout, Modifier.widthIn(max = 480.dp).fillMaxWidth()) {
            Row(Modifier.fillMaxWidth().padding(16.dp), Arrangement.SpaceBetween, Alignment.CenterVertically) {
                Text(stringResource(R.string.about))
                Icon(painterResource(R.drawable.ic_arrow_down), null, Modifier.rotate(-90f))
            }
        }
    }
}

@Composable
private fun Pod(icon: Int, name: String, reading: Reading, fresh: Boolean) {
    val level = reading.level
    val color = when {
        reading.charging -> Color(COLOR_CHARGING)
        level != null && level <= LOW_LEVEL -> Color(COLOR_LOW)
        else -> MaterialTheme.colorScheme.primary
    }
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        Box(Modifier.size(88.dp).alpha(if (fresh) 1f else 0.5f), Alignment.Center) {
            Canvas(Modifier.fillMaxSize()) {
                val line = size.width * 0.08f
                val box = Size(size.width - line, size.height - line)
                val stroke = Stroke(line, cap = StrokeCap.Round)
                val corner = Offset(line / 2, line / 2)
                drawArc(color.copy(alpha = 0.25f), 0f, 360f, false, corner, box, style = stroke)
                if (level != null && level > 0) drawArc(color, -90f, 3.6f * level, false, corner, box, style = stroke)
            }
            Icon(painterResource(icon), null, Modifier.size(34.dp))
        }
        Spacer(Modifier.height(8.dp))
        Text((if (reading.charging) "⚡ " else "") + (level?.let { "$it%" } ?: "–"),
            style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold)
        Text(name, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
    }
}
