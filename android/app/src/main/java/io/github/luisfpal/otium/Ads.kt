package io.github.luisfpal.otium

import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder
import java.security.MessageDigest
import kotlin.math.abs
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException

/** An ad the maker of a video put inside it, in seconds. [of] is the length of the video it was measured on, or 0. */
@Serializable
data class Ad(val start: Double, val end: Double, val of: Double)

/** Finds them in SponsorBlock, a public list kept by viewers (sponsor.ajay.app, CC BY-NC-SA 4.0). */
class Ads(file: String) {
    private val categories = Shared.json.decodeFromString<File>(file).categories

    /** Null when there is no answer, an empty list when nobody marked an ad. */
    suspend fun find(link: String): List<Ad>? = withContext(Dispatchers.IO) {
        val video = Links.videoId(link) ?: return@withContext null
        fun list(words: List<String>) = URLEncoder.encode(words.joinToString(",", "[", "]") { "\"$it\"" }, "UTF-8")
        val connection = URL("https://sponsor.ajay.app/api/skipSegments/${hash(video)}?categories=${list(categories)}&actionTypes=${list(listOf("skip"))}").openConnection() as HttpURLConnection
        connection.connectTimeout = 10_000
        connection.readTimeout = 10_000
        try {
            when (connection.responseCode) {
                200 -> read(connection.inputStream.bufferedReader().readText(), video)
                404 -> emptyList()
                else -> null
            }
        } catch (_: IOException) {
            null
        } catch (_: SerializationException) {
            null
        } finally {
            connection.disconnect()
        }
    }

    @Serializable private class File(val categories: List<String>)
    @Serializable private class Group(val videoID: String, val segments: List<Segment>)
    @Serializable private class Segment(val segment: List<Double>, val videoDuration: Double = 0.0)

    companion object {
        /** The list is asked for a group of videos, so it never learns which one is watched. */
        fun hash(video: String) = MessageDigest.getInstance("SHA-256").digest(video.toByteArray()).joinToString("") { "%02x".format(it) }.take(5)

        fun read(answer: String, video: String) = Shared.json.decodeFromString<List<Group>>(answer).filter { it.videoID == video }.flatMap { it.segments }
            .filter { it.segment.size == 2 && it.segment[1] > it.segment[0] }.map { Ad(it.segment[0], it.segment[1], it.videoDuration) }
    }
}

/** Where to land when playing went from one moment to the next and met an ad. Jumping into one on purpose plays it. */
fun List<Ad>.landing(from: Double, to: Double, length: Double): Double? {
    if (to < from || to - from >= 3) return null
    return firstOrNull { from <= it.start && to >= it.start && to < it.end && (it.of == 0.0 || length == 0.0 || abs(it.of - length) < 2) }?.end
}
