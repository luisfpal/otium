package io.github.luisfpal.otium

object Links {
    private val breaks = Regex("""[\s<>"'()\[\],]+""")
    private val address = Regex("""^(?:https?://)?([^/?#]+)/?([^?#]*)(?:\?([^#]*))?.*$""", RegexOption.IGNORE_CASE)
    private val videoId = Regex("""[A-Za-z0-9_-]{11}""")

    /** Every YouTube link in a text, cleaned, in order, once each. */
    fun find(text: String): List<String> = text.split(breaks).mapNotNull(::clean).distinct()

    fun isList(link: String) = "/watch?" !in link

    fun videoId(link: String) = if (isList(link)) null else link.substringAfter("v=")

    private fun clean(word: String): String? {
        val match = address.matchEntire(word.trim('.', ';', ':', '!')) ?: return null
        val host = match.groupValues[1].lowercase()
        val path = match.groupValues[2].split('/').filter { it.isNotEmpty() }
        val query = match.groupValues[3].split('&').associate { it.substringBefore('=') to it.substringAfter('=', "") }

        if (host == "youtu.be") return watch(path.firstOrNull())
        if (host != "youtube.com" && !host.endsWith(".youtube.com")) return null
        val first = path.firstOrNull() ?: return null
        return when {
            first == "watch" -> watch(query["v"])
            first in setOf("shorts", "live", "embed") -> watch(path.getOrNull(1))
            first == "playlist" -> query["list"]?.let { "https://www.youtube.com/playlist?list=$it" }
            first.startsWith("@") || (first in setOf("channel", "c", "user") && path.size > 1) -> "https://www.youtube.com/" + path.joinToString("/")
            else -> null
        }
    }

    private fun watch(id: String?) = id?.takeIf(videoId::matches)?.let { "https://www.youtube.com/watch?v=$it" }
}
