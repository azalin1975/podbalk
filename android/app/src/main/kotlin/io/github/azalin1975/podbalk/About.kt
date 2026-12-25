package io.github.azalin1975.podbalk

import android.widget.Toast
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp

private const val MAKER = "Alex van Niel"
private const val ISSUES = "https://github.com/azalin1975/podbalk-public/issues"

/** Versie, maker en koppelingen. De browser opent die; de app zelf heeft geen internettoegang. */
@Composable
fun AboutDialog(onClose: () -> Unit) {
    val context = LocalContext.current
    val uris = LocalUriHandler.current
    val info = context.packageManager.getPackageInfo(context.packageName, 0)
    val name = context.applicationInfo.loadLabel(context.packageManager).toString()
    val website = stringResource(R.string.website_url)
    fun open(address: String) = try {
        uris.openUri(address)
    } catch (_: IllegalArgumentException) {
        // Geen browser: toon het adres, dan kan het overgetypt worden.
        Toast.makeText(context, address, Toast.LENGTH_LONG).show()
    }
    AlertDialog(
        onDismissRequest = onClose,
        confirmButton = { TextButton(onClose) { Text(stringResource(R.string.close)) } },
        icon = { Badge() },
        title = { Text(name) },
        text = {
            Column(
                Modifier.fillMaxWidth().verticalScroll(rememberScrollState()),
                Arrangement.spacedBy(8.dp), Alignment.CenterHorizontally,
            ) {
                Text(stringResource(R.string.version, info.versionName.orEmpty().substringBefore('-')))
                Text(stringResource(R.string.made_by, MAKER))
                for ((label, address) in listOf(
                    R.string.website to website,
                    R.string.privacy_policy to website + "privacy/",
                    R.string.report_issue to ISSUES,
                )) OutlinedButton({ open(address) }, Modifier.fillMaxWidth()) {
                    Text(stringResource(label), textAlign = TextAlign.Center)
                }
                val credits = if (DirectSocket.AVAILABLE) "LibrePods, AndroidHiddenApiBypass (Apache-2.0)" else "LibrePods"
                for (text in listOf(stringResource(R.string.thanks_to, credits), stringResource(R.string.not_apple)))
                    Text(text, style = MaterialTheme.typography.bodySmall, textAlign = TextAlign.Center)
            }
        },
    )
}
