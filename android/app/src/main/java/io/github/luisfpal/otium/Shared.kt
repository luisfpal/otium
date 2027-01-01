package io.github.luisfpal.otium

import java.io.InputStream
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json

/** The files in `shared/`, which the Mac app reads too. */
class Shared(open: (String) -> InputStream) {
    private val file = json.decodeFromString<FormatsFile>(open("formats.json").text())
    private val failures = json.decodeFromString<Failures>(open("failures.json").text())

    val ads = Ads(open("ads.json").text())

    val common get() = file.common
    val list get() = file.list
    /** Ways to ask for a video to watch now, the fastest first. */
    val stream get() = file.stream
    val formats get() = file.formats
    val nothingSaved get() = failures.nothingSaved

    fun format(id: String) = formats.firstOrNull { it.id == id } ?: formats.first()

    fun formats(kind: Format.Kind) = formats.filter { it.kind == kind }

    fun explain(log: String): DownloadFailure {
        val text = log.lowercase()
        val hit = failures.known.firstOrNull { known -> known.match.any { it in text } }
        return if (hit != null) DownloadFailure(hit.say, engineMayBeOld = false, isForPage = hit.onPage) else DownloadFailure(failures.unknown, engineMayBeOld = true)
    }

    companion object {
        val json = Json { ignoreUnknownKeys = true }
        private fun InputStream.text() = bufferedReader().use { it.readText() }
    }

    @Serializable private class FormatsFile(val common: List<String>, val list: List<String>, val stream: List<List<String>>, val formats: List<Format>)
    @Serializable private class Failures(val nothingSaved: String, val unknown: String, val known: List<Known>)
    @Serializable private class Known(val match: List<String>, val say: String, val onPage: Boolean = false)
}

@Serializable
data class Format(val id: String, val kind: Kind, val label: String, val extension: String, val args: List<String>) {
    @Serializable
    enum class Kind { @SerialName("video") Video, @SerialName("audio") Audio }
}

/** [isForPage]: YouTube refuses the app, and its own page still plays the video. */
class DownloadFailure(override val message: String, val engineMayBeOld: Boolean, val isForPage: Boolean = false) : Exception(message)
