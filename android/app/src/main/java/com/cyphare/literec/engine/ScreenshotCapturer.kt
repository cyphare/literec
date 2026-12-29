package com.cyphare.literec.engine

import android.content.ContentValues
import android.content.Context
import android.graphics.Bitmap
import android.graphics.PixelFormat
import android.hardware.display.DisplayManager
import android.hardware.display.VirtualDisplay
import android.media.ImageReader
import android.media.projection.MediaProjection
import android.net.Uri
import android.os.Environment
import android.os.Handler
import android.os.HandlerThread
import android.provider.MediaStore
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.concurrent.atomic.AtomicBoolean

object ScreenshotCapturer {
    fun captureSingleFrame(
        context: Context,
        mediaProjection: MediaProjection,
        width: Int,
        height: Int,
        dpi: Int,
        onFinished: (Uri?) -> Unit
    ) {
        val bgThread = HandlerThread("LiteRec-Screenshot").apply { start() }
        val bgHandler = Handler(bgThread.looper)
        val captured = AtomicBoolean(false)

        var virtualDisplay: VirtualDisplay? = null
        val imageReader = ImageReader.newInstance(width, height, PixelFormat.RGBA_8888, 2)

        val projCb = object : MediaProjection.Callback() {
            override fun onStop() {}
        }
        mediaProjection.registerCallback(projCb, bgHandler)

        fun cleanup(result: Uri?) {
            try { virtualDisplay?.release() } catch (_: Throwable) {}
            try { imageReader.close() } catch (_: Throwable) {}
            try { mediaProjection.unregisterCallback(projCb) } catch (_: Throwable) {}
            try { mediaProjection.stop() } catch (_: Throwable) {}
            bgThread.quitSafely()
            onFinished(result)
        }

        imageReader.setOnImageAvailableListener({ reader ->
            if (!captured.compareAndSet(false, true)) return@setOnImageAvailableListener
            var uri: Uri? = null
            try {
                val img = reader.acquireLatestImage()
                if (img != null) {
                    try {
                        val plane = img.planes[0]
                        val buffer = plane.buffer
                        val pixelStride = plane.pixelStride
                        val rowStride = plane.rowStride
                        val rowPadding = rowStride - pixelStride * width
                        val rawBmp = Bitmap.createBitmap(
                            width + rowPadding / pixelStride,
                            height,
                            Bitmap.Config.ARGB_8888
                        )
                        rawBmp.copyPixelsFromBuffer(buffer)
                        val cropped = if (rawBmp.width != width) {
                            Bitmap.createBitmap(rawBmp, 0, 0, width, height).also { rawBmp.recycle() }
                        } else {
                            rawBmp
                        }
                        uri = savePngToMediaStore(context, cropped)
                        cropped.recycle()
                    } finally {
                        img.close()
                    }
                }
            } catch (_: Throwable) {
            }
            cleanup(uri)
        }, bgHandler)

        virtualDisplay = mediaProjection.createVirtualDisplay(
            "LiteRecScreenshot",
            width,
            height,
            dpi.coerceAtLeast(160),
            DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR,
            imageReader.surface,
            null,
            bgHandler
        )

        // Timeout guard so resources never leak if no frame arrives
        bgHandler.postDelayed({
            if (captured.compareAndSet(false, true)) {
                cleanup(null)
            }
        }, 3000L)
    }

    private fun savePngToMediaStore(context: Context, bitmap: Bitmap): Uri? {
        val stamp = SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())
        val values = ContentValues().apply {
            put(MediaStore.Images.Media.DISPLAY_NAME, "LiteRec_Shot_$stamp.png")
            put(MediaStore.Images.Media.MIME_TYPE, "image/png")
            put(MediaStore.Images.Media.RELATIVE_PATH, Environment.DIRECTORY_PICTURES + "/LiteRec")
            put(MediaStore.Images.Media.IS_PENDING, 1)
        }
        val resolver = context.contentResolver
        val uri = resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values) ?: return null
        return try {
            resolver.openOutputStream(uri)?.use { out ->
                bitmap.compress(Bitmap.CompressFormat.PNG, 100, out)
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
