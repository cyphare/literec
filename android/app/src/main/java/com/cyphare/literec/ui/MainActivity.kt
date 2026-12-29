package com.cyphare.literec.ui

import android.Manifest
import android.app.Activity
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.Typeface
import android.media.projection.MediaProjectionManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import android.text.TextUtils
import android.view.Gravity
import android.view.View
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.SeekBar
import android.widget.TextView
import android.widget.Toast
import com.cyphare.literec.R
import com.cyphare.literec.engine.IdleMicMeter
import com.cyphare.literec.media.CaptureItem
import com.cyphare.literec.media.MediaLibraryRepository
import com.cyphare.literec.model.AppPrefs
import com.cyphare.literec.model.RecordingSnapshot
import com.cyphare.literec.model.RecordingStateBus
import com.cyphare.literec.model.RecordingStatus
import com.cyphare.literec.service.ScreenRecordService
import java.util.concurrent.Executors

class MainActivity : Activity() {

    private lateinit var prefs: AppPrefs
    private val mainHandler = Handler(Looper.getMainLooper())
    private val ioExecutor = Executors.newFixedThreadPool(2)
    private val idleMicMeter = IdleMicMeter()

    private var activeTab = 0 // 0 = Studio, 1 = Captures
    private var pendingScreenshotMode = false

    private lateinit var statusBadgeText: TextView
    private lateinit var tabStudioBtn: TextView
    private lateinit var tabCapturesBtn: TextView
    private lateinit var studioContainer: ScrollView
    private lateinit var capturesContainer: ScrollView
    private lateinit var capturesListLayout: LinearLayout
    private lateinit var permRow: LinearLayout

    private lateinit var internalMeter: VuMeterView
    private lateinit var micMeter: VuMeterView
    private lateinit var recordActionRow: LinearLayout
    private lateinit var startRecBtn: LinearLayout
    private lateinit var startRecLabel: TextView
    private lateinit var pauseBtn: LinearLayout
    private lateinit var pauseLabel: TextView

    private val stateListener: (RecordingSnapshot) -> Unit = { snap ->
        mainHandler.post { applySnapshotToUi(snap) }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        prefs = AppPrefs(this)
        buildRootUi()
        RecordingStateBus.addListener(stateListener)
        refreshCapturesList()
    }

    override fun onResume() {
        super.onResume()
        refreshPermissionPills()
        startIdleMicMeterIfPermitted()
        refreshCapturesList()
    }

    override fun onPause() {
        super.onPause()
        idleMicMeter.stop()
    }

    override fun onDestroy() {
        RecordingStateBus.removeListener(stateListener)
        idleMicMeter.stop()
        ioExecutor.shutdownNow()
        super.onDestroy()
    }

