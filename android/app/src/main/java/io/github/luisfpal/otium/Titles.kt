package io.github.luisfpal.otium

import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException

/** The name of a video in a fraction of a second, from YouTube's public oEmbed address. */
object Titles {
    @Serializable
    class Title(val title: String, @SerialName("author_name") val channel: String, @SerialName("author_url") val maker: String? = null)

    /** Null when something else answered, such as the page of a hotel's Wi-Fi. */
    fun read(answer: String): Title? = try { Shared.json.decodeFromString<Title>(answer) } catch (_: SerializationException) { null }

    suspend fun fetch(link: String): Title? = withContext(Dispatchers.IO) {
        val address = "https://www.youtube.com/oembed?format=json&url=" + URLEncoder.encode(link, "UTF-8")
        val connection = URL(address).openConnection() as HttpURLConnection
        connection.connectTimeout = 10_000
        connection.readTimeout = 10_000
        try {
            read(connection.inputStream.bufferedReader().readText())
        } catch (_: IOException) {
            null // The row keeps its link as its name until the download brings the title.
        } finally {
            connection.disconnect()
        }
    }
}
