package io.github.luisfpal.otium

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

@Serializable
enum class Repeat { @SerialName("off") Off, @SerialName("all") All, @SerialName("one") One }

/** What plays, and what plays next. Holds no player. */
@Serializable
data class Queue(
    val now: String? = null,
    val repeat: Repeat = Repeat.Off,
    val isShuffled: Boolean = false,
    private val seen: List<String> = emptyList(),
    val items: List<String> = emptyList(),
) {
    fun play(id: String, among: List<String>) = copy(now = id, seen = among).arranged()

    fun shuffle(on: Boolean) = copy(isShuffled = on).arranged()

    /** Items deleted from the list leave the queue; the rest keeps its order. */
    fun keep(exists: (String) -> Boolean) = copy(now = now?.takeIf(exists), seen = seen.filter(exists), items = items.filter(exists))

    fun clear() = copy(now = null, seen = emptyList(), items = emptyList())

    fun move(to: String) = copy(now = to)

    /** [auto] is the end of an item. Repeating one ends only when he presses next. */
    fun next(auto: Boolean): String? = if (auto && repeat == Repeat.One) now else step(1)

    fun previous(): String? = step(-1)

    private fun arranged() = copy(items = if (!isShuffled || now == null) seen else listOf(now) + (seen - now).shuffled())

    private fun step(by: Int): String? {
        val at = items.indexOf(now ?: return null)
        if (at < 0) return null
        return items.getOrNull(at + by) ?: if (repeat == Repeat.Off) null else if (by > 0) items.first() else items.last()
    }
}
