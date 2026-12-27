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
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.RuntimeEnvironment
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File

/** Tekent de schermen voor Google Play in alle talen, met verzonnen gegevens. Zie store/google-play. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "nl-w432dp-h648dp-400dpi")
class StoreTest {
    private val now = 1_800_000_000_000
    private val pods = PodState(PodState.AIRPODS_5, Reading(85, false), Reading(82, false), Reading(64, false),
        leftInEar = true, rightInEar = true, seen = now, caseSeen = now - 900_000, exact = true)
    private val anc = Direct.State(Direct.Status.CONNECTED, mode = NoiseMode.ANC, inEar = 2)
    private val adaptive = anc.copy(mode = NoiseMode.ADAPTIVE, conversation = true, adaptiveLevel = 50)

    private fun save(view: View, language: String, name: String) {
        val bitmap = Bitmap.createBitmap(view.width, view.height, Bitmap.Config.ARGB_8888)
        view.draw(Canvas(bitmap))
        File("build/winkel/$language").apply { mkdirs() }.resolve("$name.png").outputStream().use {
            bitmap.compress(Bitmap.CompressFormat.PNG, 100, it)
        }
    }

    private fun app(direct: Direct.State, name: String) = eachLanguage { language ->
        assertTrue(DirectSocket.AVAILABLE)
        val activity = Robolectric.buildActivity(ComponentActivity::class.java).setup().get()
        activity.setContent { PodbalkTheme { Surface { PodScreen(pods, now, direct) } } }
        shadowOf(Looper.getMainLooper()).idle()
        save(activity.window.decorView, language, name)
    }

    private fun widgets(suffix: String) = eachLanguage { language ->
        val context: Application = RuntimeEnvironment.getApplication()
        shadowOf(context).grantPermissions(Manifest.permission.BLUETOOTH_SCAN, Manifest.permission.BLUETOOTH_CONNECT)
        fun draw(name: String, layout: Int, width: Int, height: Int) {
            val parent = FrameLayout(context)
            parent.addView(PodWidget.views(context, pods, layout).apply(context, parent))
            parent.measure(View.MeasureSpec.makeMeasureSpec(width, View.MeasureSpec.EXACTLY),
                View.MeasureSpec.makeMeasureSpec(height, View.MeasureSpec.EXACTLY))
            parent.layout(0, 0, width, height)
            save(parent, language, name + suffix)
        }
        draw("widget-4x2", R.layout.pod_widget, 960, 480)
        draw("widget-3x1", R.layout.pod_widget_small, 720, 190)
    }

    private fun eachLanguage(draw: (String) -> Unit) {
        for (language in listOf("nl-rNL", "en-rUS", "de-rDE", "fr-rFR", "es-rES")) {
            RuntimeEnvironment.setQualifiers("+$language")
            draw(language.replace("-r", "-"))
        }
    }

    @Test fun light() = app(anc, "app-licht")
    @Test fun widgetsLight() = widgets("")
    @Test @Config(qualifiers = "+night") fun dark() = app(adaptive, "app-donker")
    /** Voor de website: een heel telefoonscherm, tot en met de batterijmelding. */
    @Test @Config(qualifiers = "+w411dp-h915dp-night-xhdpi") fun website() = app(adaptive, "website")
    /** Hetzelfde met alles in beeld, om de versies naast elkaar te leggen. */
    @Test @Config(qualifiers = "+w411dp-h1130dp-night-xhdpi") fun whole() = app(adaptive, "heel")
    @Test @Config(qualifiers = "+night") fun widgetsDark() = widgets("-donker")
}
