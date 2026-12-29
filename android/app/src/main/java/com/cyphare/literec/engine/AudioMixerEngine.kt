package com.cyphare.literec.engine

import android.annotation.SuppressLint
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioPlaybackCaptureConfiguration
import android.media.AudioRecord
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.media.MediaRecorder
import android.media.projection.MediaProjection
import com.cyphare.literec.model.RecordingStateBus
import java.nio.ByteBuffer
import java.nio.ByteOrder
import kotlin.math.abs

class AudioMixerEngine(
    private val mediaProjection: MediaProjection?,
    private val recordInternal: Boolean,
    private val recordMic: Boolean,
    @Volatile var internalGain: Float,
    @Volatile var micGain: Float
) {
    @Volatile var isMicMuted: Boolean = false
    @Volatile private var paused: Boolean = false
    @Volatile private var running: Boolean = false

    private var internalRecord: AudioRecord? = null
    private var micRecord: AudioRecord? = null
    private var micIsMono: Boolean = false
    private var aacEncoder: MediaCodec? = null
    private var captureThread: Thread? = null

    fun setPaused(value: Boolean) {
        paused = value
    }

    @SuppressLint("MissingPermission")
    fun prepareEncoder(): MediaCodec? {
        if (!recordInternal && !recordMic) return null

        val minBufStereo = AudioRecord.getMinBufferSize(
            SAMPLE_RATE,
            AudioFormat.CHANNEL_IN_STEREO,
            AudioFormat.ENCODING_PCM_16BIT
        ).coerceAtLeast(CHUNK_BYTES * 2)

        if (recordInternal && mediaProjection != null) {
            try {
                val captureCfg = AudioPlaybackCaptureConfiguration.Builder(mediaProjection)
                    .addMatchingUsage(AudioAttributes.USAGE_MEDIA)
                    .addMatchingUsage(AudioAttributes.USAGE_GAME)
                    .addMatchingUsage(AudioAttributes.USAGE_UNKNOWN)
                    .build()
                val fmt = AudioFormat.Builder()
                    .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                    .setSampleRate(SAMPLE_RATE)
                    .setChannelMask(AudioFormat.CHANNEL_IN_STEREO)
                    .build()
                val rec = AudioRecord.Builder()
                    .setAudioPlaybackCaptureConfig(captureCfg)
                    .setAudioFormat(fmt)
                    .setBufferSizeInBytes(minBufStereo * 2)
                    .build()
                if (rec.state == AudioRecord.STATE_INITIALIZED) {
                    internalRecord = rec
                } else {
                    rec.release()
                }
            } catch (_: Throwable) {
                internalRecord = null
            }
        }

        if (recordMic) {
            try {
                val recStereo = AudioRecord(
                    MediaRecorder.AudioSource.MIC,
                    SAMPLE_RATE,
                    AudioFormat.CHANNEL_IN_STEREO,
                    AudioFormat.ENCODING_PCM_16BIT,
                    minBufStereo * 2
                )
                if (recStereo.state == AudioRecord.STATE_INITIALIZED) {
                    micRecord = recStereo
                    micIsMono = false
                } else {
                    recStereo.release()
                    val minBufMono = AudioRecord.getMinBufferSize(
                        SAMPLE_RATE,
                        AudioFormat.CHANNEL_IN_MONO,
                        AudioFormat.ENCODING_PCM_16BIT
                    ).coerceAtLeast(CHUNK_BYTES)
                    val recMono = AudioRecord(
                        MediaRecorder.AudioSource.MIC,
                        SAMPLE_RATE,
                        AudioFormat.CHANNEL_IN_MONO,
                        AudioFormat.ENCODING_PCM_16BIT,
                        minBufMono * 2
                    )
                    if (recMono.state == AudioRecord.STATE_INITIALIZED) {
                        micRecord = recMono
                        micIsMono = true
                    } else {
                        recMono.release()
                    }
                }
            } catch (_: Throwable) {
                micRecord = null
            }
        }

        if (internalRecord == null && micRecord == null) return null

        val format = MediaFormat.createAudioFormat(MediaFormat.MIMETYPE_AUDIO_AAC, SAMPLE_RATE, CHANNELS).apply {
            setInteger(MediaFormat.KEY_AAC_PROFILE, MediaCodecInfo.CodecProfileLevel.AACObjectLC)
            setInteger(MediaFormat.KEY_BIT_RATE, AAC_BITRATE)
            setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, CHUNK_BYTES * 2)
        }
        val codec = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_AUDIO_AAC)
        codec.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
        codec.start()
        aacEncoder = codec
        return codec
    }

    fun startCapture() {
        val codec = aacEncoder ?: return
        running = true
        try { internalRecord?.startRecording() } catch (_: Throwable) {}
        try { micRecord?.startRecording() } catch (_: Throwable) {}

        captureThread = Thread({
            val internalShorts = ShortArray(CHUNK_SHORTS)
            val micRawShorts = ShortArray(if (micIsMono) CHUNK_FRAMES else CHUNK_SHORTS)
            val micStereoShorts = ShortArray(CHUNK_SHORTS)
            val mixedShorts = ShortArray(CHUNK_SHORTS)
            val pcmBytes = ByteArray(CHUNK_BYTES)
            var totalStereoFramesEncoded = 0L

            while (running) {
                val iRec = internalRecord
                val mRec = micRecord

                val iRead = if (iRec != null) {
                    val r = iRec.read(internalShorts, 0, CHUNK_SHORTS)
                    if (r > 0) r else 0
                } else 0

                val mStereoRead = if (mRec != null) {
                    if (micIsMono) {
                        val r = mRec.read(micRawShorts, 0, CHUNK_FRAMES)
                        if (r > 0) {
                            monoToStereo(micRawShorts, r, micStereoShorts)
                            r * 2
                        } else 0
                    } else {
                        val r = mRec.read(micStereoShorts, 0, CHUNK_SHORTS)
                        if (r > 0) r else 0
                    }
                } else 0

                val iPeak = if (iRead > 0) computeNormalizedPeak(internalShorts, iRead) * internalGain else 0f
                val mPeak = if (mStereoRead > 0 && !isMicMuted) computeNormalizedPeak(micStereoShorts, mStereoRead) * micGain else 0f

                RecordingStateBus.update {
                    it.copy(
                        internalPeak = iPeak.coerceIn(0f, 1f),
                        micPeak = mPeak.coerceIn(0f, 1f)
                    )
                }

                if (paused) {
                    continue
                }

                val effectiveMicGain = if (isMicMuted) 0f else micGain
                mixStereoPcm16(
                    internalBuf = if (iRec != null) internalShorts else null,
                    internalRead = iRead,
                    internalGain = internalGain,
                    micBuf = if (mRec != null) micStereoShorts else null,
                    micRead = mStereoRead,
                    micGain = effectiveMicGain,
                    outBuf = mixedShorts,
                    stereoFrames = CHUNK_FRAMES
                )

                val bb = ByteBuffer.wrap(pcmBytes).order(ByteOrder.LITTLE_ENDIAN)
                for (i in 0 until CHUNK_SHORTS) {
                    bb.putShort(mixedShorts[i])
                }

                try {
                    val inIdx = codec.dequeueInputBuffer(15_000L)
                    if (inIdx >= 0) {
                        val inBuf = codec.getInputBuffer(inIdx)
                        if (inBuf != null) {
                            inBuf.clear()
                            inBuf.put(pcmBytes, 0, CHUNK_BYTES)
                            val ptsUs = (totalStereoFramesEncoded * 1_000_000L) / SAMPLE_RATE
                            codec.queueInputBuffer(inIdx, 0, CHUNK_BYTES, ptsUs, 0)
                            totalStereoFramesEncoded += CHUNK_FRAMES
                        }
                    }
                } catch (_: Throwable) {
                    break
                }
            }

            // Signal EOS to AAC encoder
            try {
                val inIdx = codec.dequeueInputBuffer(20_000L)
                if (inIdx >= 0) {
                    val ptsUs = (totalStereoFramesEncoded * 1_000_000L) / SAMPLE_RATE
                    codec.queueInputBuffer(inIdx, 0, 0, ptsUs, MediaCodec.BUFFER_FLAG_END_OF_STREAM)
                }
            } catch (_: Throwable) {
            }
        }, "LiteRec-AudioMixer").apply {
            priority = Thread.MAX_PRIORITY
            start()
        }
    }

    fun stopAndRelease() {
        running = false
        try { internalRecord?.stop() } catch (_: Throwable) {}
        try { micRecord?.stop() } catch (_: Throwable) {}
        try { captureThread?.join(1200L) } catch (_: Throwable) {}
        captureThread = null
        try { internalRecord?.release() } catch (_: Throwable) {}
        try { micRecord?.release() } catch (_: Throwable) {}
        internalRecord = null
        micRecord = null
        RecordingStateBus.update { it.copy(internalPeak = 0f, micPeak = 0f) }
    }

    companion object {
        const val SAMPLE_RATE = 48_000
        const val CHANNELS = 2
        const val AAC_BITRATE = 160_000
        const val CHUNK_FRAMES = 960 // 20 ms at 48 kHz
        const val CHUNK_SHORTS = CHUNK_FRAMES * CHANNELS
        const val CHUNK_BYTES = CHUNK_SHORTS * 2

        fun monoToStereo(mono: ShortArray, monoFrames: Int, outStereo: ShortArray) {
            val n = monoFrames.coerceAtMost(mono.size).coerceAtMost(outStereo.size / 2)
            for (i in 0 until n) {
                val s = mono[i]
                outStereo[i * 2] = s
                outStereo[i * 2 + 1] = s
            }
        }

        fun mixStereoPcm16(
            internalBuf: ShortArray?,
            internalRead: Int,
            internalGain: Float,
            micBuf: ShortArray?,
            micRead: Int,
            micGain: Float,
            outBuf: ShortArray,
            stereoFrames: Int
        ) {
            val totalShorts = (stereoFrames * 2).coerceAtMost(outBuf.size)
            val useInt = internalBuf != null && internalGain > 0f
            val useMic = micBuf != null && micGain > 0f
            for (i in 0 until totalShorts) {
                var sum = 0f
                if (useInt && i < internalRead) {
                    sum += internalBuf!![i].toFloat() * internalGain
                }
                if (useMic && i < micRead) {
                    sum += micBuf!![i].toFloat() * micGain
                }
                outBuf[i] = sum.toInt().coerceIn(Short.MIN_VALUE.toInt(), Short.MAX_VALUE.toInt()).toShort()
            }
        }

        fun computeNormalizedPeak(buf: ShortArray, count: Int): Float {
            val n = count.coerceAtMost(buf.size)
            var maxAbs = 0
            for (i in 0 until n) {
                val v = abs(buf[i].toInt())
                if (v > maxAbs) maxAbs = v
            }
            return (maxAbs / 32767f).coerceIn(0f, 1f)
        }
    }
}

