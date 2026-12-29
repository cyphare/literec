package com.cyphare.literec.media

import android.content.ContentUris
import android.content.Context
import android.graphics.Bitmap
import android.net.Uri
import android.provider.MediaStore
import android.util.Size

data class CaptureItem(
    val uri: Uri,
    val displayName: String,
    val mimeType: String,
    val extension: String,
    val sizeBytes: Long,
    val durationMs: Long,
    val width: Int,
    val height: Int,
    val dateAddedSec: Long
)

object MediaLibraryRepository {
    fun listCaptures(context: Context): List<CaptureItem> {
        val items = ArrayList<CaptureItem>()
        val resolver = context.contentResolver

        // 1. Videos in Movies/LiteRec
        val vProj = arrayOf(
            MediaStore.Video.Media._ID,
            MediaStore.Video.Media.DISPLAY_NAME,
            MediaStore.Video.Media.MIME_TYPE,
            MediaStore.Video.Media.SIZE,
            MediaStore.Video.Media.DURATION,
            MediaStore.Video.Media.WIDTH,
            MediaStore.Video.Media.HEIGHT,
            MediaStore.Video.Media.DATE_ADDED
        )
        resolver.query(
            MediaStore.Video.Media.EXTERNAL_CONTENT_URI,
            vProj,
            "${MediaStore.Video.Media.RELATIVE_PATH} LIKE ?",
            arrayOf("%LiteRec%"),
            "${MediaStore.Video.Media.DATE_ADDED} DESC"
        )?.use { c ->
            while (c.moveToNext()) {
                val id = c.getLong(0)
                val name = c.getString(1) ?: "LiteRec.mp4"
                items.add(
                    CaptureItem(
                        uri = ContentUris.withAppendedId(MediaStore.Video.Media.EXTERNAL_CONTENT_URI, id),
                        displayName = name,
                        mimeType = c.getString(2) ?: "video/mp4",
                        extension = "MP4",
                        sizeBytes = c.getLong(3),
                        durationMs = c.getLong(4),
                        width = c.getInt(5),
                        height = c.getInt(6),
                        dateAddedSec = c.getLong(7)
                    )
                )
            }
        }

        // 2. GIFs and Screenshots in Pictures/LiteRec
        val iProj = arrayOf(
            MediaStore.Images.Media._ID,
            MediaStore.Images.Media.DISPLAY_NAME,
            MediaStore.Images.Media.MIME_TYPE,
            MediaStore.Images.Media.SIZE,
            MediaStore.Images.Media.WIDTH,
            MediaStore.Images.Media.HEIGHT,
            MediaStore.Images.Media.DATE_ADDED
        )
        resolver.query(
            MediaStore.Images.Media.EXTERNAL_CONTENT_URI,
            iProj,
            "${MediaStore.Images.Media.RELATIVE_PATH} LIKE ?",
            arrayOf("%LiteRec%"),
            "${MediaStore.Images.Media.DATE_ADDED} DESC"
        )?.use { c ->
            while (c.moveToNext()) {
                val id = c.getLong(0)
                val name = c.getString(1) ?: "LiteRec.png"
                val mime = c.getString(2) ?: "image/png"
                val ext = if (mime.contains("gif", ignoreCase = true) || name.endsWith(".gif", true)) "GIF" else "PNG"
                items.add(
                    CaptureItem(
                        uri = ContentUris.withAppendedId(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, id),
                        displayName = name,
                        mimeType = mime,
                        extension = ext,
                        sizeBytes = c.getLong(3),
                        durationMs = 0L,
                        width = c.getInt(4),
                        height = c.getInt(5),
                        dateAddedSec = c.getLong(6)
                    )
                )
            }
        }

        items.sortByDescending { it.dateAddedSec }
        return items.take(50)
    }

    fun loadThumbnail(context: Context, uri: Uri): Bitmap? {
        return try {
            context.contentResolver.loadThumbnail(uri, Size(240, 160), null)
        } catch (_: Throwable) {
            null
        }
    }

    fun deleteItem(context: Context, uri: Uri): Boolean {
        return try {
            context.contentResolver.delete(uri, null, null) > 0
        } catch (_: Throwable) {
            false
        }
    }
}
