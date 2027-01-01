package io.github.luisfpal.otium

import java.io.IOException
import java.net.URL
import java.util.Locale
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.Serializable

/** One set of YouTube's captions. Automatic ones were heard by YouTube, not written by a person. */
@Serializable
data class Caption(val language: String, val name: String?, val address: String, val isAutomatic: Boolean) {
    val id get() = "youtube $language" + if (isAutomatic) " automatic" else ""

    /** "en-US" and "en" are one language to a reader. */
    val root get() = language.substringBefore('-')
    val label: String get() {
        val plain = Locale.forLanguageTag(language).displayName.ifEmpty { name ?: language }
        return if (isAutomatic) tr("{}, automatic", plain) else plain
    }

    /** The words and when they are said, or nothing without a connection. */
    suspend fun cues(): List<Cue> = withContext(Dispatchers.IO) {
        try {
            val line = URL(address).openConnection().apply { connectTimeout = 10_000; readTimeout = 10_000 }
            Cue.read(line.getInputStream().bufferedReader().use { it.readText() })
        } catch (_: IOException) {
            emptyList()
        } catch (_: IllegalArgumentException) {
            emptyList() // Not captions.
        }
    }

    companion object {
        /** The language that is spoken first, a person's words before the automatic ones, the rest by name.
         *  YouTube dubs some videos into many languages and hears words in each dub: only those of the real voice count. */
        fun sort(written: List<Caption>, heard: List<Caption>, spoken: String?): List<Caption> {
            val (own, others) = written.partition { it.root == spoken?.substringBefore('-') }
            val real = heard.filter { it.root == spoken?.substringBefore('-') }.ifEmpty { heard }
            return own.sortedWith(compareBy({ it.language != spoken }, { it.language })) + real + others.sortedBy { it.label }
        }
    }
}

/** One set of captions with everything that is said. */
@Serializable
data class Words(val caption: Caption, val cues: List<Cue>,
    /** Kept since the app tells the real voice from a dub. Older automatic ones can be in any language. */
    val isReal: Boolean = false)

/** Times are milliseconds. */
@Serializable
data class Cue(val start: Long, val end: Long, val text: String) {
    @Serializable private class File(val events: List<Event> = emptyList())
    @Serializable private class Event(val tStartMs: Long? = null, val dDurationMs: Long? = null, val segs: List<Part> = emptyList())
    @Serializable private class Part(val utf8: String = "")

    companion object {
        /** YouTube's json3. Automatic captions overlap because its player rolls two lines; here each line ends when the next begins. */
        fun read(json: String): List<Cue> {
            val lines = Shared.json.decodeFromString<File>(json).events.mapNotNull { event ->
                val text = event.segs.joinToString("") { it.utf8 }.replace("\u200B", "").trim()
                if (text.isEmpty() || event.tStartMs == null) null else Cue(event.tStartMs, event.tStartMs + (event.dDurationMs ?: 3000), text)
            }.sortedBy { it.start }
            return lines.mapIndexed { at, line ->
                // Two people speaking at the same moment stay together.
                val next = lines.subList(at + 1, lines.size).firstOrNull { it.start > line.start }?.start ?: Long.MAX_VALUE
                line.copy(end = minOf(line.end, next))
            }
        }
    }
}

fun List<Cue>.said(at: Long) = filter { at in it.start until it.end }.joinToString("\n") { it.text }.ifEmpty { null }
