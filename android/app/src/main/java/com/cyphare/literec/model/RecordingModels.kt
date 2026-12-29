package com.cyphare.literec.model

import android.content.Context
import android.content.SharedPreferences
import android.content.pm.ServiceInfo
import android.net.Uri
import android.os.Build
import java.util.concurrent.CopyOnWriteArraySet

enum class RecordingStatus {
    IDLE,
    COUNTDOWN,
    RECORDING,
    PAUSED
}

data class RecordingSnapshot(
    val status: RecordingStatus = RecordingStatus.IDLE,
    val elapsedMs: Long = 0L,
    val internalPeak: Float = 0f,
    val micPeak: Float = 0f,
    val isMicMuted: Boolean = false,
    val isDrawing: Boolean = false,
    val isFacecamActive: Boolean = false,
    val lastSavedUri: Uri? = null,
    val lastStatusMessage: String = ""
)

object RecordingStateBus {
    private val listeners = CopyOnWriteArraySet<(RecordingSnapshot) -> Unit>()
    @Volatile
    private var current = RecordingSnapshot()

    fun snapshot(): RecordingSnapshot = current

    fun update(transform: (RecordingSnapshot) -> RecordingSnapshot) {
        val next = transform(current)
        current = next
        for (l in listeners) {
            try {
                l(next)
            } catch (_: Throwable) {
            }
        }
    }

    fun addListener(listener: (RecordingSnapshot) -> Unit) {
        listeners.add(listener)
        listener(current)
    }

    fun removeListener(listener: (RecordingSnapshot) -> Unit) {
        listeners.remove(listener)
    }
}

object VideoSizing {
    /**
     * Scales display width/height according to preset ("720p", "1080p", "Native") while preserving
     * portrait or landscape orientation and clamping both dimensions to even integers >= 64.
     */
    fun computeAlignedSize(displayW: Int, displayH: Int, preset: String): Pair<Int, Int> {
        val safeW = displayW.coerceAtLeast(64)
        val safeH = displayH.coerceAtLeast(64)
        val shortSide = minOf(safeW, safeH)
        val targetShort = when (preset) {
            "720p" -> 720
            "1080p" -> 1080
            else -> shortSide
        }
        val scale = if (shortSide > targetShort) {
            targetShort.toDouble() / shortSide.toDouble()
        } else {
            1.0
        }
        val outW = ((safeW * scale).toInt() and 1.inv()).coerceAtLeast(64)
        val outH = ((safeH * scale).toInt() and 1.inv()).coerceAtLeast(64)
        return Pair(outW, outH)
    }

    fun bitrateForPreset(preset: String): Int = when (preset) {
        "Light" -> 3_000_000
        "High" -> 12_000_000
        "Ultra" -> 20_000_000
        else -> 6_000_000 // Balanced
    }
}

object FgsTypeHelper {
    /**
     * Computes Android 10-14+ foregroundServiceType safely:
     * Only includes MICROPHONE when RECORD_AUDIO permission is granted and audio is requested,
     * and only includes CAMERA when CAMERA permission is granted and facecam is requested.
     */
    fun computeServiceTypes(
        sdkInt: Int,
        wantsAudio: Boolean,
        hasRecordAudioPerm: Boolean,
        wantsCamera: Boolean,
        hasCameraPerm: Boolean
    ): Int {
        var types = ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION
        if (sdkInt >= 30 && wantsAudio && hasRecordAudioPerm) {
            types = types or ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE
        }
        if (sdkInt >= 30 && wantsCamera && hasCameraPerm) {
            types = types or ServiceInfo.FOREGROUND_SERVICE_TYPE_CAMERA
        }
        return types
    }
}

/**
 * Monotonic microsecond clock supporting seamless pause/resume without PTS jumps.
 */
class PtsClock(private val timeSourceUs: () -> Long = { System.nanoTime() / 1000L }) {
    private var startUs: Long = 0L
    private var pausedTotalUs: Long = 0L
    private var pauseStartUs: Long = 0L
    private var paused: Boolean = false
    private var started: Boolean = false

    fun start() {
        startUs = timeSourceUs()
        pausedTotalUs = 0L
        pauseStartUs = 0L
        paused = false
        started = true
    }

    fun pause() {
        if (!started || paused) return
        pauseStartUs = timeSourceUs()
        paused = true
    }

    fun resume() {
        if (!started || !paused) return
        pausedTotalUs += (timeSourceUs() - pauseStartUs).coerceAtLeast(0L)
        paused = false
    }

    fun isPaused(): Boolean = paused

