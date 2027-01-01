package io.github.luisfpal.otium

import android.content.Context
import android.os.SystemClock
import android.util.Log
import com.yausername.ffmpeg.FFmpeg
import com.yausername.youtubedl_android.YoutubeDL
import com.yausername.youtubedl_android.YoutubeDLException
import com.yausername.youtubedl_android.YoutubeDLRequest
import java.io.File
import java.io.IOException
import java.util.UUID
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withPermit
import kotlinx.coroutines.withContext
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException

/** Runs yt-dlp. Knows nothing about the interface. */
class Engine(private val context: Context, private val shared: Shared) {
    /** Unpacks the engine the first time, which takes a few seconds. */
    private val ready by lazy {
        try {
            YoutubeDL.init(context)
            FFmpeg.getInstance().init(context)
        } catch (failure: YoutubeDLException) {
            Log.w("Otium", "The engine was not unpacked", failure)
            throw shared.explain("${failure.message} ${failure.cause?.message}")
        }
    }

    /** A run takes one place and an update takes them all, so the engine is never replaced under a running program. */
    private val places = Semaphore(PLACES)

    /** Downloads into [staging], which may hold a partial file from before, and returns the finished file. */
    suspend fun download(link: String, format: Format, staging: File, onLine: (OutputLine) -> Unit): File {
        staging.mkdirs()
        val lines = run(link, shared.common + format.args + listOf("-P", staging.path), onLine)
        val finished = lines.mapNotNull(OutputLine::parse).filterIsInstance<OutputLine.Finished>().lastOrNull()
        return finished?.let { File(it.path) } ?: throw DownloadFailure(shared.nothingSaved, engineMayBeOld = false)
    }

    /** The videos of a playlist or channel, without downloading them. */
    suspend fun entries(list: String): VideoList = parseEntries(run(list, shared.list) {}.joinToString("\n")) ?: throw shared.explain("")

    /** The answers YouTube gave lately, and the one being asked for ahead. */
    private val asked = Asked(CoroutineScope(SupervisorJob() + Dispatchers.Default), SystemClock::elapsedRealtime, ::ask)

    /** A video as it can be watched now, without saving it. */
    suspend fun stream(link: String): Stream = asked.of(link)

    /** He will probably want this one next. */
    fun ahead(link: String) = asked.ahead(link)

    /** An answer did not play. True when asking again can help: once, and not again within a minute. */
    fun forget(link: String) = asked.forget(link)

    private suspend fun ask(link: String): Stream {
        var last = shared.explain("")
        for ((at, arguments) in shared.stream.withIndex()) {
            try {
                val answer = if (at == 0) places.withPermit { opener.ask(link, arguments) } else run(link, arguments) {}.joinToString("\n")
                parseStream(answer)?.let { return it }
            } catch (failure: DownloadFailure) {
                last = failure
                // The slower way would hear the same, seconds later.
                if (failure.isForPage || failure.message == "No connection.") break
            } catch (failure: IOException) {
                Log.w("Otium", "The opener did not start", failure)
            }
        }
        throw last
    }

    private val opener by lazy { Opener(context, shared) { ready } }

    /** Gets the engine out of bed, so that the first video he taps does not wait for it. */
    suspend fun wake() = withContext(Dispatchers.IO) {
        try { opener.wait(shared.stream.first()) } catch (failure: Exception) { Log.w("Otium", "The engine did not wake", failure) }
        Unit
    }

    /** Returns true when a newer engine was installed. Waits for whatever is running to end. */
    suspend fun update(): Boolean {
        var taken = 0
        try {
            repeat(PLACES) { places.acquire(); taken++ }
            return withContext(Dispatchers.IO) {
                ready
                (YoutubeDL.updateYoutubeDL(context) == YoutubeDL.UpdateStatus.DONE).also { if (it) opener.renew() }
            }
        } finally {
            repeat(taken) { places.release() }
        }
    }