    private fun buildRootUi() {
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(StudioColors.BG)
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.MATCH_PARENT
            )
        }

        // === Top Header Bar ===
        val header = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setBackgroundColor(StudioColors.SURFACE)
            setPadding(dp(16f), dp(14f), dp(16f), dp(12f))
        }

        val iconBox = LinearLayout(this).apply {
            gravity = Gravity.CENTER
            val sz = dp(28f)
            layoutParams = LinearLayout.LayoutParams(sz, sz).apply { marginEnd = dp(10f) }
            background = makeRoundedDrawable(StudioColors.ELEVATED, StudioColors.BORDER, dp(8f).toFloat(), dp(1f))
            addView(ImageView(this@MainActivity).apply {
                setImageResource(R.drawable.ic_record)
                setColorFilter(StudioColors.PRIMARY)
                val isz = dp(13f)
                layoutParams = LinearLayout.LayoutParams(isz, isz)
            })
        }
        header.addView(iconBox)

        val titleCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            addView(TextView(this@MainActivity).apply {
                text = "LiteRec"
                textSize = 17f
                typeface = Typeface.DEFAULT_BOLD
                setTextColor(StudioColors.TEXT_PRIMARY)
            })
            addView(TextView(this@MainActivity).apply {
                text = "Lightweight Native Screen Recorder"
                textSize = 11f
                setTextColor(StudioColors.TEXT_MUTED)
            })
        }
        header.addView(titleCol)

        statusBadgeText = TextView(this).apply {
            text = "READY"
            textSize = 11f
            typeface = Typeface.MONOSPACE
            setTextColor(StudioColors.TEXT_MUTED)
            setPadding(dp(9f), dp(4f), dp(9f), dp(4f))
            background = makeRoundedDrawable(StudioColors.ELEVATED, StudioColors.BORDER, dp(12f).toFloat(), dp(1f))
        }
        header.addView(statusBadgeText)
        root.addView(header)

        // Divider
        root.addView(View(this).apply {
            setBackgroundColor(StudioColors.BORDER)
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(1f).coerceAtLeast(1))
        })

        // === Segmented Tab Bar ===
        val tabBar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            setPadding(dp(14f), dp(10f), dp(14f), dp(6f))
        }
        tabStudioBtn = makeTabButton("Record Studio", true) { switchTab(0) }
        tabCapturesBtn = makeTabButton("Captures (0)", false) { switchTab(1) }
        tabStudioBtn.layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
            marginEnd = dp(6f)
        }
        tabCapturesBtn.layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        tabBar.addView(tabStudioBtn)
        tabBar.addView(tabCapturesBtn)
        root.addView(tabBar)

        // === Studio Scrollable Body ===
        studioContainer = ScrollView(this).apply {
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f)
            isVerticalScrollBarEnabled = false
        }
        studioContainer.addView(buildStudioTabContent())
        root.addView(studioContainer)

        // === Captures Library Body ===
        capturesContainer = ScrollView(this).apply {
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f)
            visibility = View.GONE
        }
        capturesListLayout = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(14f), dp(6f), dp(14f), dp(14f))
        }
        capturesContainer.addView(capturesListLayout)
        root.addView(capturesContainer)

        // === Bottom Primary Action Dock ===
        val dock = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setBackgroundColor(StudioColors.SURFACE)
            setPadding(dp(14f), dp(10f), dp(14f), dp(12f))
        }

        val shotBtn = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            setPadding(dp(12f), dp(12f), dp(12f), dp(12f))
            background = makeRoundedDrawable(StudioColors.ELEVATED, StudioColors.BORDER, dp(10f).toFloat(), dp(1f))
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                marginEnd = dp(8f)
            }
            addView(ImageView(this@MainActivity).apply {
                setImageResource(R.drawable.ic_screenshot)
                val sz = dp(18f)
                layoutParams = LinearLayout.LayoutParams(sz, sz)
            })
            setOnClickListener { requestMediaProjection(screenshot = true) }
        }
        dock.addView(shotBtn)

        recordActionRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }

        pauseBtn = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            visibility = View.GONE
            setPadding(dp(14f), dp(12f), dp(14f), dp(12f))
            background = makeRoundedDrawable(StudioColors.ELEVATED, StudioColors.BORDER, dp(10f).toFloat(), dp(1f))
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 0.9f).apply {
                marginEnd = dp(8f)
            }
            pauseLabel = TextView(this@MainActivity).apply {
                text = "Pause"
                textSize = 14f
                typeface = Typeface.DEFAULT_BOLD
                setTextColor(StudioColors.TEXT_PRIMARY)
            }
            addView(pauseLabel)
            setOnClickListener {
                startService(Intent(this@MainActivity, ScreenRecordService::class.java).setAction(ScreenRecordService.ACTION_PAUSE_RESUME))
            }
        }
        recordActionRow.addView(pauseBtn)

        startRecBtn = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            setPadding(dp(16f), dp(12f), dp(16f), dp(12f))
            background = makeRoundedDrawable(StudioColors.PRIMARY, Color.parseColor("#F87171"), dp(10f).toFloat(), dp(1f))
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1.3f)
            addView(ImageView(this@MainActivity).apply {
                setImageResource(R.drawable.ic_record)
                val sz = dp(14f)
                layoutParams = LinearLayout.LayoutParams(sz, sz).apply { marginEnd = dp(8f) }
            })
            startRecLabel = TextView(this@MainActivity).apply {
                text = "Start Recording"
                textSize = 14.5f
                typeface = Typeface.DEFAULT_BOLD
                setTextColor(Color.WHITE)
            }
            addView(startRecLabel)
            setOnClickListener { onPrimaryRecordClick() }
        }
        recordActionRow.addView(startRecBtn)

        dock.addView(recordActionRow)
        root.addView(dock)

        setContentView(root)
    }

    private fun buildStudioTabContent(): LinearLayout {
        val body = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(14f), dp(6f), dp(14f), dp(14f))
        }

        // 1. Permissions Readiness Strip
        val permCard = makeCard(this, 10f)
        permCard.addView(makeSectionHeader(this, "Permissions", "Tap any pill to grant"))
        permRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }
        permCard.addView(permRow)
        body.addView(permCard)

        // 2. Video Quality & Codec Card
        val videoCard = makeCard(this)
        videoCard.addView(makeSectionHeader(this, "Video Encoder", "Hardware MediaCodec"))

        videoCard.addView(buildOptionRow("Resolution", listOf("720p", "1080p", "Native"), prefs.resolutionPreset) {
            prefs.resolutionPreset = it
        })
        videoCard.addView(buildOptionRow("Frame Rate", listOf("24", "30", "60"), prefs.fps.toString()) {
            prefs.fps = it.toIntOrNull() ?: 30
        })
        videoCard.addView(buildOptionRow("Quality", listOf("Light", "Balanced", "High", "Ultra"), prefs.qualityPreset) {
            prefs.qualityPreset = it
        })
        videoCard.addView(buildOptionRow("Codec", listOf("H.264", "HEVC"), if (prefs.useHevc) "HEVC" else "H.264") {
            prefs.useHevc = (it == "HEVC")
        })
        body.addView(videoCard)

        // 3. Dual-Stream Audio Mixer Card
        val audioCard = makeCard(this)
        audioCard.addView(makeSectionHeader(this, "Audio Mixer", "48 kHz Stereo AAC"))

        internalMeter = VuMeterView(this)
        audioCard.addView(buildAudioMixerRow(
            title = "Internal Audio",
            iconRes = R.drawable.ic_speaker,
            initialEnabled = prefs.recordInternalAudio,
            initialGain = prefs.internalGain,
            meter = internalMeter,
            onToggle = { enabled ->
                prefs.recordInternalAudio = enabled
                if (enabled) ensureAudioPermission()
            },
            onGain = { prefs.internalGain = it }
        ))

        micMeter = VuMeterView(this)
        audioCard.addView(buildAudioMixerRow(
            title = "Microphone",
            iconRes = R.drawable.ic_mic,
            initialEnabled = prefs.recordMic,
            initialGain = prefs.micGain,
            meter = micMeter,
            onToggle = { enabled ->
                prefs.recordMic = enabled
                if (enabled) ensureAudioPermission()
                startIdleMicMeterIfPermitted()
            },
            onGain = { prefs.micGain = it }
        ))
        body.addView(audioCard)

        // 4. Overlays & Smart Controls Card
        val ovCard = makeCard(this)
        ovCard.addView(makeSectionHeader(this, "Overlays & Smart Controls", "Quick Settings Tile supported"))

        val row1 = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                bottomMargin = dp(6f)
            }
        }
        row1.addView(makeToggleOptionChip("Floating HUD", prefs.showFloatingHud) { enabled ->
            prefs.showFloatingHud = enabled
            if (enabled && !Settings.canDrawOverlays(this)) openOverlaySettings()
        })
        row1.addView(makeToggleOptionChip("Auto-Min HUD", prefs.autoMinimizeHud) { prefs.autoMinimizeHud = it })
        row1.addView(makeToggleOptionChip("Facecam PiP", prefs.showFacecam) { enabled ->
            prefs.showFacecam = enabled
            if (enabled) ensureCameraPermission()
        })
        ovCard.addView(row1)

        val row2 = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        row2.addView(makeToggleOptionChip("3s Timer", prefs.countdownSeconds > 0) {
            prefs.countdownSeconds = if (it) 3 else 0
        })
        row2.addView(makeToggleOptionChip("Shake to Stop", prefs.shakeToStop) { prefs.shakeToStop = it })
        row2.addView(makeToggleOptionChip("Screen-Off Save", prefs.stopOnScreenOff) { prefs.stopOnScreenOff = it })
        ovCard.addView(row2)

        body.addView(ovCard)
        return body
    }

    private fun buildOptionRow(
        label: String,
        options: List<String>,
        currentValue: String,
        onSelected: (String) -> Unit
    ): LinearLayout {
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(7f) }
        }
        row.addView(TextView(this).apply {
            text = label
            textSize = 12f
            setTextColor(StudioColors.TEXT_MUTED)
            layoutParams = LinearLayout.LayoutParams(dp(82f), LinearLayout.LayoutParams.WRAP_CONTENT)
        })

        val chips = ArrayList<Pair<String, LinearLayout>>()
        for (opt in options) {
            lateinit var c: LinearLayout
            c = makeSelectableChip(this, opt, null, opt == currentValue) {
                onSelected(opt)
                chips.forEach { (v, chipView) -> styleChip(this, chipView, v == opt) }
            }
            c.layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                marginEnd = dp(4f)
            }
            chips.add(opt to c)
            row.addView(c)
        }
        return row
    }

    private fun buildAudioMixerRow(
        title: String,
        iconRes: Int,
        initialEnabled: Boolean,
        initialGain: Float,
        meter: VuMeterView,
        onToggle: (Boolean) -> Unit,
        onGain: (Float) -> Unit
    ): LinearLayout {
        var enabled = initialEnabled
        val wrap = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(10f) }
        }

        val top = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }

        lateinit var chip: LinearLayout
        chip = makeSelectableChip(this, title, iconRes, enabled) {
            enabled = !enabled
            styleChip(this, chip, enabled)
            onToggle(enabled)
        }
        chip.layoutParams = LinearLayout.LayoutParams(dp(128f), LinearLayout.LayoutParams.WRAP_CONTENT).apply {
            marginEnd = dp(8f)
        }
        top.addView(chip)

        val gainText = TextView(this).apply {
            text = "${(initialGain * 100).toInt()}%"
            textSize = 11f
            typeface = Typeface.MONOSPACE
            setTextColor(StudioColors.TEXT_MUTED)
            layoutParams = LinearLayout.LayoutParams(dp(38f), LinearLayout.LayoutParams.WRAP_CONTENT)
        }

        val slider = SeekBar(this).apply {
            max = 200
            progress = (initialGain * 100f).toInt().coerceIn(0, 200)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
                override fun onProgressChanged(sb: SeekBar?, p: Int, fromUser: Boolean) {
                    gainText.text = "$p%"
                    if (fromUser) onGain(p / 100f)
                }
                override fun onStartTrackingTouch(sb: SeekBar?) {}
                override fun onStopTrackingTouch(sb: SeekBar?) {}
            })
        }
        top.addView(slider)
        top.addView(gainText)
        wrap.addView(top)

        meter.layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(5f)).apply {
            topMargin = dp(6f)
        }
        wrap.addView(meter)
        return wrap
    }

    private fun makeToggleOptionChip(label: String, initial: Boolean, onChanged: (Boolean) -> Unit): LinearLayout {
        var checked = initial
        lateinit var chip: LinearLayout
        chip = makeSelectableChip(this, label, null, checked) {
            checked = !checked
            styleChip(this, chip, checked)
            onChanged(checked)
        }
        chip.layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
            marginEnd = dp(5f)
        }
        return chip
    }

    private fun makeTabButton(label: String, selected: Boolean, onClick: () -> Unit): TextView {
        return TextView(this).apply {
            text = label
            textSize = 12.5f
            typeface = Typeface.DEFAULT_BOLD
            gravity = Gravity.CENTER
            setPadding(dp(10f), dp(8f), dp(10f), dp(8f))
            setTextColor(if (selected) StudioColors.TEXT_PRIMARY else StudioColors.TEXT_MUTED)
            background = makeRoundedDrawable(
                if (selected) StudioColors.ACCENT_SOFT else StudioColors.SURFACE,
                if (selected) StudioColors.ACCENT else StudioColors.BORDER,
                dp(8f).toFloat(),
                dp(1f)
            )
            setOnClickListener { onClick() }
        }
    }

    private fun switchTab(idx: Int) {
        activeTab = idx
        studioContainer.visibility = if (idx == 0) View.VISIBLE else View.GONE
        capturesContainer.visibility = if (idx == 1) View.VISIBLE else View.GONE
        styleTab(tabStudioBtn, idx == 0)
        styleTab(tabCapturesBtn, idx == 1)
        if (idx == 1) refreshCapturesList()
    }

    private fun styleTab(tv: TextView, selected: Boolean) {
        tv.setTextColor(if (selected) StudioColors.TEXT_PRIMARY else StudioColors.TEXT_MUTED)
        tv.background = makeRoundedDrawable(
            if (selected) StudioColors.ACCENT_SOFT else StudioColors.SURFACE,
            if (selected) StudioColors.ACCENT else StudioColors.BORDER,
            dp(8f).toFloat(),
            dp(1f)
        )
    }

    private fun refreshPermissionPills() {
        permRow.removeAllViews()
        val hasAudio = checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
        val hasCam = checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED
        val hasOverlay = Settings.canDrawOverlays(this)
        val hasNotif = Build.VERSION.SDK_INT < 33 ||
            checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED

        permRow.addView(makePermPill("Audio", hasAudio) { ensureAudioPermission() })
        permRow.addView(makePermPill("Overlay", hasOverlay) { openOverlaySettings() })
        permRow.addView(makePermPill("Camera", hasCam) { ensureCameraPermission() })
        permRow.addView(makePermPill("Notif", hasNotif) { ensureNotificationPermission() })
    }

    private fun makePermPill(name: String, granted: Boolean, onTap: () -> Unit): TextView {
        return TextView(this).apply {
            text = if (granted) "$name OK" else "Grant $name"
            textSize = 11f
            gravity = Gravity.CENTER
            setTextColor(if (granted) StudioColors.SUCCESS else StudioColors.WARNING)
            setPadding(dp(6f), dp(5f), dp(6f), dp(5f))
            background = makeRoundedDrawable(
                StudioColors.ELEVATED,
                if (granted) StudioColors.SUCCESS else StudioColors.WARNING,
                dp(7f).toFloat(),
                dp(1f)
            )
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                marginEnd = dp(4f)
            }
            setOnClickListener { if (!granted) onTap() }
        }
    }

    private fun ensureAudioPermission() {
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(arrayOf(Manifest.permission.RECORD_AUDIO), REQ_PERMS)
        }
    }

    private fun ensureCameraPermission() {
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(arrayOf(Manifest.permission.CAMERA), REQ_PERMS)
        }
    }

    private fun ensureNotificationPermission() {
        if (Build.VERSION.SDK_INT >= 33 &&
            checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) {
            requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), REQ_PERMS)
        }
    }

    private fun openOverlaySettings() {
        try {
            startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName")))
        } catch (_: Throwable) {
            Toast.makeText(this, "Enable 'Display over other apps' in Android Settings", Toast.LENGTH_LONG).show()
        }
    }

    private fun startIdleMicMeterIfPermitted() {
        val snap = RecordingStateBus.snapshot()
        if (snap.status == RecordingStatus.IDLE &&
            prefs.recordMic &&
            checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
        ) {
            idleMicMeter.start { peak ->
                mainHandler.post { micMeter.setLevel((peak * prefs.micGain).coerceIn(0f, 1f)) }
            }
        } else {
            idleMicMeter.stop()
        }
    }

    private fun onPrimaryRecordClick() {
        val snap = RecordingStateBus.snapshot()
        if (snap.status == RecordingStatus.RECORDING || snap.status == RecordingStatus.PAUSED) {
            startService(Intent(this, ScreenRecordService::class.java).setAction(ScreenRecordService.ACTION_STOP))
            return
        }
        if (Build.VERSION.SDK_INT >= 33 &&
            checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) {
            ensureNotificationPermission()
        }
        requestMediaProjection(screenshot = false)
    }

    private fun requestMediaProjection(screenshot: Boolean) {
        pendingScreenshotMode = screenshot
        idleMicMeter.stop()
        val mgr = getSystemService(Context.MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
        @Suppress("DEPRECATION")
        startActivityForResult(mgr.createScreenCaptureIntent(), REQ_CAPTURE)
    }

    @Deprecated("Platform Activity result API for zero-AndroidX lightweight build")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        super.onActivityResult(requestCode, resultCode, data)
        if (requestCode == REQ_CAPTURE && resultCode == RESULT_OK && data != null) {
            val svc = Intent(this, ScreenRecordService::class.java).apply {
                action = if (pendingScreenshotMode) ScreenRecordService.ACTION_SCREENSHOT else ScreenRecordService.ACTION_START
                putExtra(ScreenRecordService.EXTRA_RESULT_CODE, resultCode)
                putExtra(ScreenRecordService.EXTRA_RESULT_DATA, data)
            }
            startForegroundService(svc)
            if (!pendingScreenshotMode) {
                moveTaskToBack(true)
            }
        }
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        refreshPermissionPills()
        startIdleMicMeterIfPermitted()
    }

    private fun applySnapshotToUi(snap: RecordingSnapshot) {
        val active = snap.status == RecordingStatus.RECORDING || snap.status == RecordingStatus.PAUSED
        if (active) {
            val sec = (snap.elapsedMs / 1000L).toInt()
            val timeStr = String.format("%02d:%02d", sec / 60, sec % 60)
            statusBadgeText.text = if (snap.status == RecordingStatus.PAUSED) "PAUSED $timeStr" else "REC $timeStr"
            statusBadgeText.setTextColor(if (snap.status == RecordingStatus.PAUSED) StudioColors.WARNING else StudioColors.PRIMARY)
            startRecLabel.text = "Stop & Save"
            pauseBtn.visibility = View.VISIBLE
            pauseLabel.text = if (snap.status == RecordingStatus.PAUSED) "Resume" else "Pause"
            internalMeter.setLevel(snap.internalPeak)
            micMeter.setLevel(snap.micPeak)
        } else {
            statusBadgeText.text = if (snap.status == RecordingStatus.COUNTDOWN) "STARTING..." else "READY"
            statusBadgeText.setTextColor(StudioColors.TEXT_MUTED)
            startRecLabel.text = "Start Recording"
            pauseBtn.visibility = View.GONE
            internalMeter.setLevel(0f)
            if (snap.lastSavedUri != null) {
                refreshCapturesList()
            }
        }
    }

    private fun refreshCapturesList() {
        ioExecutor.execute {
            val list = MediaLibraryRepository.listCaptures(this)
            mainHandler.post {
                tabCapturesBtn.text = "Captures (${list.size})"
                capturesListLayout.removeAllViews()
                if (list.isEmpty()) {
                    capturesListLayout.addView(TextView(this).apply {
                        text = "No captures yet.\nTap Start Recording or use the LiteRec Quick Settings Tile."
                        textSize = 13f
                        setTextColor(StudioColors.TEXT_MUTED)
                        gravity = Gravity.CENTER
                        setPadding(dp(20f), dp(48f), dp(20f), dp(20f))
                    })
                    return@post
                }
                for (item in list) {
                    capturesListLayout.addView(buildCaptureCard(item))
                }
            }
        }
    }

    private fun buildCaptureCard(item: CaptureItem): LinearLayout {
        val card = makeCard(this, 10f)
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }

        val thumb = ImageView(this).apply {
            scaleType = ImageView.ScaleType.CENTER_CROP
            setBackgroundColor(StudioColors.BG)
            layoutParams = LinearLayout.LayoutParams(dp(84f), dp(56f)).apply { marginEnd = dp(10f) }
            setOnClickListener { openItem(item) }
        }
        ioExecutor.execute {
            val bmp = MediaLibraryRepository.loadThumbnail(this, item.uri)
            if (bmp != null) mainHandler.post { thumb.setImageBitmap(bmp) }
        }
        row.addView(thumb)

        val infoCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        infoCol.addView(TextView(this).apply {
            text = item.displayName
            textSize = 12.5f
            typeface = Typeface.DEFAULT_BOLD
            setTextColor(StudioColors.TEXT_PRIMARY)
            maxLines = 1
            ellipsize = TextUtils.TruncateAt.END
        })

        val metaParts = ArrayList<String>()
        metaParts.add(item.extension)
        if (item.durationMs > 0) metaParts.add(String.format("%.1fs", item.durationMs / 1000.0))
        if (item.width > 0 && item.height > 0) metaParts.add("${item.width}x${item.height}")
        metaParts.add(formatBytes(item.sizeBytes))
        infoCol.addView(TextView(this).apply {
            text = metaParts.joinToString("  |  ")
            textSize = 10.5f
            typeface = Typeface.MONOSPACE
            setTextColor(StudioColors.TEXT_MUTED)
            setPadding(0, dp(2f), 0, dp(6f))
        })

        val actions = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        actions.addView(makeSmallIconBtn(R.drawable.ic_play) { openItem(item) })
        actions.addView(makeSmallIconBtn(R.drawable.ic_share) { shareItem(item) })
        if (item.extension == "MP4") {
            actions.addView(makeSmallIconBtn(R.drawable.ic_scissors) {
                TrimAndGifDialog(this, item) {
                    refreshCapturesList()
                }.show()
            })
        }
        actions.addView(makeSmallIconBtn(R.drawable.ic_delete) {
            if (MediaLibraryRepository.deleteItem(this, item.uri)) {
                Toast.makeText(this, "Deleted ${item.displayName}", Toast.LENGTH_SHORT).show()
                refreshCapturesList()
            }
        })
        infoCol.addView(actions)

        row.addView(infoCol)
        card.addView(row)
        return card
    }

    private fun makeSmallIconBtn(iconRes: Int, onClick: () -> Unit): ImageView {
        val sz = dp(30f)
        val pad = dp(7f)
        return ImageView(this).apply {
            setImageResource(iconRes)
            setPadding(pad, pad, pad, pad)
            background = makeRoundedDrawable(StudioColors.ELEVATED, StudioColors.BORDER, dp(7f).toFloat(), dp(1f))
            layoutParams = LinearLayout.LayoutParams(sz, sz).apply { marginEnd = dp(6f) }
            setOnClickListener { onClick() }
        }
    }

    private fun openItem(item: CaptureItem) {
        try {
            val intent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(item.uri, item.mimeType)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            startActivity(intent)
        } catch (_: Throwable) {
            Toast.makeText(this, "No app available to open ${item.extension}", Toast.LENGTH_SHORT).show()
        }
    }

    private fun shareItem(item: CaptureItem) {
        try {
            val intent = Intent(Intent.ACTION_SEND).apply {
                type = item.mimeType
                putExtra(Intent.EXTRA_STREAM, item.uri)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            startActivity(Intent.createChooser(intent, "Share ${item.displayName}"))
        } catch (_: Throwable) {
        }
    }

    private fun formatBytes(bytes: Long): String {
        if (bytes < 1024L) return "$bytes B"
        if (bytes < 1024L * 1024L) return String.format("%.1f KB", bytes / 1024.0)
        return String.format("%.2f MB", bytes / (1024.0 * 1024.0))
    }

    companion object {
        private const val REQ_CAPTURE = 7001
        private const val REQ_PERMS = 7002
    }
}
