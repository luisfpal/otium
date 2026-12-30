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

    /** Puts these right after what plays now, wherever they were before. */
    fun next(ids: List<String>): Queue {
        val new = ids - setOfNotNull(now)
        fun List<String>.with(): List<String> { val rest = this - new.toSet(); val at = rest.indexOf(now) + 1; return rest.take(at) + new + rest.drop(at) }
        return copy(seen = seen.with(), items = items.with())
    }

    /** [auto] is the end of an item. Repeating one ends only when he presses next. */
    fun next(auto: Boolean): String? = if (auto && repeat == Repeat.One) now else step(1)

    fun previous(): String? = step(-1)

    private fun arranged() = copy(items = if (!isShuffled || now == null) seen else listOf(now) + (seen - now).shuffled())

    private fun step(by: Int): String? {
        // A video watched from YouTube is in no list; what he put after it still follows.
        if (now == null) return items.firstOrNull().takeIf { by > 0 }
        val at = items.indexOf(now)
        if (at < 0) return null
        return items.getOrNull(at + by) ?: if (repeat == Repeat.Off) null else if (by > 0) items.first() else items.last()
    }
}
