package com.cyphare.literec.ui

import android.app.Dialog
import android.content.Context
import android.graphics.Color
import android.graphics.Typeface
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.view.View
import android.view.Window
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.SeekBar
import android.widget.TextView
import com.cyphare.literec.R
import com.cyphare.literec.media.CaptureItem
import com.cyphare.literec.media.Mp4ToGifConverter
import com.cyphare.literec.media.Mp4Trimmer
import java.util.concurrent.Executors

class TrimAndGifDialog(
    context: Context,
    private val item: CaptureItem,
    private val onExportComplete: (Uri) -> Unit
) : Dialog(context) {

    private val mainHandler = Handler(Looper.getMainLooper())
    private val worker = Executors.newSingleThreadExecutor()
    private val totalMs = item.durationMs.coerceAtLeast(500L)

    private var startMs = 0L
    private var endMs = totalMs
    private var gifFps = 12
    private var gifMaxW = 480
    private var busy = false

    private lateinit var previewImg: ImageView
    private lateinit var startLabel: TextView
    private lateinit var endLabel: TextView
    private lateinit var spanLabel: TextView
    private lateinit var statusLabel: TextView
    private lateinit var progressBar: ProgressBar
    private lateinit var trimBtn: LinearLayout
    private lateinit var gifBtn: LinearLayout

    init {
        requestWindowFeature(Window.FEATURE_NO_TITLE)
        setCancelable(true)
        buildContent()
        window?.setBackgroundDrawable(makeRoundedDrawable(StudioColors.BG, StudioColors.BORDER, context.dp(14f).toFloat(), context.dp(1f)))
        window?.setLayout(
            (context.resources.displayMetrics.widthPixels * 0.94).toInt(),
            LinearLayout.LayoutParams.WRAP_CONTENT
        )
        loadFramePreview(0L)
        setOnDismissListener { worker.shutdownNow() }
    }

    private fun buildContent() {
        val ctx = context
        val root = LinearLayout(ctx).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(ctx.dp(16f), ctx.dp(16f), ctx.dp(16f), ctx.dp(16f))
        }

        // Title Row
        root.addView(makeSectionHeader(ctx, "Trim MP4 & Export GIF", item.displayName.take(24)))

        // Preview Box
        previewImg = ImageView(ctx).apply {
            scaleType = ImageView.ScaleType.FIT_CENTER
            setBackgroundColor(Color.BLACK)
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, ctx.dp(170f)).apply {
                bottomMargin = ctx.dp(12f)
            }
        }
        root.addView(previewImg)

        // Start slider
        startLabel = TextView(ctx).apply {
            text = "Start: 00:00.0"
            textSize = 12f
            typeface = Typeface.MONOSPACE
            setTextColor(StudioColors.TEXT_MUTED)
        }
        root.addView(startLabel)

        val startSeek = SeekBar(ctx).apply {
            max = 1000
            progress = 0
        }
        root.addView(startSeek)

        // End slider
        endLabel = TextView(ctx).apply {
            text = "End: ${formatMs(totalMs)}"
            textSize = 12f
            typeface = Typeface.MONOSPACE
            setTextColor(StudioColors.TEXT_MUTED)
            setPadding(0, ctx.dp(6f), 0, 0)
        }
        root.addView(endLabel)

        val endSeek = SeekBar(ctx).apply {
            max = 1000
            progress = 1000
        }
        root.addView(endSeek)

        spanLabel = TextView(ctx).apply {
            text = "Selected: ${formatMs(totalMs)}"
            textSize = 12f
            typeface = Typeface.MONOSPACE
            setTextColor(StudioColors.ACCENT)
            setPadding(0, ctx.dp(6f), 0, ctx.dp(10f))
        }
        root.addView(spanLabel)

        startSeek.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(sb: SeekBar?, progress: Int, fromUser: Boolean) {
                if (!fromUser) return
                val cand = (totalMs * progress) / 1000L
                startMs = cand.coerceAtMost((endMs - 200L).coerceAtLeast(0L))
                updateLabels()
            }
            override fun onStartTrackingTouch(sb: SeekBar?) {}
            override fun onStopTrackingTouch(sb: SeekBar?) { loadFramePreview(startMs) }
        })

        endSeek.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(sb: SeekBar?, progress: Int, fromUser: Boolean) {
                if (!fromUser) return
                val cand = (totalMs * progress) / 1000L
                endMs = cand.coerceAtLeast((startMs + 200L).coerceAtMost(totalMs))
                updateLabels()
            }
            override fun onStartTrackingTouch(sb: SeekBar?) {}
            override fun onStopTrackingTouch(sb: SeekBar?) { loadFramePreview(endMs) }
        })

        // GIF Settings row
        val gifOptsRow = LinearLayout(ctx).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = ctx.dp(10f) }
        }
        gifOptsRow.addView(TextView(ctx).apply {
            text = "GIF:"
            textSize = 12f
            setTextColor(StudioColors.TEXT_MUTED)
            setPadding(0, 0, ctx.dp(8f), 0)
        })

        val fpsChips = ArrayList<Pair<Int, LinearLayout>>()
        for (f in listOf(8, 12, 15)) {
            lateinit var chip: LinearLayout
            chip = makeSelectableChip(ctx, "${f}fps", null, f == gifFps) {
                gifFps = f
                fpsChips.forEach { (v, c) -> styleChip(ctx, c, v == gifFps) }
            }
            chip.layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                marginEnd = ctx.dp(5f)
            }
            fpsChips.add(f to chip)
            gifOptsRow.addView(chip)
        }

        val wChips = ArrayList<Pair<Int, LinearLayout>>()
        for (w in listOf(360, 480, 640)) {
            lateinit var chip: LinearLayout
            chip = makeSelectableChip(ctx, "${w}p", null, w == gifMaxW) {
                gifMaxW = w
                wChips.forEach { (v, c) -> styleChip(ctx, c, v == gifMaxW) }
            }
            chip.layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                marginEnd = ctx.dp(5f)
            }
            wChips.add(w to chip)
            gifOptsRow.addView(chip)
        }
        root.addView(gifOptsRow)

        progressBar = ProgressBar(ctx, null, android.R.attr.progressBarStyleHorizontal).apply {
            max = 100
            progress = 0
            visibility = View.GONE
        }
        root.addView(progressBar)

        statusLabel = TextView(ctx).apply {
            text = "Drag Start/End to scrub. Trimming is lossless and instant."
            textSize = 11.5f
            setTextColor(StudioColors.TEXT_MUTED)
            setPadding(0, ctx.dp(4f), 0, ctx.dp(12f))
        }
        root.addView(statusLabel)

        // Action buttons
        val btnRow = LinearLayout(ctx).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }

        trimBtn = makeActionBtn(ctx, "Trim MP4", R.drawable.ic_scissors, StudioColors.ACCENT) {
            runTrim()
        }
        trimBtn.layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
            marginEnd = ctx.dp(6f)
        }
        btnRow.addView(trimBtn)

        gifBtn = makeActionBtn(ctx, "Export GIF", R.drawable.ic_record, StudioColors.ELEVATED) {
            runGifExport()
        }
        gifBtn.layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
            marginEnd = ctx.dp(6f)
        }
        btnRow.addView(gifBtn)

        val closeBtn = makeActionBtn(ctx, "Close", null, StudioColors.SURFACE) {
            if (!busy) dismiss()
        }
        btnRow.addView(closeBtn)

        root.addView(btnRow)
        setContentView(root)
    }

    private fun makeActionBtn(ctx: Context, label: String, iconRes: Int?, bgColor: Int, onClick: () -> Unit): LinearLayout {
        return LinearLayout(ctx).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            setPadding(ctx.dp(10f), ctx.dp(10f), ctx.dp(10f), ctx.dp(10f))
            background = makeRoundedDrawable(bgColor, StudioColors.BORDER, ctx.dp(8f).toFloat(), ctx.dp(1f))
            if (iconRes != null) {
                addView(ImageView(ctx).apply {
                    setImageResource(iconRes)
                    val sz = ctx.dp(14f)
                    layoutParams = LinearLayout.LayoutParams(sz, sz).apply { marginEnd = ctx.dp(5f) }
                })
            }
            addView(TextView(ctx).apply {
                text = label
                textSize = 12f
                typeface = Typeface.DEFAULT_BOLD
                setTextColor(StudioColors.TEXT_PRIMARY)
            })
            setOnClickListener { onClick() }
        }
    }

    private fun updateLabels() {
        startLabel.text = "Start: ${formatMs(startMs)}"
        endLabel.text = "End: ${formatMs(endMs)}"
        spanLabel.text = "Selected: ${formatMs((endMs - startMs).coerceAtLeast(0L))}"
    }

    private fun loadFramePreview(ms: Long) {
        worker.execute {
            val r = MediaMetadataRetriever()
            try {
                r.setDataSource(context, item.uri)
                val bmp = r.getScaledFrameAtTime(ms * 1000L, MediaMetadataRetriever.OPTION_CLOSEST_SYNC, 480, 320)
                if (bmp != null) {
                    mainHandler.post { previewImg.setImageBitmap(bmp) }
                }
            } catch (_: Throwable) {
            } finally {
                try { r.release() } catch (_: Throwable) {}
            }
        }
    }

    private fun runTrim() {
        if (busy) return
        setBusy(true, "Trimming MP4 losslessly...")
        worker.execute {
            val outUri = Mp4Trimmer.trimLossless(context, item.uri, startMs, endMs) { p ->
                mainHandler.post { progressBar.progress = (p * 100f).toInt() }
            }
            mainHandler.post {
                setBusy(false, if (outUri != null) "Saved trimmed MP4 to Movies/LiteRec!" else "Trim failed for selected range.")
                if (outUri != null) onExportComplete(outUri)
            }
        }
    }

    private fun runGifExport() {
        if (busy) return
        setBusy(true, "Encoding looping GIF89a...")
        worker.execute {
            val outUri = Mp4ToGifConverter.convert(context, item.uri, startMs, endMs, gifFps, gifMaxW) { p ->
                mainHandler.post { progressBar.progress = (p * 100f).toInt() }
            }
            mainHandler.post {
                setBusy(false, if (outUri != null) "Saved looping GIF to Pictures/LiteRec!" else "GIF export failed.")
                if (outUri != null) onExportComplete(outUri)
            }
        }
    }

    private fun setBusy(active: Boolean, msg: String) {
        busy = active
        setCancelable(!active)
        trimBtn.isEnabled = !active
        gifBtn.isEnabled = !active
        trimBtn.alpha = if (active) 0.5f else 1f
        gifBtn.alpha = if (active) 0.5f else 1f
        progressBar.visibility = if (active) View.VISIBLE else View.GONE
        statusLabel.text = msg
    }

    private fun formatMs(ms: Long): String {
        val totalTenths = (ms / 100L).toInt()
        val tenths = totalTenths % 10
        val totalSec = totalTenths / 10
        val min = totalSec / 60
        val sec = totalSec % 60
        return String.format("%02d:%02d.%d", min, sec, tenths)
    }
}
