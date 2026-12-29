package com.cyphare.literec.overlay

import android.content.Context
import android.graphics.Color
import android.graphics.PixelFormat
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.WindowManager
import android.widget.ImageButton
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import com.cyphare.literec.R
import kotlin.math.abs

class FloatingHudController(
    private val context: Context,
    private val autoMinimize: Boolean,
    private val onPauseResume: () -> Unit,
    private val onStop: () -> Unit,
    private val onToggleDraw: () -> Unit,
    private val onToggleMicMute: () -> Unit,
    private val onToggleFacecam: () -> Unit
) {
    private val wm = context.getSystemService(Context.WINDOW_SERVICE) as WindowManager
    private val mainHandler = Handler(Looper.getMainLooper())

    private var rootView: LinearLayout? = null
    private var hudParams: WindowManager.LayoutParams? = null
    private var dotIndicator: View? = null
    private var expandedPanel: LinearLayout? = null
    private var timerLabel: TextView? = null
    private var pauseBtn: ImageButton? = null
    private var drawBtn: ImageButton? = null
    private var micBtn: ImageButton? = null
    private var countdownView: View? = null

    private var collapsed = false
    private var isPaused = false
    private var pulseOn = true

    private val autoCollapseRunnable = Runnable {
        if (autoMinimize && !collapsed) {
            setCollapsed(true)
        }
    }

    fun canDrawOverlays(): Boolean = Settings.canDrawOverlays(context)

    fun showCountdown(seconds: Int, onComplete: () -> Unit, onCancel: () -> Unit) {
        if (!canDrawOverlays() || seconds <= 0) {
            onComplete()
            return
        }
        dismissCountdown()

        val dp = context.resources.displayMetrics.density
        var remaining = seconds
        var cancelled = false

        val container = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            gravity = Gravity.CENTER
            background = GradientDrawable().apply {
                shape = GradientDrawable.OVAL
                setColor(Color.parseColor("#E60B0F17"))
                setStroke((2.5f * dp).toInt(), Color.parseColor("#EF4444"))
            }
        }
        val numText = TextView(context).apply {
            text = remaining.toString()
            textSize = 48f
            typeface = Typeface.DEFAULT_BOLD
            setTextColor(Color.parseColor("#F8FAFC"))
            gravity = Gravity.CENTER
        }
        val subText = TextView(context).apply {
            text = "TAP TO CANCEL"
            textSize = 9.5f
            setTextColor(Color.parseColor("#94A3B8"))
            gravity = Gravity.CENTER
        }
        container.addView(numText)
        container.addView(subText)

        val sizePx = (144 * dp).toInt()
        val lp = WindowManager.LayoutParams(
            sizePx,
            sizePx,
            WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE,
            PixelFormat.TRANSLUCENT
        ).apply {
            gravity = Gravity.CENTER
        }

        val tick = object : Runnable {
            override fun run() {
                if (cancelled) return
                remaining--
                if (remaining <= 0) {
                    dismissCountdown()
                    onComplete()
                } else {
                    numText.text = remaining.toString()
                    mainHandler.postDelayed(this, 1000L)
                }
            }
        }

        container.setOnClickListener {
            cancelled = true
            mainHandler.removeCallbacks(tick)
            dismissCountdown()
            onCancel()
        }

        countdownView = container
        try {
            wm.addView(container, lp)
            mainHandler.postDelayed(tick, 1000L)
        } catch (_: Throwable) {
            countdownView = null
            onComplete()
        }
    }

    fun dismissCountdown() {
        countdownView?.let {
            try { wm.removeView(it) } catch (_: Throwable) {}
        }
        countdownView = null
    }

    fun showHud() {
        if (!canDrawOverlays() || rootView != null) return
        val dp = context.resources.displayMetrics.density

        val pill = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding((10 * dp).toInt(), (7 * dp).toInt(), (10 * dp).toInt(), (7 * dp).toInt())
            background = GradientDrawable().apply {
                cornerRadius = 24f * dp
                setColor(Color.parseColor("#EE0B0F17"))
                setStroke((1.2f * dp).toInt(), Color.parseColor("#253047"))
            }
            elevation = 8f * dp
        }

        val dot = View(context).apply {
            val sz = (12 * dp).toInt()
            layoutParams = LinearLayout.LayoutParams(sz, sz).apply {
                marginEnd = (6 * dp).toInt()
            }
            background = GradientDrawable().apply {
                shape = GradientDrawable.OVAL
                setColor(Color.parseColor("#EF4444"))
            }
        }
        dotIndicator = dot
        pill.addView(dot)

        val expanded = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }

        val timer = TextView(context).apply {
            text = "00:00"
            textSize = 13f
            typeface = Typeface.MONOSPACE
            setTextColor(Color.parseColor("#F8FAFC"))
            setPadding(0, 0, (8 * dp).toInt(), 0)
        }
        timerLabel = timer
        expanded.addView(timer)

        val pBtn = makeHudIconBtn(R.drawable.ic_pause, "#1C2436", dp) {
            resetAutoCollapse()
            onPauseResume()
        }
        pauseBtn = pBtn
        expanded.addView(pBtn)

        val stopBtn = makeHudIconBtn(R.drawable.ic_stop, "#EF4444", dp) {
            onStop()
        }
        expanded.addView(stopBtn)

        val dBtn = makeHudIconBtn(R.drawable.ic_pen, "#1C2436", dp) {
            resetAutoCollapse()
            onToggleDraw()
        }
        drawBtn = dBtn
        expanded.addView(dBtn)

        val mBtn = makeHudIconBtn(R.drawable.ic_mic, "#1C2436", dp) {
            resetAutoCollapse()
            onToggleMicMute()
        }
        micBtn = mBtn
        expanded.addView(mBtn)

        val camBtn = makeHudIconBtn(R.drawable.ic_camera, "#1C2436", dp) {
            resetAutoCollapse()
            onToggleFacecam()
        }
        expanded.addView(camBtn)

        expandedPanel = expanded
        pill.addView(expanded)

        val lp = WindowManager.LayoutParams(
            WindowManager.LayoutParams.WRAP_CONTENT,
            WindowManager.LayoutParams.WRAP_CONTENT,
            WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN,
            PixelFormat.TRANSLUCENT
        ).apply {
            gravity = Gravity.TOP or Gravity.START
            x = (16 * dp).toInt()
            y = (160 * dp).toInt()
        }
        hudParams = lp

        var startX = 0
        var startY = 0
        var downRawX = 0f
        var downRawY = 0f
        var moved = false

        pill.setOnTouchListener { _, ev ->
            when (ev.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    startX = lp.x
                    startY = lp.y
                    downRawX = ev.rawX
                    downRawY = ev.rawY
                    moved = false
                    true
                }
                MotionEvent.ACTION_MOVE -> {
                    val dx = (ev.rawX - downRawX).toInt()
                    val dy = (ev.rawY - downRawY).toInt()
                    if (abs(dx) > 8 || abs(dy) > 8) moved = true
                    lp.x = startX + dx
                    lp.y = startY + dy
                    try { wm.updateViewLayout(pill, lp) } catch (_: Throwable) {}
                    true
                }
                MotionEvent.ACTION_UP -> {
                    if (!moved) {
                        setCollapsed(!collapsed)
                    } else {
                        snapToEdge(pill, lp)
                        resetAutoCollapse()
                    }
                    true
                }
                else -> false
            }
        }

        rootView = pill
        try {
            wm.addView(pill, lp)
            resetAutoCollapse()
        } catch (_: Throwable) {
            rootView = null
        }
    }

    private fun makeHudIconBtn(iconRes: Int, bgHex: String, dp: Float, onClick: () -> Unit): ImageButton {
        val sz = (32 * dp).toInt()
        return ImageButton(context).apply {
            setImageResource(iconRes)
            scaleType = ImageView.ScaleType.CENTER_INSIDE
            val pad = (7 * dp).toInt()
            setPadding(pad, pad, pad, pad)
            layoutParams = LinearLayout.LayoutParams(sz, sz).apply {
                marginStart = (4 * dp).toInt()
            }
            background = GradientDrawable().apply {
                cornerRadius = 16f * dp
                setColor(Color.parseColor(bgHex))
            }
            setOnClickListener { onClick() }
        }
    }

    private fun snapToEdge(view: View, lp: WindowManager.LayoutParams) {
        val dm = context.resources.displayMetrics
        val margin = (10 * dm.density).toInt()
        lp.x = if (lp.x + view.width / 2 < dm.widthPixels / 2) {
            margin
        } else {
            (dm.widthPixels - view.width - margin).coerceAtLeast(margin)
        }
        lp.y = lp.y.coerceIn((40 * dm.density).toInt(), (dm.heightPixels - view.height - 60 * dm.density).toInt())
        try { wm.updateViewLayout(view, lp) } catch (_: Throwable) {}
    }

    private fun setCollapsed(collapse: Boolean) {
        collapsed = collapse
        expandedPanel?.visibility = if (collapse) View.GONE else View.VISIBLE
        val dp = context.resources.displayMetrics.density
        (dotIndicator?.layoutParams as? LinearLayout.LayoutParams)?.let {
            it.marginEnd = if (collapse) 0 else (6 * dp).toInt()
            dotIndicator?.layoutParams = it
        }
        rootView?.let { v ->
            hudParams?.let { lp ->
                v.post { snapToEdge(v, lp) }
            }
        }
        if (!collapse) resetAutoCollapse()
    }

    private fun resetAutoCollapse() {
        mainHandler.removeCallbacks(autoCollapseRunnable)
        if (autoMinimize) {
            mainHandler.postDelayed(autoCollapseRunnable, 3500L)
        }
    }

    fun updateTelemetry(elapsedMs: Long, paused: Boolean, micMuted: Boolean, drawing: Boolean) {
        mainHandler.post {
            isPaused = paused
            val sec = (elapsedMs / 1000L).toInt()
            val min = sec / 60
            val rem = sec % 60
            timerLabel?.text = String.format("%02d:%02d", min, rem)

            pulseOn = !pulseOn
            val dotBg = dotIndicator?.background as? GradientDrawable
            if (paused) {
                dotBg?.setColor(Color.parseColor("#F59E0B"))
                dotIndicator?.alpha = 1f
                pauseBtn?.setImageResource(R.drawable.ic_play)
            } else {
                dotBg?.setColor(Color.parseColor("#EF4444"))
                dotIndicator?.alpha = if (pulseOn) 1f else 0.35f
                pauseBtn?.setImageResource(R.drawable.ic_pause)
            }

            micBtn?.setImageResource(if (micMuted) R.drawable.ic_mic_off else R.drawable.ic_mic)
            (drawBtn?.background as? GradientDrawable)?.setColor(
                Color.parseColor(if (drawing) "#2563EB" else "#1C2436")
            )
        }
    }

    fun hideAll() {
        mainHandler.removeCallbacksAndMessages(null)
        dismissCountdown()
        rootView?.let {
            try { wm.removeView(it) } catch (_: Throwable) {}
        }
        rootView = null
        hudParams = null
    }
}