    fun activeElapsedUs(): Long {
        if (!started) return 0L
        val now = timeSourceUs()
        val extraPause = if (paused) (now - pauseStartUs).coerceAtLeast(0L) else 0L
        return (now - startUs - pausedTotalUs - extraPause).coerceAtLeast(0L)
    }

    fun adjustCodecPtsUs(rawPtsUs: Long, firstRawPtsUs: Long): Long {
        val relative = (rawPtsUs - firstRawPtsUs - pausedTotalUs).coerceAtLeast(0L)
        return relative
    }
}

data class RecordingConfig(
    val resolutionPreset: String,
    val fps: Int,
    val qualityPreset: String,
    val useHevc: Boolean,
    val recordInternalAudio: Boolean,
    val recordMic: Boolean,
    val internalGain: Float,
    val micGain: Float,
    val showFloatingHud: Boolean,
    val autoMinimizeHud: Boolean,
    val showFacecam: Boolean,
    val countdownSeconds: Int,
    val shakeToStop: Boolean,
    val stopOnScreenOff: Boolean
) {
    val videoBitrate: Int get() = VideoSizing.bitrateForPreset(qualityPreset)
}

class AppPrefs(context: Context) {
    private val prefs: SharedPreferences =
        context.applicationContext.getSharedPreferences("literec_prefs", Context.MODE_PRIVATE)

    var resolutionPreset: String
        get() = prefs.getString("resolutionPreset", "1080p") ?: "1080p"
        set(v) { prefs.edit().putString("resolutionPreset", v).apply() }

    var fps: Int
        get() = prefs.getInt("fps", 30)
        set(v) { prefs.edit().putInt("fps", v).apply() }

    var qualityPreset: String
        get() = prefs.getString("qualityPreset", "Balanced") ?: "Balanced"
        set(v) { prefs.edit().putString("qualityPreset", v).apply() }

    var useHevc: Boolean
        get() = prefs.getBoolean("useHevc", false)
        set(v) { prefs.edit().putBoolean("useHevc", v).apply() }

    var recordInternalAudio: Boolean
        get() = prefs.getBoolean("recordInternalAudio", true)
        set(v) { prefs.edit().putBoolean("recordInternalAudio", v).apply() }

    var recordMic: Boolean
        get() = prefs.getBoolean("recordMic", false)
        set(v) { prefs.edit().putBoolean("recordMic", v).apply() }

    var internalGain: Float
        get() = prefs.getFloat("internalGain", 1.0f).coerceIn(0f, 2f)
        set(v) { prefs.edit().putFloat("internalGain", v.coerceIn(0f, 2f)).apply() }

    var micGain: Float
        get() = prefs.getFloat("micGain", 1.0f).coerceIn(0f, 2f)
        set(v) { prefs.edit().putFloat("micGain", v.coerceIn(0f, 2f)).apply() }

    var showFloatingHud: Boolean
        get() = prefs.getBoolean("showFloatingHud", true)
        set(v) { prefs.edit().putBoolean("showFloatingHud", v).apply() }

    var autoMinimizeHud: Boolean
        get() = prefs.getBoolean("autoMinimizeHud", true)
        set(v) { prefs.edit().putBoolean("autoMinimizeHud", v).apply() }

    var showFacecam: Boolean
        get() = prefs.getBoolean("showFacecam", false)
        set(v) { prefs.edit().putBoolean("showFacecam", v).apply() }

    var countdownSeconds: Int
        get() = prefs.getInt("countdownSeconds", 3)
        set(v) { prefs.edit().putInt("countdownSeconds", v).apply() }

    var shakeToStop: Boolean
        get() = prefs.getBoolean("shakeToStop", false)
        set(v) { prefs.edit().putBoolean("shakeToStop", v).apply() }

    var stopOnScreenOff: Boolean
        get() = prefs.getBoolean("stopOnScreenOff", true)
        set(v) { prefs.edit().putBoolean("stopOnScreenOff", v).apply() }

    fun toConfig(): RecordingConfig = RecordingConfig(
        resolutionPreset = resolutionPreset,
        fps = fps,
        qualityPreset = qualityPreset,
        useHevc = useHevc,
        recordInternalAudio = recordInternalAudio,
        recordMic = recordMic,
        internalGain = internalGain,
        micGain = micGain,
        showFloatingHud = showFloatingHud,
        autoMinimizeHud = autoMinimizeHud,
        showFacecam = showFacecam,
        countdownSeconds = countdownSeconds,
        shakeToStop = shakeToStop,
        stopOnScreenOff = stopOnScreenOff
    )

    companion object {
        fun isAndroid14OrHigher(): Boolean = Build.VERSION.SDK_INT >= 34
    }
}
