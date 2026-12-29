package com.cyphare.literec.service

import android.Manifest
import android.app.Activity
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.graphics.drawable.Icon
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.media.projection.MediaProjectionManager
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.VibrationEffect
import android.os.Vibrator
import android.widget.Toast
import com.cyphare.literec.R
import com.cyphare.literec.engine.HardwareAvRecorder
import com.cyphare.literec.engine.ScreenshotCapturer
import com.cyphare.literec.engine.ShakeDetector
import com.cyphare.literec.model.AppPrefs
import com.cyphare.literec.model.FgsTypeHelper
import com.cyphare.literec.model.RecordingConfig
import com.cyphare.literec.model.RecordingStateBus
import com.cyphare.literec.model.RecordingStatus
import com.cyphare.literec.overlay.AnnotationOverlayController
import com.cyphare.literec.overlay.FacecamOverlayController
import com.cyphare.literec.overlay.FloatingHudController
import com.cyphare.literec.ui.MainActivity

class ScreenRecordService : Service() {

    private val mainHandler = Handler(Looper.getMainLooper())
    private var recorder: HardwareAvRecorder? = null
    private var hud: FloatingHudController? = null
    private var annotator: AnnotationOverlayController? = null
    private var facecam: FacecamOverlayController? = null
    private var shakeDetector: ShakeDetector? = null
    private var screenOffReceiver: BroadcastReceiver? = null

    private var isPaused = false
    private var isMicMuted = false
    private var isDrawing = false
    private var activeConfig: RecordingConfig? = null

