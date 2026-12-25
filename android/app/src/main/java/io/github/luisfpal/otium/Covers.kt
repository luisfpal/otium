package io.github.luisfpal.otium

import android.content.Context
import android.graphics.BitmapFactory
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.util.LruCache
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap

/** The cover a file carries, or a picture from a little way into the video. */
object Covers {
    private val known = LruCache<String, ImageBitmap>(60)

    fun of(context: Context, uri: String): ImageBitmap? = known[uri] ?: find(context, Uri.parse(uri))?.also { known.put(uri, it) }

    private fun find(context: Context, uri: Uri): ImageBitmap? {
        val file = MediaMetadataRetriever()
        return try {
            file.setDataSource(context, uri)
            val art = file.embeddedPicture?.let { BitmapFactory.decodeByteArray(it, 0, it.size) }
            val length = file.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)?.toLong() ?: 0
            (art ?: file.getScaledFrameAtTime(minOf(length / 10, 30_000) * 1000, MediaMetadataRetriever.OPTION_CLOSEST_SYNC, 640, 360))?.asImageBitmap()
        } catch (_: RuntimeException) {
            null // Not a kind the phone reads: the row shows a sign instead.
        } finally {
            file.release()
        }
    }
}
