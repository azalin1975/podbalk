package io.github.azalin1975.podbalk

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.text.format.DateFormat
import android.widget.RemoteViews
import androidx.core.graphics.createBitmap
import java.util.Date

const val LOW_LEVEL = 20
const val COLOR_CHARGING = 0xFF2EC27E.toInt()
const val COLOR_LOW = 0xFFFF7B63.toInt()

/** De smalle widget van 3x1. */
class PodWidgetSmall : PodWidget() {
    override val layout get() = R.layout.pod_widget_small
}

/** De widget van 4x2. */
open class PodWidget : AppWidgetProvider() {
    protected open val layout get() = R.layout.pod_widget

    override fun onUpdate(context: Context, manager: AppWidgetManager, ids: IntArray) {
        manager.updateAppWidget(ids, views(context, PodStore.get(context).state.value, layout))
    }

    companion object {
        fun updateAll(context: Context, state: PodState) {
            val manager = AppWidgetManager.getInstance(context) ?: return
            for (widget in listOf(PodWidget(), PodWidgetSmall())) {
                val ids = manager.getAppWidgetIds(ComponentName(context, widget.javaClass))
                if (ids.isNotEmpty()) manager.updateAppWidget(ids, views(context, state, widget.layout))
            }
        }

        fun views(context: Context, state: PodState, layout: Int = R.layout.pod_widget): RemoteViews {
            val views = RemoteViews(context.packageName, layout)
            fun show(ring: Int, text: Int, icon: Int, name: Int, reading: Reading) {
                val level = reading.level?.let { "$it%" } ?: "–"
                views.setImageViewBitmap(ring, ring(context, icon, reading))
                views.setTextViewText(text, if (reading.charging) "⚡$level" else level)
                views.setContentDescription(ring, "${context.getString(name)}: $level")
            }
            show(R.id.left_ring, R.id.left_text, R.drawable.ic_left, R.string.left, state.left)
            show(R.id.right_ring, R.id.right_text, R.drawable.ic_right, R.string.right, state.right)
            show(R.id.case_ring, R.id.case_text, R.drawable.ic_case, R.string.case_name, state.case)
            if (layout == R.layout.pod_widget) views.setTextViewText(R.id.status, when {
                !Scanner.allowed(context) -> context.getString(R.string.widget_setup)
                state.seen == 0L -> context.getString(R.string.widget_none)
                // Een tijdstip in plaats van "x min geleden": de widget ververst niet elke minuut.
                else -> context.getString(R.string.widget_updated,
                    DateFormat.getTimeFormat(context).format(Date(state.seen)))
            })
            views.setOnClickPendingIntent(android.R.id.background, PendingIntent.getActivity(
                context, 0, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE))
            return views
        }

        private fun ring(context: Context, icon: Int, reading: Reading): Bitmap {
            val size = 192
            val line = size * 0.08f
            val bitmap = createBitmap(size, size)
            val canvas = Canvas(bitmap)
            val level = reading.level
            val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
                style = Paint.Style.STROKE
                strokeWidth = line
                strokeCap = Paint.Cap.ROUND
                color = when {
                    reading.charging -> COLOR_CHARGING
                    level != null && level <= LOW_LEVEL -> COLOR_LOW
                    else -> context.getColor(R.color.widget_accent)
                }
            }
            val edge = line / 2
            paint.alpha = 64
            canvas.drawArc(edge, edge, size - edge, size - edge, 0f, 360f, false, paint)
            if (level != null && level > 0) {
                paint.alpha = 255
                canvas.drawArc(edge, edge, size - edge, size - edge, -90f, 3.6f * level, false, paint)
            }
            context.getDrawable(icon)?.mutate()?.apply {
                setTint(context.getColor(R.color.widget_text))
                val margin = (size * 0.31f).toInt()
                setBounds(margin, margin, size - margin, size - margin)
                draw(canvas)
            }
            return bitmap
        }
    }
}
