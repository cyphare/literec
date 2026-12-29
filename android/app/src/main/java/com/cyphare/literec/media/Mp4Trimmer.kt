package com.cyphare.literec.media

import android.content.ContentValues
import android.content.Context
import android.media.MediaCodec
import android.media.MediaExtractor
import android.media.MediaFormat
import android.media.MediaMuxer
import android.net.Uri
import android.os.Environment
import android.provider.MediaStore
import java.io.File
import java.io.FileInputStream
import java.nio.ByteBuffer
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

object Mp4Trimmer {
    /**
     * Lossless zero-reencode MP4 trimmer copying compressed H.264/HEVC + AAC packets in [startMs, endMs].
     */
    fun trimLossless(
        context: Context,
        sourceUri: Uri,
        startMs: Long,
        endMs: Long,
        onProgress: (Float) -> Unit
    ): Uri? {
        if (endMs <= startMs + 100L) return null
        val startUs = startMs * 1000L
        val endUs = endMs * 1000L
        val spanUs = (endUs - startUs).coerceAtLeast(1L)

        val tempOut = File(context.cacheDir, "literec_trim_${System.currentTimeMillis()}.mp4")
        val extractor = MediaExtractor()
        var muxer: MediaMuxer? = null

        try {
            extractor.setDataSource(context, sourceUri, null)
            muxer = MediaMuxer(tempOut.absolutePath, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4)

            val trackMap = HashMap<Int, Int>()
            var maxInputSize = 512 * 1024
            var videoTrack = -1
            for (i in 0 until extractor.trackCount) {
                val fmt = extractor.getTrackFormat(i)
                val mime = fmt.getString(MediaFormat.KEY_MIME) ?: continue
                if (mime.startsWith("video/") || mime.startsWith("audio/")) {
                    extractor.selectTrack(i)
                    val outIdx = muxer.addTrack(fmt)
                    trackMap[i] = outIdx
                    if (mime.startsWith("video/")) {
                        videoTrack = i
                        if (fmt.containsKey(MediaFormat.KEY_ROTATION)) {
                            muxer.setOrientationHint(fmt.getInteger(MediaFormat.KEY_ROTATION))
                        }
                    }
                    if (fmt.containsKey(MediaFormat.KEY_MAX_INPUT_SIZE)) {
                        maxInputSize = maxOf(maxInputSize, fmt.getInteger(MediaFormat.KEY_MAX_INPUT_SIZE))
                    }
                }
            }
            if (trackMap.isEmpty()) return null

            muxer.start()
            extractor.seekTo(startUs, MediaExtractor.SEEK_TO_CLOSEST_SYNC)

            val buffer = ByteBuffer.allocate(maxInputSize.coerceAtLeast(512 * 1024))
            val info = MediaCodec.BufferInfo()
            val trackFirstPts = HashMap<Int, Long>()
            var basePtsUs = -1L
            var samplesWritten = 0

            while (true) {
                val sampleSize = extractor.readSampleData(buffer, 0)
                if (sampleSize < 0) break
                val srcTrack = extractor.sampleTrackIndex
                val ptsUs = extractor.sampleTime
                if (ptsUs > endUs) {
                    if (srcTrack == videoTrack || videoTrack < 0) break
                    extractor.advance()
                    continue
                }
                val dstTrack = trackMap[srcTrack]
                if (dstTrack != null && ptsUs >= 0L) {
                    if (basePtsUs < 0L) basePtsUs = ptsUs
                    val trackBase = trackFirstPts.getOrPut(dstTrack) { basePtsUs }
                    info.offset = 0
                    info.size = sampleSize
                    info.presentationTimeUs = (ptsUs - trackBase).coerceAtLeast(0L)
                    info.flags = if ((extractor.sampleFlags and MediaExtractor.SAMPLE_FLAG_SYNC) != 0) {
                        MediaCodec.BUFFER_FLAG_KEY_FRAME
                    } else 0
                    muxer.writeSampleData(dstTrack, buffer, info)
                    samplesWritten++
                    if (srcTrack == videoTrack) {
                        val prog = ((ptsUs - startUs).toFloat() / spanUs.toFloat()).coerceIn(0f, 1f)
                        onProgress(prog)
                    }
                }
                extractor.advance()
            }

            muxer.stop()
            muxer.release()
            muxer = null
            extractor.release()

            if (samplesWritten == 0 || !tempOut.exists() || tempOut.length() < 512L) {
                tempOut.delete()
                return null
            }

            onProgress(1f)
            return publishTrimmedMp4(context, tempOut)
        } catch (_: Throwable) {
            return null
        } finally {
            try { muxer?.release() } catch (_: Throwable) {}
            try { extractor.release() } catch (_: Throwable) {}
            try { tempOut.delete() } catch (_: Throwable) {}
        }
    }

    private fun publishTrimmedMp4(context: Context, file: File): Uri? {
        val stamp = SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())
        val values = ContentValues().apply {
            put(MediaStore.Video.Media.DISPLAY_NAME, "LiteRec_trim_$stamp.mp4")
            put(MediaStore.Video.Media.MIME_TYPE, "video/mp4")
            put(MediaStore.Video.Media.RELATIVE_PATH, Environment.DIRECTORY_MOVIES + "/LiteRec")
            put(MediaStore.Video.Media.IS_PENDING, 1)
        }
        val resolver = context.contentResolver
        val uri = resolver.insert(MediaStore.Video.Media.EXTERNAL_CONTENT_URI, values) ?: return null
        return try {
            resolver.openOutputStream(uri)?.use { out ->
                FileInputStream(file).use { input -> input.copyTo(out, 64 * 1024) }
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
