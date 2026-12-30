package io.github.luisfpal.otium

import android.content.ComponentName
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import android.provider.OpenableColumns
import android.webkit.MimeTypeMap
import java.io.File
import java.io.IOException

/** Where finished files live: the phone's own Movies and Music, so any player finds them. */
class Shelf(private val context: Context) {
    private val resolver get() = context.contentResolver

    @Synchronized // Two of the same name at the same moment would take the same place.
    fun add(file: File, title: String, kind: Format.Kind): Uri {
        val video = kind == Format.Kind.Video
        val volume = MediaStore.VOLUME_EXTERNAL_PRIMARY
        val collection = if (video) MediaStore.Video.Media.getContentUri(volume) else MediaStore.Audio.Media.getContentUri(volume)
        val folder = if (video) Environment.DIRECTORY_MOVIES else Environment.DIRECTORY_MUSIC
        val uri = resolver.insert(collection, ContentValues().apply {
            put(MediaStore.MediaColumns.DISPLAY_NAME, free(collection, title, file.extension))
            put(MediaStore.MediaColumns.MIME_TYPE, mime(file.extension))
            put(MediaStore.MediaColumns.RELATIVE_PATH, "$folder/Otium")
            put(MediaStore.MediaColumns.IS_PENDING, 1)
        }) ?: throw IOException("The phone refused a new file in $folder.")
        try {
            resolver.openOutputStream(uri)!!.use { out -> file.inputStream().use { it.copyTo(out, 1 shl 20) } }
            resolver.update(uri, ContentValues().apply { put(MediaStore.MediaColumns.IS_PENDING, 0) }, null, null)
        } catch (error: Exception) {
            resolver.delete(uri, null, null)
            throw error
        }
        return uri
    }

    private fun free(collection: Uri, title: String, extension: String) = Names.free(Names.file(title)) { name ->
        resolver.query(collection, arrayOf(MediaStore.MediaColumns._ID), "${MediaStore.MediaColumns.DISPLAY_NAME} = ?", arrayOf("$name.$extension"), null)?.use { it.count > 0 } == true
    } + ".$extension"

    /** The file follows the title. A file of another app keeps its name; only the list calls it differently. */
    @Synchronized
    fun rename(uri: Uri, title: String) {
        val old = name(uri) ?: return
        val collection = Uri.parse(uri.toString().substringBeforeLast('/'))
        if (uri.authority != MediaStore.AUTHORITY || old.substringBeforeLast('.') == Names.file(title)) return
        resolver.update(uri, ContentValues().apply { put(MediaStore.MediaColumns.DISPLAY_NAME, free(collection, title, old.substringAfterLast('.'))) }, null, null)
    }

    fun name(uri: Uri): String? = resolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null }

    /** What a file he picked is, or nothing when it is neither a song nor a video. */
    fun look(uri: Uri): Found? {
        val name = name(uri) ?: uri.lastPathSegment ?: return null
        val type = resolver.getType(uri) ?: MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.').lowercase())
        val kind = when {
            type?.startsWith("video/") == true || name.substringAfterLast('.').lowercase() in videos -> Format.Kind.Video
            type?.startsWith("audio/") == true || type == "application/ogg" || name.substringAfterLast('.').lowercase() in songs -> Format.Kind.Audio
            else -> return null
        }
        val facts = MediaMetadataRetriever()
        var artist: String? = null
        val seconds = try {
            facts.setDataSource(context, uri)
            artist = facts.extractMetadata(MediaMetadataRetriever.METADATA_KEY_ARTIST)?.ifBlank { null }
            facts.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION)?.toLong()?.div(1000)?.toInt()
        } catch (_: RuntimeException) {
            null // Not a kind the phone reads; the length is learned when it plays.
        } finally {
            facts.release()
        }
        return Found(name.substringBeforeLast('.'), kind, seconds, artist)
    }

    class Found(val title: String, val kind: Format.Kind, val seconds: Int?, val artist: String?)

    fun has(uri: Uri): Boolean {
        val inTrash = isOurs(uri) && Build.VERSION.SDK_INT >= Build.VERSION_CODES.R
        val column = if (inTrash) MediaStore.MediaColumns.IS_TRASHED else OpenableColumns.DISPLAY_NAME
        return resolver.query(uri, arrayOf(column), null, null, null)?.use { it.moveToFirst() && !(inTrash && it.getInt(0) == 1) } == true
    }

    /** Only files the app saved are deleted. One he added from elsewhere leaves the list and stays where it is. */
    fun isOurs(uri: Uri) = uri.authority == MediaStore.AUTHORITY

    fun delete(uri: Uri) {
        if (!isOurs(uri)) return
        // The phone keeps it in its own trash for a month, so a slip of the finger can be undone.
        if (canRestore) trash(uri, true)
        else try { resolver.delete(uri, null, null) } catch (_: SecurityException) { } // Already deleted from another app.
    }

    val canRestore = Build.VERSION.SDK_INT >= Build.VERSION_CODES.R

    fun restore(uri: Uri) { if (canRestore) trash(uri, false) }

    private fun trash(uri: Uri, on: Boolean) {
        try {
            resolver.update(uri, ContentValues().apply { put(MediaStore.MediaColumns.IS_TRASHED, if (on) 1 else 0) }, null, null)
        } catch (_: SecurityException) {
            // Already deleted from another app.
        }
    }

    fun share(uri: Uri): Intent = Intent.createChooser(
        Intent(Intent.ACTION_SEND).setType(resolver.getType(uri) ?: "*/*").putExtra(Intent.EXTRA_STREAM, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION), null,
    )

    /** Asked for by a button, so it does not count as leaving the video for its small window. */
    fun share(link: String): Intent = Intent.createChooser(Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, link), null)
        .putExtra(Intent.EXTRA_EXCLUDE_COMPONENTS, arrayOf(ComponentName(context, MainActivity::class.java))).addFlags(Intent.FLAG_ACTIVITY_NO_USER_ACTION)

    private companion object {
        val videos = setOf("mkv", "webm", "avi", "wmv", "flv", "mov", "mp4", "m4v", "ts", "mts", "m2ts", "mpg", "mpeg", "vob", "ogv", "3gp", "rmvb", "asf")
        val songs = setOf("ogg", "opus", "flac", "wma", "ape", "wav", "aiff", "aif", "mka", "ac3", "dts", "amr", "mid", "mp3", "m4a", "aac")
    }

    private fun mime(extension: String) = when (extension) {
        "mp4" -> "video/mp4"
        "m4a" -> "audio/mp4"
        "mp3" -> "audio/mpeg"
        else -> error("No format in shared/formats.json makes a .$extension file")
    }
}