    private suspend fun run(link: String, arguments: List<String>, onLine: (OutputLine) -> Unit): List<String> = places.withPermit { coroutineScope {
        val name = UUID.randomUUID().toString()
        val work = async(Dispatchers.IO) {
            ready
            try {
                YoutubeDL.execute(YoutubeDLRequest(link).addCommands(arguments), name) { _, _, line -> OutputLine.parse(line)?.let(onLine) }.out.lines()
            } catch (_: YoutubeDL.CanceledException) {
                throw CancellationException()
            } catch (failure: YoutubeDLException) {
                Log.w("Otium", "yt-dlp failed on $link: ${failure.message}")
                throw shared.explain(failure.message.orEmpty())
            }
        }
        try {
            work.await()
        } catch (cancelled: CancellationException) {
            YoutubeDL.destroyProcessById(name)
            throw cancelled
        }
    } }

    data class Entry(val link: String, val title: String?, val channel: String?, val seconds: Int?)

    /** A playlist or channel with its videos. */
    data class VideoList(val title: String?, val entries: List<Entry>)

    data class Stream(val address: String, val title: String, val channel: String?, val seconds: Int?, val isLive: Boolean,
        /** Heights of the picture he can choose from, the largest first. */
        val qualities: List<Int> = emptyList(),
        /** The language that is spoken comes first. */
        val captions: List<Caption> = emptyList(),
    )

    @Serializable
    private class Part(val url: String? = null, @SerialName("manifest_url") val manifest: String? = null, val vcodec: String? = null, val acodec: String? = null, val height: Int? = null)

    @Serializable
    private class Track(val ext: String, val url: String? = null, val name: String? = null)

    @Serializable
    private class Video(val title: String? = null, val channel: String? = null, val duration: Double? = null, @SerialName("is_live") val isLive: Boolean? = null, val formats: List<Part> = emptyList(),
        val language: String? = null, val subtitles: Map<String, List<Track>>? = null, @SerialName("automatic_captions") val automatic: Map<String, List<Track>>? = null)

    @Serializable
    private class Node(val url: String? = null, val title: String? = null, val channel: String? = null, val duration: Double? = null, val entries: List<Node>? = null)

    companion object {
        private const val PLACES = 8

        /** Null when that is no answer of the engine's. */
        private inline fun <reified T> read(json: String): T? = try { Shared.json.decodeFromString<T>(json) } catch (_: SerializationException) { null }

        /** The address that carries every quality at once, so the player follows the connection. */
        fun parseStream(json: String): Stream? {
            val video = read<Video>(json) ?: return null
            val whole = video.formats.filter { "hls" in it.manifest.orEmpty() }
            val address = whole.firstOrNull()?.manifest
                ?: video.formats.lastOrNull { it.vcodec != "none" && it.acodec != "none" }?.url ?: return null
            val pictures = if (whole.isEmpty()) emptyList() else video.formats.filter { it.vcodec != "none" }
            return Stream(address, video.title ?: "YouTube", video.channel, video.duration?.toInt(), video.isLive ?: false,
                pictures.mapNotNull { it.height }.distinct().sortedDescending(), captions(video))
        }

        /** What people wrote, and what YouTube heard in the language that is spoken. Its translations of that are left out. */
        private fun captions(video: Video): List<Caption> {
            fun read(tracks: Map<String, List<Track>>, isAutomatic: Boolean) = tracks.mapNotNull { (code, forms) ->
                forms.firstOrNull { it.ext == "json3" }?.url?.let { url -> Caption(code.removeSuffix("-orig"), forms.first().name, url, isAutomatic) }
            }
            val heard = read(video.automatic.orEmpty().filterKeys { it.endsWith("-orig") }, true)
            return Caption.sort(read(video.subtitles.orEmpty() - "live_chat", false), heard, video.language ?: heard.singleOrNull()?.language)
        }

        fun parseEntries(json: String): VideoList? {
            fun flatten(node: Node): List<Entry> {
                node.entries?.let { return it.flatMap(::flatten) }
                val link = node.url?.let(Links::find)?.firstOrNull()?.takeUnless(Links::isList) ?: return emptyList()
                return listOf(Entry(link, node.title, node.channel, node.duration?.toInt()))
            }
            val node = read<Node>(json) ?: return null
            return VideoList(node.title, flatten(node))
        }
    }
}
