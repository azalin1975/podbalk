package io.github.azalin1975.podbalk

import android.content.Context
import android.net.Uri
import android.provider.DocumentsContract
import android.util.Log
import android.widget.Toast
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import java.io.IOException

/**
 * Slaat de sleutel van de AirPods op als bestand, zodat Podbalk op Windows de batterij per 1% kan lezen.
 * De app bewaart de sleutel zelf niet: hij staat alleen even in het geheugen, tot het bestand er is.
 */
object KeyExport {
    const val FILE_NAME = "podbalk-sleutel.json"
    private const val ANSWER_MS = 5_000L

    @Volatile private var waiting: CompletableDeferred<AapEvent.Keys>? = null
    /** Buiten het scherm, want dat kan opnieuw beginnen terwijl iemand een map kiest. */
    @Volatile private var pending: String? = null

    /** Dezelfde vorm als het bestand van de Ubuntu-versie. */
    fun json(keys: AapEvent.Keys) = """{"podbalk_sleutel": 1, "irk": "${keys.irk}", "enc": "${keys.enc}"}"""

    fun answer(keys: AapEvent.Keys) {
        waiting?.complete(keys)
    }

    /** Vraagt de sleutel op; false als de AirPods niet op tijd antwoorden. */
    suspend fun fetch(): Boolean {
        val answer = CompletableDeferred<AapEvent.Keys>()
        waiting = answer
        Direct.send(AapCommand.RequestKeys)
        pending = try {
            withTimeoutOrNull(ANSWER_MS) { answer.await() }?.let(::json)
        } finally {
            waiting = null
        }
        return pending != null
    }

    /** Schrijft de sleutel naar de gekozen plek, of ruimt het lege bestand op als dat niet lukt. */
    suspend fun write(context: Context, target: Uri?): Boolean = withContext(Dispatchers.IO) {
        val text = pending
        pending = null
        if (target == null) return@withContext false
        val resolver = context.contentResolver
        try {
            if (text != null) {
                (resolver.openOutputStream(target, "wt") ?: throw IOException("geen toegang")).use { it.write(text.toByteArray()) }
                return@withContext true
            }
        } catch (e: IOException) {
            Log.w("Podbalk", "sleutelbestand niet geschreven: ${e.message}")
        } catch (e: SecurityException) {
            Log.w("Podbalk", "sleutelbestand niet toegestaan: ${e.message}")
        }
        try {
            DocumentsContract.deleteDocument(resolver, target)
        } catch (e: Exception) {   // elke opslagdienst heeft hier eigen fouten
            Log.i("Podbalk", "leeg sleutelbestand niet verwijderd: ${e.message}")
        }
        false
    }
}

/** Uitleg, ophalen en een plek kiezen. */
@Composable
fun KeyExportDialog(onClose: () -> Unit) {
    val context = LocalContext.current.applicationContext
    val scope = rememberCoroutineScope()
    var busy by remember { mutableStateOf(false) }
    fun tell(text: Int) = Toast.makeText(context, text, Toast.LENGTH_LONG).show()
    val choose = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { target ->
        scope.launch {
            val written = KeyExport.write(context, target)
            if (target != null) tell(if (written) R.string.key_saved else R.string.key_failed)
            onClose()
        }
    }
    KeyExportText(busy, onClose) {
        busy = true
        scope.launch {
            if (KeyExport.fetch()) choose.launch(KeyExport.FILE_NAME)
            else {
                tell(R.string.key_missing)
                onClose()
            }
        }
    }
}

@Composable
internal fun KeyExportText(busy: Boolean, onClose: () -> Unit, onSave: () -> Unit) = AlertDialog(
    onDismissRequest = onClose,
    title = { Text(stringResource(R.string.key_question)) },
    text = {
        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text(stringResource(R.string.key_use))
            Text(stringResource(R.string.key_warning))
        }
    },
    confirmButton = { TextButton(onSave, enabled = !busy) { Text(stringResource(R.string.save)) } },
    dismissButton = { TextButton(onClose) { Text(stringResource(R.string.cancel)) } },
)