/**
 * Lightweight idle mic VU preview when MainActivity is open and RECORD_AUDIO is granted.
 */
class IdleMicMeter {
    @Volatile private var running = false
    private var thread: Thread? = null

    @SuppressLint("MissingPermission")
    fun start(onPeak: (Float) -> Unit) {
        if (running) return
        running = true
        thread = Thread({
            var rec: AudioRecord? = null
            try {
                val minBuf = AudioRecord.getMinBufferSize(
                    16_000,
                    AudioFormat.CHANNEL_IN_MONO,
                    AudioFormat.ENCODING_PCM_16BIT
                ).coerceAtLeast(2048)
                rec = AudioRecord(
                    MediaRecorder.AudioSource.MIC,
                    16_000,
                    AudioFormat.CHANNEL_IN_MONO,
                    AudioFormat.ENCODING_PCM_16BIT,
                    minBuf * 2
                )
                if (rec.state != AudioRecord.STATE_INITIALIZED) return@Thread
                rec.startRecording()
                val buf = ShortArray(640)
                while (running) {
                    val read = rec.read(buf, 0, buf.size)
                    if (read > 0) {
                        onPeak(AudioMixerEngine.computeNormalizedPeak(buf, read))
                    } else {
                        Thread.sleep(30)
                    }
                }
            } catch (_: Throwable) {
            } finally {
                try { rec?.stop() } catch (_: Throwable) {}
                try { rec?.release() } catch (_: Throwable) {}
                onPeak(0f)
            }
        }, "LiteRec-IdleMicMeter").apply { start() }
    }

    fun stop() {
        running = false
        try { thread?.join(400L) } catch (_: Throwable) {}
        thread = null
    }
}
