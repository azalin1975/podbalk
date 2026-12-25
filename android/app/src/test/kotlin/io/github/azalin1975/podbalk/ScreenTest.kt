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

    @Test fun appConnected() {
        val activity = Robolectric.buildActivity(ComponentActivity::class.java).setup().get()
        val direct = Direct.State(Direct.Status.CONNECTED, mode = NoiseMode.ADAPTIVE, conversation = true,
            adaptiveLevel = 50, inEar = 2, info = listOf("Modelnummer" to "A3439", "Firmware" to "90.1"))
        val exact = state.copy(left = Reading(88, false), right = Reading(87, false), exact = true)
        activity.setContent { PodbalkTheme { Surface { PodScreen(exact, now, direct) } } }
        shadowOf(Looper.getMainLooper()).idle()
        save(activity.window.decorView, "app-verbonden")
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

    @Test fun storeSurvivesRestart() {
        val context: Application = RuntimeEnvironment.getApplication()
        // Niet via get(): die houdt één exemplaar vast, ook over tests heen.
        val constructor = PodStore::class.java.getDeclaredConstructor(android.content.Context::class.java)
        constructor.isAccessible = true
        constructor.newInstance(context).update(state)
        assertEquals(state, constructor.newInstance(context).state.value)
    }
}
