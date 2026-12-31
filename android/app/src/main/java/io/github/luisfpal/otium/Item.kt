package io.github.luisfpal.otium

import android.util.AtomicFile
import android.util.Log
import kotlinx.serialization.SerializationException
import java.io.File
import java.util.UUID
import kotlinx.serialization.KSerializer
import kotlinx.serialization.Serializable
import kotlinx.serialization.builtins.ListSerializer

@Serializable
data class Item(
    /** The YouTube address. A file he added himself has none. */
    val link: String?,
    /** Empty for a file he added himself. */
    val formatId: String,
    val title: String? = null,
    val channel: String? = null,
    val seconds: Int? = null,
    val state: State = State.Ready,
    val id: String = UUID.randomUUID().toString(),
    /** Lists written before the app could play have no kind. */
    val kind: Format.Kind = if (formatId.startsWith("audio")) Format.Kind.Audio else Format.Kind.Video,
    /** Where he left it, in milliseconds. */
    val position: Long = 0,
    /** He chose the title himself, so YouTube's never replaces it. */
    val isRenamed: Boolean = false,
    /** The ads inside it, kept so they are skipped without a connection too. */
    val ads: List<Ad>? = null,
    /** He chose this video himself. One that came with a whole playlist waits only while the save sheet is open. */
    val isPicked: Boolean = false,
) {
    @Serializable
    sealed interface State {
        @Serializable data object Ready : State
        @Serializable data object Waiting : State
        @Serializable data object Saving : State
        @Serializable data class Saved(val uri: String, val bytes: Long) : State
        @Serializable data class Failed(val message: String) : State
    }

    val thumbnail get() = link?.let(Links::videoId)?.let { "https://i.ytimg.com/vi/$it/mqdefault.jpg" }
    val uri get() = (state as? State.Saved)?.uri
    val isUnfinished get() = state == State.Waiting || state == State.Saving
}

@Serializable
data class Playlist(val name: String, val items: List<String> = emptyList(), val id: String = UUID.randomUUID().toString())

/** A list kept in one JSON file, so it survives the app being killed at any moment. */
class ListFile<T>(file: File, private val of: KSerializer<T>) {
    private val file = AtomicFile(file)

    fun load(): List<T> {
        if (!file.baseFile.exists()) return emptyList()
        return try {
            Shared.json.decodeFromString(ListSerializer(of), file.readFully().decodeToString())
        } catch (error: SerializationException) {
            // What cannot be read is put aside, never written over.
            Log.w("Otium", "${file.baseFile} cannot be read", error)
            file.baseFile.renameTo(File("${file.baseFile}.unreadable"))
            emptyList()
        }
    }

    fun save(list: List<T>) {
        val out = file.startWrite()
        try {
            out.write(Shared.json.encodeToString(ListSerializer(of), list).toByteArray())
            file.finishWrite(out)
        } catch (error: Exception) {
            file.failWrite(out)
            throw error
        }
    }
}
