package io.github.luisfpal.otium

import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch

/** What YouTube answered about a video stays good for hours. So one he comes back to starts at once, and so does the next one, asked for ahead. */
class Asked(private val scope: CoroutineScope, private val clock: () -> Long, private val ask: suspend (String) -> Engine.Stream) {
    private class Answer(val at: Long, val stream: Engine.Stream)
    private class Coming(val link: String, val job: Job, val stream: CompletableDeferred<Engine.Stream?>)

    private val answers = LinkedHashMap<String, Answer>()
    private var coming: Coming? = null
    private var forgotten: Pair<String, Long>? = null

    private fun kept(link: String) = synchronized(answers) { answers[link]?.takeIf { clock() - it.at < GOOD }?.stream }

    private fun keep(link: String, stream: Engine.Stream) = synchronized(answers) {
        if (stream.isLive) return@synchronized
        answers.remove(link)
        answers[link] = Answer(clock(), stream)
        if (answers.size > MOST) answers.remove(answers.keys.first())
    }

    suspend fun of(link: String): Engine.Stream = kept(link)
        ?: coming?.takeIf { it.link == link }?.stream?.await()
        ?: ask(link).also { keep(link, it) }

    fun ahead(link: String) {
        if (kept(link) != null || coming?.link == link && coming?.job?.isActive == true) return
        coming?.job?.cancel()
        val stream = CompletableDeferred<Engine.Stream?>()
        val job = scope.launch {
            // What went wrong is asked again, and said, when he gets there.
            stream.complete(try { ask(link).also { keep(link, it) } } catch (cancelled: CancellationException) { throw cancelled } catch (_: Exception) { null })
        }
        job.invokeOnCompletion { stream.complete(null) }
        coming = Coming(link, job, stream)
    }

    fun forget(link: String): Boolean = synchronized(answers) {
        val isFirst = forgotten?.let { it.first != link || clock() - it.second > FRESH } ?: true
        forgotten = link to clock()
        answers.remove(link) != null && isFirst
    }

    private companion object {
        /** An address belongs to one connection and ends after six hours. */
        const val GOOD = 3 * 3_600_000L
        const val FRESH = 60_000L
        const val MOST = 30
    }
}
