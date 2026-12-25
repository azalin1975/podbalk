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
import org.junit.Assert.assertFalse
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.RuntimeEnvironment
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import java.io.File

/** Tekent de schermen voor Google Play, met de Play-uitvoering en verzonnen gegevens. Zie store/google-play. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [36], qualifiers = "nl-w432dp-h648dp-400dpi")
class StoreTest {
    private val now = 1_800_000_000_000
    private val inEar = PodState(PodState.AIRPODS_5, Reading(80, false), Reading(70, false), Reading(60, false),
        leftInEar = true, rightInEar = true, seen = now, caseSeen = now - 900_000, rssi = -48)
    private val charging = inEar.copy(left = Reading(40, true), right = Reading(50, true), case = Reading(90, false),
        leftInEar = false, rightInEar = false, caseSeen = now)

    private fun save(view: View, name: String) {
        val bitmap = Bitmap.createBitmap(view.width, view.height, Bitmap.Config.ARGB_8888)
        view.draw(Canvas(bitmap))
        File("build/winkel").apply { mkdirs() }.resolve("$name.png").outputStream().use {
            bitmap.compress(Bitmap.CompressFormat.PNG, 100, it)
        }
    }

    private fun app(state: PodState, name: String) {
        assertFalse(DirectSocket.AVAILABLE)
        val activity = Robolectric.buildActivity(ComponentActivity::class.java).setup().get()
        activity.setContent { PodbalkTheme { Surface { PodScreen(state, now) } } }
        shadowOf(Looper.getMainLooper()).idle()
        save(activity.window.decorView, name)
    }

    private fun widget(name: String, layout: Int, width: Int, height: Int) {
        val context: Application = RuntimeEnvironment.getApplication()
        shadowOf(context).grantPermissions(Manifest.permission.BLUETOOTH_SCAN, Manifest.permission.BLUETOOTH_CONNECT)
        val parent = FrameLayout(context)
        parent.addView(PodWidget.views(context, inEar, layout).apply(context, parent))
        parent.measure(View.MeasureSpec.makeMeasureSpec(width, View.MeasureSpec.EXACTLY),
            View.MeasureSpec.makeMeasureSpec(height, View.MeasureSpec.EXACTLY))
        parent.layout(0, 0, width, height)
        save(parent, name)
    }

    @Test fun light() = app(inEar, "app-licht")

    @Test fun widgets() {
        widget("widget-4x2", R.layout.pod_widget, 960, 480)
        widget("widget-3x1", R.layout.pod_widget_small, 720, 190)
    }

    @Test @Config(qualifiers = "+night") fun dark() = app(charging, "app-donker")

    @Test @Config(qualifiers = "+night") fun widgetsDark() {
        widget("widget-4x2-donker", R.layout.pod_widget, 960, 480)
        widget("widget-3x1-donker", R.layout.pod_widget_small, 720, 190)
    }
}
