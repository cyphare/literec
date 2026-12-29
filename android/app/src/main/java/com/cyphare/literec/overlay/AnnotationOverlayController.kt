package com.cyphare.literec.overlay

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Path
import android.graphics.PixelFormat
import android.graphics.RectF
import android.graphics.drawable.GradientDrawable
import android.provider.Settings
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.WindowManager
import android.widget.LinearLayout
import android.widget.TextView
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.sin

enum class DrawTool { PEN, HIGHLIGHTER, ARROW, RECT, CIRCLE }

class AnnotationOverlayController(
    private val context: Context,
    private val onModeChanged: (Boolean) -> Unit
) {
    private val wm = context.getSystemService(Context.WINDOW_SERVICE) as WindowManager
    private var canvasView: DrawingCanvasView? = null
    private var canvasParams: WindowManager.LayoutParams? = null
    private var paletteBar: LinearLayout? = null
    private var interactive = false

    fun isDrawMode(): Boolean = interactive

    fun setDrawMode(enabled: Boolean) {
        if (!Settings.canDrawOverlays(context)) return
        ensureCanvasAttached()
        interactive = enabled

        val cv = canvasView ?: return
        val lp = canvasParams ?: return
        lp.flags = if (enabled) {
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN
        } else {
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE or
                WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN
        }
        try { wm.updateViewLayout(cv, lp) } catch (_: Throwable) {}

        if (enabled) {
            showPaletteBar()
        } else {
            hidePaletteBar()
        }
        onModeChanged(enabled)
    }

    private fun ensureCanvasAttached() {
        if (canvasView != null) return
        val cv = DrawingCanvasView(context)
        val lp = WindowManager.LayoutParams(
            WindowManager.LayoutParams.MATCH_PARENT,
            WindowManager.LayoutParams.MATCH_PARENT,
            WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE or
                WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN,
            PixelFormat.TRANSLUCENT
        )
        canvasView = cv
        canvasParams = lp
        try { wm.addView(cv, lp) } catch (_: Throwable) { canvasView = null }
    }

    private fun showPaletteBar() {
        if (paletteBar != null) return
        val dp = context.resources.displayMetrics.density
        val bar = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding((8 * dp).toInt(), (6 * dp).toInt(), (8 * dp).toInt(), (6 * dp).toInt())
            background = GradientDrawable().apply {
                cornerRadius = 18f * dp
                setColor(Color.parseColor("#F0131926"))
                setStroke((1.2f * dp).toInt(), Color.parseColor("#3B82F6"))
            }
        }

        val tools = listOf(
            "Pen" to DrawTool.PEN,
            "Hi" to DrawTool.HIGHLIGHTER,
            "Arr" to DrawTool.ARROW,
            "Box" to DrawTool.RECT,
            "O" to DrawTool.CIRCLE
        )
        for ((label, tool) in tools) {
            bar.addView(makeChipBtn(label, "#1C2436", dp) { canvasView?.currentTool = tool })
        }

        val colors = intArrayOf(
            Color.parseColor("#EF4444"),
            Color.parseColor("#F59E0B"),
            Color.parseColor("#10B981"),
            Color.parseColor("#3B82F6"),
            Color.parseColor("#F8FAFC")
        )
        for (c in colors) {
            val dot = View(context).apply {
                val sz = (18 * dp).toInt()
                layoutParams = LinearLayout.LayoutParams(sz, sz).apply {
                    marginStart = (4 * dp).toInt()
                }
                background = GradientDrawable().apply {
                    shape = GradientDrawable.OVAL
                    setColor(c)
                }
                setOnClickListener { canvasView?.currentColor = c }
            }
            bar.addView(dot)
        }

        bar.addView(makeChipBtn("Undo", "#1C2436", dp) { canvasView?.undo() })
        bar.addView(makeChipBtn("Clr", "#7F1D1D", dp) { canvasView?.clear() })
        bar.addView(makeChipBtn("Done", "#2563EB", dp) { setDrawMode(false) })

        val lp = WindowManager.LayoutParams(
            WindowManager.LayoutParams.WRAP_CONTENT,
            WindowManager.LayoutParams.WRAP_CONTENT,
            WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE,
            PixelFormat.TRANSLUCENT
        ).apply {
            gravity = Gravity.TOP or Gravity.CENTER_HORIZONTAL
            y = (42 * dp).toInt()
        }
        paletteBar = bar
        try { wm.addView(bar, lp) } catch (_: Throwable) { paletteBar = null }
    }

    private fun makeChipBtn(text: String, bgHex: String, dp: Float, onClick: () -> Unit): TextView {
        return TextView(context).apply {
            this.text = text
            textSize = 11f
            setTextColor(Color.parseColor("#F8FAFC"))
            setPadding((7 * dp).toInt(), (4 * dp).toInt(), (7 * dp).toInt(), (4 * dp).toInt())
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply {
                marginStart = (3 * dp).toInt()
            }
            background = GradientDrawable().apply {
                cornerRadius = 8f * dp
                setColor(Color.parseColor(bgHex))
            }
            setOnClickListener { onClick() }
        }
    }

    private fun hidePaletteBar() {
        paletteBar?.let {
            try { wm.removeView(it) } catch (_: Throwable) {}
        }
        paletteBar = null
    }

    fun release() {
        interactive = false
        hidePaletteBar()
        canvasView?.let {
            try { wm.removeView(it) } catch (_: Throwable) {}
        }
        canvasView = null
        canvasParams = null
    }

    private class DrawingCanvasView(context: Context) : View(context) {
        private data class StrokeItem(
            val tool: DrawTool,
            val color: Int,
            val widthPx: Float,
            val path: Path = Path(),
            var x1: Float = 0f,
            var y1: Float = 0f,
            var x2: Float = 0f,
            var y2: Float = 0f
        )

        var currentTool: DrawTool = DrawTool.PEN
        var currentColor: Int = Color.parseColor("#EF4444")

        private val strokes = ArrayList<StrokeItem>()
        private var active: StrokeItem? = null
        private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            style = Paint.Style.STROKE
            strokeCap = Paint.Cap.ROUND
            strokeJoin = Paint.Join.ROUND
        }
        private val fillPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            style = Paint.Style.FILL
        }

        fun undo() {
            if (strokes.isNotEmpty()) {
                strokes.removeAt(strokes.size - 1)
                invalidate()
            }
        }

        fun clear() {
            strokes.clear()
            active = null
            invalidate()
        }

        override fun onTouchEvent(event: MotionEvent): Boolean {
            val dp = resources.displayMetrics.density
            when (event.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    val col = if (currentTool == DrawTool.HIGHLIGHTER) {
                        Color.argb(115, Color.red(currentColor), Color.green(currentColor), Color.blue(currentColor))
                    } else currentColor
                    val w = if (currentTool == DrawTool.HIGHLIGHTER) 18f * dp else 3.8f * dp
                    val item = StrokeItem(currentTool, col, w, x1 = event.x, y1 = event.y, x2 = event.x, y2 = event.y)
                    if (currentTool == DrawTool.PEN || currentTool == DrawTool.HIGHLIGHTER) {
                        item.path.moveTo(event.x, event.y)
                    }
                    active = item
                    strokes.add(item)
                    invalidate()
                    return true
                }
                MotionEvent.ACTION_MOVE -> {
                    val item = active ?: return false
                    item.x2 = event.x
                    item.y2 = event.y
                    if (item.tool == DrawTool.PEN || item.tool == DrawTool.HIGHLIGHTER) {
                        item.path.lineTo(event.x, event.y)
                    }
                    invalidate()
                    return true
                }
                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                    active = null
                    invalidate()
                    return true
                }
            }
            return false
        }

        override fun onDraw(canvas: Canvas) {
            super.onDraw(canvas)
            for (s in strokes) {
                paint.color = s.color
                paint.strokeWidth = s.widthPx
                when (s.tool) {
                    DrawTool.PEN, DrawTool.HIGHLIGHTER -> canvas.drawPath(s.path, paint)
                    DrawTool.RECT -> {
                        val r = RectF(minOf(s.x1, s.x2), minOf(s.y1, s.y2), maxOf(s.x1, s.x2), maxOf(s.y1, s.y2))
                        canvas.drawRoundRect(r, 8f, 8f, paint)
                    }
                    DrawTool.CIRCLE -> {
                        val r = RectF(minOf(s.x1, s.x2), minOf(s.y1, s.y2), maxOf(s.x1, s.x2), maxOf(s.y1, s.y2))
                        canvas.drawOval(r, paint)
                    }
                    DrawTool.ARROW -> {
                        canvas.drawLine(s.x1, s.y1, s.x2, s.y2, paint)
                        val angle = atan2((s.y2 - s.y1).toDouble(), (s.x2 - s.x1).toDouble())
                        val headLen = 18f * resources.displayMetrics.density
                        val p = Path().apply {
                            moveTo(s.x2, s.y2)
                            lineTo((s.x2 + headLen * cos(angle + 2.6)).toFloat(), (s.y2 + headLen * sin(angle + 2.6)).toFloat())
                            lineTo((s.x2 + headLen * cos(angle - 2.6)).toFloat(), (s.y2 + headLen * sin(angle - 2.6)).toFloat())
                            close()
                        }
                        fillPaint.color = s.color
                        canvas.drawPath(p, fillPaint)
                    }
                }
            }
        }
    }
}
