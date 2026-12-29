package com.cyphare.literec.engine

import android.content.ContentValues
import android.content.Context
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.media.MediaMuxer
import android.media.projection.MediaProjection
import android.net.Uri
import android.os.Bundle
import android.os.Environment
import android.os.Handler
import android.os.Looper
import android.provider.MediaStore
import android.view.Surface
import com.cyphare.literec.model.PtsClock
import com.cyphare.literec.model.RecordingConfig
import com.cyphare.literec.model.VideoSizing
import java.io.File
import java.io.FileInputStream
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class HardwareAvRecorder(
    private val context: Context,
    private val mediaProjection: MediaProjection,
    private val displayWidth: Int,
    private val displayHeight: Int,
    private val displayDpi: Int,
    private val config: RecordingConfig,
    private val hasAudioPermission: Boolean,
    private val onProjectionStopped: () -> Unit
) {
    private val muxerLock = Object()
    private val ptsClock = PtsClock()

    private var tempFile: File? = null
    private var muxer: MediaMuxer? = null
    private var videoEncoder: MediaCodec? = null
    private var audioEncoder: MediaCodec? = null
    private var audioMixer: AudioMixerEngine? = null
    private var inputSurface: Surface? = null
    private var virtualDisplay: VirtualDisplay? = null

    private var videoTrackIndex = -1
    private var audioTrackIndex = -1
    private var expectAudioTrack = false
    @Volatile private var muxerStarted = false
    @Volatile private var running = false
    @Volatile private var paused = false

    private var videoDrainThread: Thread? = null
    private var audioDrainThread: Thread? = null
    private var projectionCallback: MediaProjection.Callback? = null

    fun setMicMuted(muted: Boolean) {
        audioMixer?.isMicMuted = muted
    }

    fun getElapsedActiveMs(): Long = ptsClock.activeElapsedUs() / 1000L

    fun start() {
        val (width, height) = VideoSizing.computeAlignedSize(displayWidth, displayHeight, config.resolutionPreset)
        tempFile = File(context.cacheDir, "literec_active_${System.currentTimeMillis()}.mp4")
        muxer = MediaMuxer(tempFile!!.absolutePath, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4)

        // 1. Prepare Hardware Video Encoder (HEVC optional with AVC fallback)
        videoEncoder = createVideoEncoder(width, height, config.fps, config.videoBitrate, config.useHevc)
        inputSurface = videoEncoder!!.createInputSurface()
        videoEncoder!!.start()

        // 2. Prepare Audio Mixer + Hardware AAC Encoder (if enabled & permitted)
        if (hasAudioPermission && (config.recordInternalAudio || config.recordMic)) {
            val mixer = AudioMixerEngine(
                mediaProjection = mediaProjection,
                recordInternal = config.recordInternalAudio,
                recordMic = config.recordMic,
                internalGain = config.internalGain,
                micGain = config.micGain
            )
            val aCodec = mixer.prepareEncoder()
            if (aCodec != null) {
                audioMixer = mixer
                audioEncoder = aCodec
                expectAudioTrack = true
            }
        }

        // 3. Register MediaProjection.Callback BEFORE createVirtualDisplay (mandatory on Android 14!)
        val cb = object : MediaProjection.Callback() {
            override fun onStop() {
                onProjectionStopped()
            }
        }
        projectionCallback = cb
        mediaProjection.registerCallback(cb, Handler(Looper.getMainLooper()))

        virtualDisplay = mediaProjection.createVirtualDisplay(
            "LiteRecDisplay",
            width,
            height,
            displayDpi.coerceAtLeast(160),
            DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR,
            inputSurface,
            null,
            null
        )

        running = true
        paused = false
        ptsClock.start()

        videoDrainThread = Thread({ drainVideoLoop() }, "LiteRec-VideoDrain").apply { start() }
        if (expectAudioTrack) {
            audioDrainThread = Thread({ drainAudioLoop() }, "LiteRec-AudioDrain").apply { start() }
            audioMixer?.startCapture()
        }
    }

    fun pause() {
        if (!running || paused) return
        paused = true
        ptsClock.pause()
        audioMixer?.setPaused(true)
    }

    fun resume() {
        if (!running || !paused) return
        ptsClock.resume()
        paused = false
        audioMixer?.setPaused(false)
        // Request an immediate IDR keyframe on resume so playback stays crisp
        try {
            val params = Bundle().apply { putInt(MediaCodec.PARAMETER_KEY_REQUEST_SYNC_FRAME, 0) }
            videoEncoder?.setParameters(params)
        } catch (_: Throwable) {
        }
    }

    fun stopAndPublish(): Uri? {
        if (!running && tempFile == null) return null
        running = false
        paused = false

        // Stop audio capture first (sends EOS to audioEncoder)
        audioMixer?.stopAndRelease()
        // Signal EOS to surface video encoder
        try { videoEncoder?.signalEndOfInputStream() } catch (_: Throwable) {}

        // Wake any waiter blocked on muxerStarted
        synchronized(muxerLock) { muxerLock.notifyAll() }

        try { videoDrainThread?.join(2500L) } catch (_: Throwable) {}
        try { audioDrainThread?.join(2500L) } catch (_: Throwable) {}
        videoDrainThread = null
        audioDrainThread = null

        try { virtualDisplay?.release() } catch (_: Throwable) {}
        virtualDisplay = null
        try { inputSurface?.release() } catch (_: Throwable) {}
        inputSurface = null
        try { videoEncoder?.stop() } catch (_: Throwable) {}
        try { videoEncoder?.release() } catch (_: Throwable) {}
        videoEncoder = null
        try { audioEncoder?.stop() } catch (_: Throwable) {}
        try { audioEncoder?.release() } catch (_: Throwable) {}
        audioEncoder = null

        val wasStarted = muxerStarted
        try {
            if (wasStarted) muxer?.stop()
        } catch (_: Throwable) {
        }
        try { muxer?.release() } catch (_: Throwable) {}
        muxer = null

        projectionCallback?.let {
            try { mediaProjection.unregisterCallback(it) } catch (_: Throwable) {}
        }
        projectionCallback = null
        try { mediaProjection.stop() } catch (_: Throwable) {}

        val file = tempFile
        tempFile = null
        if (file == null || !file.exists() || file.length() < 1024L || !wasStarted) {
            try { file?.delete() } catch (_: Throwable) {}
            return null
        }

        val uri = publishMp4ToMediaStore(file)
        try { file.delete() } catch (_: Throwable) {}
        return uri
    }

    private fun createVideoEncoder(width: Int, height: Int, fps: Int, bitrate: Int, preferHevc: Boolean): MediaCodec {
        val mimes = if (preferHevc) {
            listOf(MediaFormat.MIMETYPE_VIDEO_HEVC, MediaFormat.MIMETYPE_VIDEO_AVC)
        } else {
            listOf(MediaFormat.MIMETYPE_VIDEO_AVC)
        }
        var lastEx: Throwable? = null
        for (mime in mimes) {
            try {
                val fmt = MediaFormat.createVideoFormat(mime, width, height).apply {
                    setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface)
                    setInteger(MediaFormat.KEY_BIT_RATE, bitrate)
                    setInteger(MediaFormat.KEY_FRAME_RATE, fps)
                    setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1)
                }
                val codec = MediaCodec.createEncoderByType(mime)
                codec.configure(fmt, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
                return codec
            } catch (t: Throwable) {
                lastEx = t
            }
        }
        throw IllegalStateException("Unable to configure hardware video encoder", lastEx)
    }

    private fun drainVideoLoop() {
        val codec = videoEncoder ?: return
        val info = MediaCodec.BufferInfo()
        var firstRawPts = -1L
        var lastWrittenPts = -1L

        while (true) {
            val idx = try {
                codec.dequeueOutputBuffer(info, 25_000L)
            } catch (_: Throwable) {
                break
            }

            if (idx == MediaCodec.INFO_TRY_AGAIN_LATER) {
                if (!running) break
            } else if (idx == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                synchronized(muxerLock) {
                    if (videoTrackIndex < 0) {
                        videoTrackIndex = muxer?.addTrack(codec.outputFormat) ?: -1
                        tryStartMuxerLocked()
                    }
                }
            } else if (idx >= 0) {
                val outBuf = codec.getOutputBuffer(idx)
                val isConfig = (info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0
                val isEos = (info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0

                if (!isConfig && info.size > 0 && outBuf != null && !paused) {
                    waitForMuxerStart()
                    if (muxerStarted && videoTrackIndex >= 0) {
                        if (firstRawPts < 0L) firstRawPts = info.presentationTimeUs
                        var adjustedPts = ptsClock.adjustCodecPtsUs(info.presentationTimeUs, firstRawPts)
                        if (adjustedPts <= lastWrittenPts) {
                            adjustedPts = lastWrittenPts + 1000L
                        }
                        lastWrittenPts = adjustedPts
                        info.presentationTimeUs = adjustedPts

                        outBuf.position(info.offset)
                        outBuf.limit(info.offset + info.size)
                        synchronized(muxerLock) {
                            if (muxerStarted) {
                                try {
                                    muxer?.writeSampleData(videoTrackIndex, outBuf, info)
                                } catch (_: Throwable) {
                                }
                            }
                        }
                    }
                }

                try { codec.releaseOutputBuffer(idx, false) } catch (_: Throwable) {}
                if (isEos) break
            }
        }
    }

    private fun drainAudioLoop() {
        val codec = audioEncoder ?: return
        val info = MediaCodec.BufferInfo()
        var lastWrittenPts = -1L

        while (true) {
            val idx = try {
                codec.dequeueOutputBuffer(info, 25_000L)
            } catch (_: Throwable) {
                break
            }

            if (idx == MediaCodec.INFO_TRY_AGAIN_LATER) {
                if (!running) break
            } else if (idx == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                synchronized(muxerLock) {
                    if (audioTrackIndex < 0) {
                        audioTrackIndex = muxer?.addTrack(codec.outputFormat) ?: -1
                        tryStartMuxerLocked()
                    }
                }
            } else if (idx >= 0) {
                val outBuf = codec.getOutputBuffer(idx)
                val isConfig = (info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0
                val isEos = (info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0

                if (!isConfig && info.size > 0 && outBuf != null) {
                    waitForMuxerStart()
                    if (muxerStarted && audioTrackIndex >= 0) {
                        if (info.presentationTimeUs <= lastWrittenPts) {
                            info.presentationTimeUs = lastWrittenPts + 1000L
                        }
                        lastWrittenPts = info.presentationTimeUs
                        outBuf.position(info.offset)
                        outBuf.limit(info.offset + info.size)
                        synchronized(muxerLock) {
                            if (muxerStarted) {
                                try {
                                    muxer?.writeSampleData(audioTrackIndex, outBuf, info)
                                } catch (_: Throwable) {
                                }
                            }
                        }
                    }
                }

                try { codec.releaseOutputBuffer(idx, false) } catch (_: Throwable) {}
                if (isEos) break
            }
        }
    }

    private fun tryStartMuxerLocked() {
        if (muxerStarted) return
        val ready = videoTrackIndex >= 0 && (!expectAudioTrack || audioTrackIndex >= 0)
        if (ready) {
            muxer?.start()
            muxerStarted = true
            muxerLock.notifyAll()
        }
    }

    private fun waitForMuxerStart() {
        synchronized(muxerLock) {
            val deadline = System.currentTimeMillis() + 1500L
            while (!muxerStarted && running && System.currentTimeMillis() < deadline) {
                try {
                    muxerLock.wait(100L)
                } catch (_: InterruptedException) {
                    break
                }
            }
            // Fallback: if audio track stalled during format init, start video-only muxer
            if (!muxerStarted && videoTrackIndex >= 0) {
                expectAudioTrack = false
                tryStartMuxerLocked()
            }
        }
    }

    private fun publishMp4ToMediaStore(sourceFile: File): Uri? {
        val stamp = SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())
        val fileName = "LiteRec_$stamp.mp4"
        val resolver = context.contentResolver
        val values = ContentValues().apply {
            put(MediaStore.Video.Media.DISPLAY_NAME, fileName)
            put(MediaStore.Video.Media.MIME_TYPE, "video/mp4")
            put(MediaStore.Video.Media.RELATIVE_PATH, Environment.DIRECTORY_MOVIES + "/LiteRec")
            put(MediaStore.Video.Media.IS_PENDING, 1)
        }
        val uri = resolver.insert(MediaStore.Video.Media.EXTERNAL_CONTENT_URI, values) ?: return null
        return try {
            resolver.openOutputStream(uri)?.use { out ->
                FileInputStream(sourceFile).use { input ->
                    input.copyTo(out, 64 * 1024)
                }
            }
            val done = ContentValues().apply { put(MediaStore.Video.Media.IS_PENDING, 0) }
            resolver.update(uri, done, null, null)
            uri
        } catch (_: Throwable) {
            try { resolver.delete(uri, null, null) } catch (_: Throwable) {}
            null
        }
    }
}
