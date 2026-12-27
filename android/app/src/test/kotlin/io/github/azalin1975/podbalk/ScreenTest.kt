package io.github.azalin1975.podbalk

import android.Manifest
import android.app.Application
import android.graphics.Bitmap
import android.graphics.Canvas
import android.os.Looper
import android.view.View
import android.widget.FrameLayout
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.material3.Surface
import kotlinx.coroutines.async
import org.junit.Assert.assertEquals
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.RuntimeEnvironment
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File

/** Tekent app en widget zonder telefoon; de plaatjes komen in build/schermen. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "nl-w411dp-h891dp-night-xhdpi")
class ScreenTest {
    private val now = 1_800_000_000_000
    private val state = PodState(PodState.AIRPODS_5, Reading(80, true), Reading(20, false), Reading(50, false),
        leftInEar = false, rightInEar = true, seen = now, caseSeen = now - 900_000, rssi = -52)

    private fun save(view: View, name: String) {
        val bitmap = Bitmap.createBitmap(view.width, view.height, Bitmap.Config.ARGB_8888)
        view.draw(Canvas(bitmap))
        File("build/schermen").apply { mkdirs() }.resolve("$name.png").outputStream().use {
            bitmap.compress(Bitmap.CompressFormat.PNG, 100, it)
        }
    }

    @Test fun app() {
        val activity = Robolectric.buildActivity(ComponentActivity::class.java).setup().get()
        activity.setContent { PodbalkTheme { Surface { PodScreen(state, now) } } }
        shadowOf(Looper.getMainLooper()).idle()
        save(activity.window.decorView, "app")
    }

    @Test fun appConnected() = appConnected("app-verbonden")

    private fun appConnected(name: String, infoOpen: Boolean = false) {
        val activity = Robolectric.buildActivity(ComponentActivity::class.java).setup().get()
        val direct = Direct.State(Direct.Status.CONNECTED, mode = NoiseMode.ADAPTIVE, conversation = true,
            adaptiveLevel = 50, inEar = 2, info = listOf(R.string.model_number to "A3439", R.string.firmware to "90.1"))
        val exact = state.copy(left = Reading(88, false), right = Reading(87, false), exact = true,
            hours = mapOf(NoiseMode.ADAPTIVE to 5.31))
        activity.setContent { PodbalkTheme { Surface { PodScreen(exact, now, direct, infoOpen = infoOpen) } } }
        shadowOf(Looper.getMainLooper()).idle()
        save(activity.window.decorView, name)
    }

    /** Hoog scherm, zodat alles tot en met "Over Podbalk" onderaan in beeld is. */
    @Test @Config(qualifiers = "+h1700dp") fun appConnectedWhole() {
        appConnected("app-heel")
        appConnected("app-heel-open", infoOpen = true)
    }

    @Test fun about() {
        for (language in listOf("nl", "en", "de", "fr", "es")) {
            RuntimeEnvironment.setQualifiers("+$language")
            val activity = Robolectric.buildActivity(ComponentActivity::class.java).setup().get()
            activity.setContent { PodbalkTheme { AboutDialog { } } }
            shadowOf(Looper.getMainLooper()).idle()
            val dialog = org.robolectric.shadows.ShadowDialog.getLatestDialog()
            save(dialog.window!!.decorView, "over-$language")
            val prefix = if (language == "nl") "" else "$language/"
            assertEquals("https://azalin1975.github.io/podbalk-public/$prefix", activity.getString(R.string.website_url))
        }
    }

    @Test fun licenses() {
        val activity = Robolectric.buildActivity(ComponentActivity::class.java).setup().get()
        activity.setContent { PodbalkTheme { LicensesDialog { } } }
        shadowOf(Looper.getMainLooper()).idle()
        save(org.robolectric.shadows.ShadowDialog.getLatestDialog().window!!.decorView, "licenties")
        assertEquals(File("../../LICENSE").readText(), File("src/main/assets/licenses/GPL-3.0.txt").readText())
    }

    @Test fun lowBatteryCard() {
        for (language in listOf("nl", "en", "de", "fr", "es")) {
            RuntimeEnvironment.setQualifiers("+$language")
            val activity = Robolectric.buildActivity(ComponentActivity::class.java).setup().get()
            activity.setContent { PodbalkTheme { Surface {
                LowBatteryCard(LowSettings(pods = 20, case = 0), true, {}) { }
            } } }
            shadowOf(Looper.getMainLooper()).idle()
            save(activity.window.decorView, "bijna-leeg-$language")
        }
    }

    @Test fun keyExport() {
        for (language in listOf("nl", "en", "de", "fr", "es")) {
            RuntimeEnvironment.setQualifiers("+$language")
            val activity = Robolectric.buildActivity(ComponentActivity::class.java).setup().get()
            activity.setContent { PodbalkTheme { KeyExportText(false, {}) { } } }
            shadowOf(Looper.getMainLooper()).idle()
            save(org.robolectric.shadows.ShadowDialog.getLatestDialog().window!!.decorView, "sleutel-$language")
        }
    }

    @Test fun keyFileIsWritten() {
        val context: Application = RuntimeEnvironment.getApplication()
        val target = File(context.cacheDir, "sleutel.json")
        val keys = AapEvent.Keys("00".repeat(16), "11".repeat(16))
        fun write() = kotlinx.coroutines.runBlocking { KeyExport.write(context, android.net.Uri.fromFile(target)) }
        assertEquals(false, write())   // zonder sleutel geen bestand
        Direct.set(Direct.State(Direct.Status.CONNECTED))
        val fetched = kotlinx.coroutines.runBlocking {
            val answer = async(kotlinx.coroutines.Dispatchers.Default) { KeyExport.fetch() }
            assertEquals(AapCommand.RequestKeys, Direct.commands.receive())
            KeyExport.answer(keys)
            answer.await()
        }
        assertEquals(true, fetched)
        assertEquals(true, write())
        assertEquals(KeyExport.json(keys), target.readText())
        assertEquals(false, write())   // de sleutel blijft niet hangen
        Direct.set(Direct.State())
    }

    @Test fun firstStartAsksPermission() {
        val activity = Robolectric.buildActivity(MainActivity::class.java).setup().get()
        shadowOf(Looper.getMainLooper()).idle()
        save(activity.window.decorView, "start")
    }

    @Test fun widget() {
        val context: Application = RuntimeEnvironment.getApplication()
        shadowOf(context).grantPermissions(Manifest.permission.BLUETOOTH_SCAN, Manifest.permission.BLUETOOTH_CONNECT)
        fun draw(name: String, layout: Int, width: Int, height: Int) {
            val parent = FrameLayout(context)
            parent.addView(PodWidget.views(context, state, layout).apply(context, parent))
            parent.measure(View.MeasureSpec.makeMeasureSpec(width, View.MeasureSpec.EXACTLY),
                View.MeasureSpec.makeMeasureSpec(height, View.MeasureSpec.EXACTLY))
            parent.layout(0, 0, width, height)
            save(parent, name)
        }
        draw("widget", R.layout.pod_widget, 660, 360)
        draw("widget-klein", R.layout.pod_widget_small, 500, 130)
    }

    @Test fun textsInAllLanguages() {
        val expected = mapOf(
            "nl" to listOf("4 tot 5,5 uur", "1 dag geleden", "3 dagen geleden"),
            "en" to listOf("4 to 5.5 hours", "1 day ago", "3 days ago"),
            "de" to listOf("4 bis 5,5 Stunden", "vor 1 Tag", "vor 3 Tagen"),
            "fr" to listOf("4 à 5,5 heures", "il y a 1 jour", "il y a 3 jours"),
            "es" to listOf("4 a 5,5 horas", "hace 1 día", "hace 3 días"),
            "it" to listOf("4 to 5,5 hours", "1 day ago", "3 days ago"),   // andere talen: Engels
        )
        val day = 24 * 3_600_000L
        for ((language, texts) in expected) {
            RuntimeEnvironment.setQualifiers("+$language")
            val resources = RuntimeEnvironment.getApplication().resources
            assertEquals(texts, listOf(resources.listeningTime(8..11), resources.age(day), resources.age(3 * day)))
        }
    }

    @Test fun fullChargeNamesItsSource() {
        val learned = state.copy(hours = mapOf(NoiseMode.ANC to 5.31))
        val resources = RuntimeEnvironment.getApplication().resources
        assertEquals("5,3 uur (gemeten)", resources.fullCharge(learned, NoiseMode.ANC))
        assertEquals("7 uur (volgens Apple)", resources.fullCharge(learned, NoiseMode.OFF))
        assertEquals("5 uur (schatting)", resources.fullCharge(learned, NoiseMode.ADAPTIVE))
    }

    @Test fun storeSurvivesRestart() {
        val context: Application = RuntimeEnvironment.getApplication()
        // Niet via get(): die houdt één exemplaar vast, ook over tests heen.
        val constructor = PodStore::class.java.getDeclaredConstructor(android.content.Context::class.java)
        constructor.isAccessible = true
        val learned = state.copy(hours = mapOf(NoiseMode.ANC to 5.31, NoiseMode.OFF to 6.8))
        constructor.newInstance(context).update(learned)
        assertEquals(learned, constructor.newInstance(context).state.value)
    }
}
