package com.cyphare.literec.media

import android.content.ContentValues
import android.content.Context
import android.graphics.Bitmap
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.os.Environment
import android.provider.MediaStore
import java.io.BufferedOutputStream
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

object Mp4ToGifConverter {
    fun convert(
        context: Context,
        sourceUri: Uri,
        startMs: Long,
        endMs: Long,
        fps: Int,
        maxWidth: Int,
        onProgress: (Float) -> Unit
    ): Uri? {
        if (endMs <= startMs + 100L) return null
        val safeFps = fps.coerceIn(5, 18)
        val stepMs = (1000L / safeFps).coerceAtLeast(50L)
        val totalSpan = (endMs - startMs).coerceAtLeast(1L)

        val retriever = MediaMetadataRetriever()
        val tempGif = File(context.cacheDir, "literec_gif_${System.currentTimeMillis()}.gif")

        try {
            retriever.setDataSource(context, sourceUri)
            val srcW = retriever.extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_WIDTH)?.toIntOrNull() ?: 480
            val srcH = retriever.extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_HEIGHT)?.toIntOrNull() ?: 854
            val rot = retriever.extractMetadata(MediaMetadataRetriever.METADATA_KEY_VIDEO_ROTATION)?.toIntOrNull() ?: 0
            val effW = if (rot == 90 || rot == 270) srcH else srcW
            val effH = if (rot == 90 || rot == 270) srcW else srcH

            val scale = if (effW > maxWidth) maxWidth.toDouble() / effW.toDouble() else 1.0
            val outW = (effW * scale).toInt().coerceAtLeast(64)
            val outH = (effH * scale).toInt().coerceAtLeast(64)

            val pixels = IntArray(outW * outH)
            var framesWritten = 0

            BufferedOutputStream(FileOutputStream(tempGif), 32 * 1024).use { bos ->
                val encoder = GifEncoder(bos, outW, outH, safeFps)
                var tMs = startMs
                while (tMs <= endMs) {
                    val bmp = retriever.getScaledFrameAtTime(
                        tMs * 1000L,
                        MediaMetadataRetriever.OPTION_CLOSEST,
                        outW,
                        outH
                    )
                    if (bmp != null) {
                        val fitted = if (bmp.width != outW || bmp.height != outH) {
                            Bitmap.createScaledBitmap(bmp, outW, outH, true).also { bmp.recycle() }
                        } else {
                            bmp
                        }
                        fitted.getPixels(pixels, 0, outW, 0, 0, outW, outH)
                        fitted.recycle()
                        encoder.writeFrameArgb(pixels)
                        framesWritten++
                    }
                    onProgress(((tMs - startMs).toFloat() / totalSpan.toFloat()).coerceIn(0f, 0.98f))
                    tMs += stepMs
                }
                encoder.finish()
            }

            if (framesWritten == 0 || !tempGif.exists()) return null
            onProgress(1f)
            return publishGifToMediaStore(context, tempGif)
        } catch (_: Throwable) {
            return null
        } finally {
            try { retriever.release() } catch (_: Throwable) {}
            try { tempGif.delete() } catch (_: Throwable) {}
        }
    }

    private fun publishGifToMediaStore(context: Context, file: File): Uri? {
        val stamp = SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())
        val values = ContentValues().apply {
            put(MediaStore.Images.Media.DISPLAY_NAME, "LiteRec_$stamp.gif")
            put(MediaStore.Images.Media.MIME_TYPE, "image/gif")
            put(MediaStore.Images.Media.RELATIVE_PATH, Environment.DIRECTORY_PICTURES + "/LiteRec")
            put(MediaStore.Images.Media.IS_PENDING, 1)
        }
        val resolver = context.contentResolver
        val uri = resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values) ?: return null
        return try {
            resolver.openOutputStream(uri)?.use { out ->
                FileInputStream(file).use { input -> input.copyTo(out, 32 * 1024) }
            }
            val done = ContentValues().apply { put(MediaStore.Images.Media.IS_PENDING, 0) }
            resolver.update(uri, done, null, null)
            uri
        } catch (_: Throwable) {
            try { resolver.delete(uri, null, null) } catch (_: Throwable) {}
            null
        }
    }
}
