package com.cyphare.literec.ui

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.view.Gravity
import android.view.View
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView

object StudioColors {
    val BG = Color.parseColor("#0B0F17")
    val SURFACE = Color.parseColor("#131926")
    val ELEVATED = Color.parseColor("#1C2436")
    val BORDER = Color.parseColor("#253047")
    val PRIMARY = Color.parseColor("#EF4444")
    val PRIMARY_DARK = Color.parseColor("#B91C1C")
    val ACCENT = Color.parseColor("#3B82F6")
    val ACCENT_SOFT = Color.parseColor("#1B3054")
    val SUCCESS = Color.parseColor("#10B981")
    val WARNING = Color.parseColor("#F59E0B")
    val TEXT_PRIMARY = Color.parseColor("#F8FAFC")
    val TEXT_MUTED = Color.parseColor("#94A3B8")
}

fun Context.dp(value: Float): Int = (value * resources.displayMetrics.density).toInt()

fun makeRoundedDrawable(fillColor: Int, strokeColor: Int, radiusPx: Float, strokePx: Int = 2): GradientDrawable {
    return GradientDrawable().apply {
        cornerRadius = radiusPx
        setColor(fillColor)
        if (strokePx > 0) setStroke(strokePx, strokeColor)
    }
}

fun makeCard(context: Context, padDp: Float = 14f): LinearLayout {
    val p = context.dp(padDp)
    return LinearLayout(context).apply {
        orientation = LinearLayout.VERTICAL
        setPadding(p, p, p, p)
        background = makeRoundedDrawable(StudioColors.SURFACE, StudioColors.BORDER, context.dp(12f).toFloat(), context.dp(1f).coerceAtLeast(1))
        layoutParams = LinearLayout.LayoutParams(
            LinearLayout.LayoutParams.MATCH_PARENT,
            LinearLayout.LayoutParams.WRAP_CONTENT
        ).apply {
            bottomMargin = context.dp(10f)
        }
    }
}

fun makeSectionHeader(context: Context, title: String, subtitle: String? = null): LinearLayout {
    return LinearLayout(context).apply {
        orientation = LinearLayout.HORIZONTAL
        gravity = Gravity.CENTER_VERTICAL
        layoutParams = LinearLayout.LayoutParams(
            LinearLayout.LayoutParams.MATCH_PARENT,
            LinearLayout.LayoutParams.WRAP_CONTENT
        ).apply {
            bottomMargin = context.dp(8f)
        }
        addView(TextView(context).apply {
            text = title
            textSize = 13f
            typeface = Typeface.DEFAULT_BOLD
            setTextColor(StudioColors.TEXT_PRIMARY)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        if (!subtitle.isNullOrEmpty()) {
            addView(TextView(context).apply {
                text = subtitle
                textSize = 11f
                typeface = Typeface.MONOSPACE
                setTextColor(StudioColors.TEXT_MUTED)
            })
        }
    }
}

fun makeSelectableChip(
    context: Context,
    label: String,
    iconRes: Int? = null,
    selected: Boolean,
    onClick: () -> Unit
): LinearLayout {
    val chip = LinearLayout(context).apply {
        orientation = LinearLayout.HORIZONTAL
        gravity = Gravity.CENTER
        setPadding(context.dp(10f), context.dp(7f), context.dp(10f), context.dp(7f))
        isClickable = true
        isFocusable = true
        setOnClickListener { onClick() }
    }
    if (iconRes != null) {
        chip.addView(ImageView(context).apply {
            setImageResource(iconRes)
            val sz = context.dp(14f)
            layoutParams = LinearLayout.LayoutParams(sz, sz).apply { marginEnd = context.dp(5f) }
        })
    }
    val tv = TextView(context).apply {
        text = label
        textSize = 12f
        setTextColor(if (selected) StudioColors.TEXT_PRIMARY else StudioColors.TEXT_MUTED)
    }
    chip.addView(tv)
    chip.tag = tv
    styleChip(context, chip, selected)
    return chip
}

fun styleChip(context: Context, chip: LinearLayout, selected: Boolean) {
    chip.background = makeRoundedDrawable(
        fillColor = if (selected) StudioColors.ACCENT_SOFT else StudioColors.ELEVATED,
        strokeColor = if (selected) StudioColors.ACCENT else StudioColors.BORDER,
        radiusPx = context.dp(8f).toFloat(),
        strokePx = context.dp(1f).coerceAtLeast(1)
    )
    (chip.tag as? TextView)?.setTextColor(if (selected) StudioColors.TEXT_PRIMARY else StudioColors.TEXT_MUTED)
}

class VuMeterView(context: Context) : View(context) {
    private var level = 0f
    private val bgPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = StudioColors.BG }
    private val fgPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = StudioColors.SUCCESS }
    private val rect = RectF()

    fun setLevel(value: Float) {
        val clamped = value.coerceIn(0f, 1f)
        if (clamped != level) {
            level = clamped
            fgPaint.color = if (level > 0.85f) StudioColors.WARNING else StudioColors.SUCCESS
            invalidate()
        }
    }

    override fun onDraw(canvas: Canvas) {
        val r = height / 2f
        rect.set(0f, 0f, width.toFloat(), height.toFloat())
        canvas.drawRoundRect(rect, r, r, bgPaint)
        val fillW = width * level
        if (fillW > 1f) {
            rect.set(0f, 0f, fillW, height.toFloat())
            canvas.drawRoundRect(rect, r, r, fgPaint)
        }
    }
}