    private val ticker = object : Runnable {
        override fun run() {
            val rec = recorder ?: return
            val elapsed = rec.getElapsedActiveMs()
            RecordingStateBus.update {
                it.copy(
                    status = if (isPaused) RecordingStatus.PAUSED else RecordingStatus.RECORDING,
                    elapsedMs = elapsed,
                    isMicMuted = isMicMuted,
                    isDrawing = isDrawing,
                    isFacecamActive = facecam?.isShowing() == true
                )
            }
            hud?.updateTelemetry(elapsed, isPaused, isMicMuted, isDrawing)
            mainHandler.postDelayed(this, 500L)
        }
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        ensureNotificationChannel()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_START -> handleStartCapture(intent, screenshotOnly = false)
            ACTION_SCREENSHOT -> handleStartCapture(intent, screenshotOnly = true)
            ACTION_PAUSE_RESUME -> togglePauseResume()
            ACTION_TOGGLE_DRAW -> toggleDraw()
            ACTION_TOGGLE_MIC -> toggleMicMute()
            ACTION_TOGGLE_FACECAM -> toggleFacecam()
            ACTION_STOP -> stopRecordingAndFinish()
        }
        return START_NOT_STICKY
    }

    private fun handleStartCapture(intent: Intent, screenshotOnly: Boolean) {
        val resultCode = intent.getIntExtra(EXTRA_RESULT_CODE, Activity.RESULT_CANCELED)
        @Suppress("DEPRECATION")
        val data = intent.getParcelableExtra<Intent>(EXTRA_RESULT_DATA)
        if (resultCode != Activity.RESULT_OK || data == null) {
            stopSelf()
            return
        }

        val prefs = AppPrefs(this)
        val cfg = prefs.toConfig()
        activeConfig = cfg

        val hasAudioPerm = checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
        val hasCameraPerm = checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED
        val wantsAudio = !screenshotOnly && (cfg.recordInternalAudio || cfg.recordMic)
        val wantsCamera = !screenshotOnly && cfg.showFacecam

        // CRITICAL Android 14 order: startForeground() with dynamic FGS types BEFORE getMediaProjection()
        val fgsTypes = FgsTypeHelper.computeServiceTypes(
            sdkInt = Build.VERSION.SDK_INT,
            wantsAudio = wantsAudio,
            hasRecordAudioPerm = hasAudioPerm,
            wantsCamera = wantsCamera,
            hasCameraPerm = hasCameraPerm
        )
        startForeground(NOTIF_ID, buildNotification(paused = false, screenshot = screenshotOnly), fgsTypes)

        val projMgr = getSystemService(Context.MEDIA_PROJECTION_SERVICE) as MediaProjectionManager
        val projection = projMgr.getMediaProjection(resultCode, data)
        if (projection == null) {
            stopSelf()
            return
        }

        val dm = resources.displayMetrics
        if (screenshotOnly) {
            mainHandler.postDelayed({
                ScreenshotCapturer.captureSingleFrame(
                    context = this,
                    mediaProjection = projection,
                    width = dm.widthPixels,
                    height = dm.heightPixels,
                    dpi = dm.densityDpi
                ) { savedUri ->
                    mainHandler.post {
                        RecordingStateBus.update {
                            it.copy(
                                status = RecordingStatus.IDLE,
                                lastSavedUri = savedUri,
                                lastStatusMessage = if (savedUri != null) "Screenshot saved to Pictures/LiteRec" else "Screenshot failed"
                            )
                        }
                        Toast.makeText(
                            this,
                            if (savedUri != null) "Screenshot saved to Pictures/LiteRec" else "Screenshot capture failed",
                            Toast.LENGTH_SHORT
                        ).show()
                        stopForeground(STOP_FOREGROUND_REMOVE)
                        stopSelf()
                    }
                }
            }, 350L)
            return
        }

        val beginActualRecording = {
            try {
                isPaused = false
                isMicMuted = false
                isDrawing = false

                val rec = HardwareAvRecorder(
                    context = this,
                    mediaProjection = projection,
                    displayWidth = dm.widthPixels,
                    displayHeight = dm.heightPixels,
                    displayDpi = dm.densityDpi,
                    config = cfg,
                    hasAudioPermission = hasAudioPerm,
                    onProjectionStopped = { mainHandler.post { stopRecordingAndFinish() } }
                )
                recorder = rec
                rec.start()

                if (cfg.showFloatingHud) {
                    ensureHud(cfg).showHud()
                }
                if (cfg.showFacecam && hasCameraPerm) {
                    ensureFacecam().show()
                }
                if (cfg.shakeToStop) {
                    shakeDetector = ShakeDetector(this) {
                        mainHandler.post {
                            vibrateShort()
                            stopRecordingAndFinish()
                        }
                    }.also { it.start() }
                }
                if (cfg.stopOnScreenOff) {
                    val rx = object : BroadcastReceiver() {
                        override fun onReceive(c: Context?, i: Intent?) {
                            if (i?.action == Intent.ACTION_SCREEN_OFF) {
                                stopRecordingAndFinish()
                            }
                        }
                    }
                    screenOffReceiver = rx
                    registerReceiver(rx, IntentFilter(Intent.ACTION_SCREEN_OFF))
                }

                RecordingStateBus.update {
                    it.copy(
                        status = RecordingStatus.RECORDING,
                        elapsedMs = 0L,
                        isMicMuted = false,
                        isDrawing = false,
                        isFacecamActive = facecam?.isShowing() == true,
                        lastStatusMessage = "Recording started"
                    )
                }
                QuickRecordTileService.requestTileRefresh(this)
                mainHandler.post(ticker)
            } catch (t: Throwable) {
                Toast.makeText(this, "LiteRec error: ${t.message}", Toast.LENGTH_LONG).show()
                stopRecordingAndFinish()
            }
        }

        if (cfg.countdownSeconds > 0 && ensureHud(cfg).canDrawOverlays()) {
            RecordingStateBus.update { it.copy(status = RecordingStatus.COUNTDOWN) }
            ensureHud(cfg).showCountdown(
                seconds = cfg.countdownSeconds,
                onComplete = { beginActualRecording() },
                onCancel = {
                    try { projection.stop() } catch (_: Throwable) {}
                    RecordingStateBus.update { it.copy(status = RecordingStatus.IDLE, lastStatusMessage = "Cancelled") }
                    stopForeground(STOP_FOREGROUND_REMOVE)
                    stopSelf()
                }
            )
        } else {
            beginActualRecording()
        }
    }

    private fun ensureHud(cfg: RecordingConfig): FloatingHudController {
        hud?.let { return it }
        return FloatingHudController(
            context = this,
            autoMinimize = cfg.autoMinimizeHud,
            onPauseResume = { togglePauseResume() },
            onStop = { stopRecordingAndFinish() },
            onToggleDraw = { toggleDraw() },
            onToggleMicMute = { toggleMicMute() },
            onToggleFacecam = { toggleFacecam() }
        ).also { hud = it }
    }

    private fun ensureFacecam(): FacecamOverlayController {
        facecam?.let { return it }
        return FacecamOverlayController(this) {
            RecordingStateBus.update { it.copy(isFacecamActive = false) }
        }.also { facecam = it }
    }

    private fun togglePauseResume() {
        val rec = recorder ?: return
        isPaused = !isPaused
        if (isPaused) rec.pause() else rec.resume()
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        nm.notify(NOTIF_ID, buildNotification(paused = isPaused, screenshot = false))
        RecordingStateBus.update {
            it.copy(status = if (isPaused) RecordingStatus.PAUSED else RecordingStatus.RECORDING)
        }
        hud?.updateTelemetry(rec.getElapsedActiveMs(), isPaused, isMicMuted, isDrawing)
    }

    private fun toggleDraw() {
        if (annotator == null) {
            annotator = AnnotationOverlayController(this) { active ->
                isDrawing = active
                RecordingStateBus.update { it.copy(isDrawing = active) }
                hud?.updateTelemetry(recorder?.getElapsedActiveMs() ?: 0L, isPaused, isMicMuted, isDrawing)
            }
        }
        annotator?.setDrawMode(!(annotator?.isDrawMode() ?: false))
    }

    private fun toggleMicMute() {
        isMicMuted = !isMicMuted
        recorder?.setMicMuted(isMicMuted)
        RecordingStateBus.update { it.copy(isMicMuted = isMicMuted) }
        hud?.updateTelemetry(recorder?.getElapsedActiveMs() ?: 0L, isPaused, isMicMuted, isDrawing)
    }

    private fun toggleFacecam() {
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
            Toast.makeText(this, "Grant Camera permission in LiteRec to use Facecam", Toast.LENGTH_SHORT).show()
            return
        }
        val fc = ensureFacecam()
        if (fc.isShowing()) fc.hide() else fc.show()
        RecordingStateBus.update { it.copy(isFacecamActive = fc.isShowing()) }
    }

    private fun stopRecordingAndFinish() {
        mainHandler.removeCallbacks(ticker)
        shakeDetector?.stop()
        shakeDetector = null
        screenOffReceiver?.let {
            try { unregisterReceiver(it) } catch (_: Throwable) {}
        }
        screenOffReceiver = null

        hud?.hideAll()
        hud = null
        annotator?.release()
        annotator = null
        facecam?.hide()
        facecam = null

        val activeRec = recorder
        recorder = null

        Thread({
            val savedUri = activeRec?.stopAndPublish()
            mainHandler.post {
                RecordingStateBus.update {
                    it.copy(
                        status = RecordingStatus.IDLE,
                        elapsedMs = 0L,
                        internalPeak = 0f,
                        micPeak = 0f,
                        isMicMuted = false,
                        isDrawing = false,
                        isFacecamActive = false,
                        lastSavedUri = savedUri ?: it.lastSavedUri,
                        lastStatusMessage = if (savedUri != null) "Saved to Movies/LiteRec" else "Recording stopped"
                    )
                }
                if (savedUri != null) {
                    Toast.makeText(this, "Recording saved to Movies/LiteRec", Toast.LENGTH_SHORT).show()
                }
                QuickRecordTileService.requestTileRefresh(this)
                stopForeground(STOP_FOREGROUND_REMOVE)
                stopSelf()
            }
        }, "LiteRec-Stop").start()
    }

    @Suppress("DEPRECATION")
    private fun vibrateShort() {
        try {
            val v = getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
            v?.vibrate(VibrationEffect.createOneShot(70L, VibrationEffect.DEFAULT_AMPLITUDE))
        } catch (_: Throwable) {
        }
    }

    private fun ensureNotificationChannel() {
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        val ch = NotificationChannel(
            CHANNEL_ID,
            getString(R.string.notif_channel_name),
            NotificationManager.IMPORTANCE_LOW
        ).apply {
            description = getString(R.string.notif_channel_desc)
            setSound(null, null)
            enableVibration(false)
        }
        nm.createNotificationChannel(ch)
    }

    private fun buildNotification(paused: Boolean, screenshot: Boolean): Notification {
        val openIntent = PendingIntent.getActivity(
            this, 0,
            Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val builder = Notification.Builder(this, CHANNEL_ID)
            .setSmallIcon(R.drawable.ic_tile_record)
            .setOngoing(true)
            .setContentIntent(openIntent)
            .setContentTitle(
                when {
                    screenshot -> "LiteRec — Capturing screenshot..."
                    paused -> "LiteRec — Recording Paused"
                    else -> "LiteRec — Recording Screen"
                }
            )
            .setContentText(
                if (screenshot) "Saving PNG to Pictures/LiteRec"
                else "Tap Pause or Stop below anytime"
            )

        if (!screenshot) {
            val pauseIntent = PendingIntent.getService(
                this, 1,
                Intent(this, ScreenRecordService::class.java).setAction(ACTION_PAUSE_RESUME),
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
            )
            val stopIntent = PendingIntent.getService(
                this, 2,
                Intent(this, ScreenRecordService::class.java).setAction(ACTION_STOP),
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
            )
            builder.addAction(
                Notification.Action.Builder(
                    Icon.createWithResource(this, if (paused) R.drawable.ic_play else R.drawable.ic_pause),
                    if (paused) "Resume" else "Pause",
                    pauseIntent
                ).build()
            )
            builder.addAction(
                Notification.Action.Builder(
                    Icon.createWithResource(this, R.drawable.ic_stop),
                    "Stop & Save",
                    stopIntent
                ).build()
            )
        }
        return builder.build()
    }

    override fun onDestroy() {
        mainHandler.removeCallbacksAndMessages(null)
        hud?.hideAll()
        annotator?.release()
        facecam?.hide()
        shakeDetector?.stop()
        screenOffReceiver?.let { try { unregisterReceiver(it) } catch (_: Throwable) {} }
        super.onDestroy()
    }

    companion object {
        const val CHANNEL_ID = "literec_recording"
        const val NOTIF_ID = 4201
        const val ACTION_START = "com.cyphare.literec.START"
        const val ACTION_SCREENSHOT = "com.cyphare.literec.SCREENSHOT"
        const val ACTION_PAUSE_RESUME = "com.cyphare.literec.PAUSE_RESUME"
        const val ACTION_TOGGLE_DRAW = "com.cyphare.literec.TOGGLE_DRAW"
        const val ACTION_TOGGLE_MIC = "com.cyphare.literec.TOGGLE_MIC"
        const val ACTION_TOGGLE_FACECAM = "com.cyphare.literec.TOGGLE_FACECAM"
        const val ACTION_STOP = "com.cyphare.literec.STOP"
        const val EXTRA_RESULT_CODE = "result_code"
        const val EXTRA_RESULT_DATA = "result_data"
    }
}
