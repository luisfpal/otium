package io.github.luisfpal.otium

import android.content.Context
import android.net.Uri
import android.os.SystemClock
import android.util.Log
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.edit
import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.roundToInt
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.serialization.SerializationException
import kotlinx.serialization.Serializable

/** What is playing, whether from the list or straight from YouTube. */
@Serializable
data class Now(val id: String?, val link: String?, val uri: String?, val title: String, val channel: String?, val kind: Format.Kind, val maker: String? = null) {
    /** The video of YouTube's he is watching. What he saved is his own, and nothing of YouTube's belongs beside it. */
    val watched get() = link.takeIf { id == null }
    val thumbnail get() = link?.let(Links::videoId)?.let { "https://i.ytimg.com/vi/$it/hqdefault.jpg" }
}

/** What was on when the app closed, so it is there again when he comes back. */
@Serializable
data class Last(val now: Now, val queue: Queue, val time: Long, val length: Long, val films: List<Film> = emptyList(), val at: Int = 0)

/** A video of YouTube's in the row that plays by itself. */
@Serializable
data class Film(val link: String, val title: String = "")

sealed interface Sleep {
    data class At(val time: Long) : Sleep
    data object EndOfThis : Sleep
}

/** Lives as long as the process; touched only on the main thread. */
class Player(private val context: Context, val store: Store, private val scope: CoroutineScope) {
    private val settings = context.getSharedPreferences("player", Context.MODE_PRIVATE)
    private val phone by lazy { PhoneBackend(context).also(::listen) }
    private val vlc by lazy { VlcBackend(context).also(::listen) }

    var now by mutableStateOf<Now?>(null)
        private set
    var isPlaying by mutableStateOf(false)
        private set
    var isWaiting by mutableStateOf(false)
        private set
    var time by mutableStateOf(0L)
        private set
    var length by mutableStateOf(0L)
        private set
    var failure by mutableStateOf<String?>(null)
        private set
    var queue by mutableStateOf(Queue(isShuffled = settings.getBoolean("shuffle", false)))
        private set
    var sleep by mutableStateOf<Sleep?>(null)
        private set
    var speed by mutableStateOf(1f)
        private set
    /** Languages and subtitles, when there is something to choose. */
    var choices by mutableStateOf<List<Choice>>(emptyList())
        private set
    /** Heights this video comes in, for one watched from YouTube. */
    var qualities by mutableStateOf<List<Int>>(emptyList())
        private set
    /** The height he wants, or nothing to follow the connection. */
    var quality by mutableStateOf(settings.getInt("quality", 0).takeIf { it > 0 })
        private set
    /** The height that is on the screen now. */
    var height by mutableStateOf<Int?>(null)
        private set
    private var captions = emptyList<Caption>()
    private var words by mutableStateOf<Words?>(null)
    /** The words being said now. */
    val said get() = words?.cues?.said(time)
    var backend by mutableStateOf<Backend?>(null)
        private set
    /** The full screen of the player is showing. */
    var isOpen by mutableStateOf(false)

    /** The lock screen and the notification follow what is told here. */
    var onChange: () -> Unit = {}
    private var asking: Job? = null
    private var sleeping: Job? = null
    private var kept = 0L

    init { store.onChanged = ::followStore }

    var isLive by mutableStateOf(false)
        private set
    private var ads = emptyList<Ad>()
    /** With one song on repeat, Next would only start it again. */
    val hasNext get() = queue.next(auto = false).let { it != null && it != queue.now } || film != null
    val hasPrevious get() = queue.previous() != null || at > 0

    // What follows a video of YouTube's

    /** The videos that stood below the one he picked, that one first. */
    var films by mutableStateOf<List<Film>>(emptyList())
        private set
    /** Which of them this is. */
    var at by mutableStateOf(0)
        private set
    /** Called with each video of YouTube's as it starts, also with the screen off. */
    var onWatch: (String) -> Unit = {}
    /** What YouTube would play after a video. */
    var suggest: (String) -> String? = { null }
    private val film get() = films.getOrNull(at + 1) ?: now?.link?.takeIf { films.isNotEmpty() }?.let(suggest)?.takeIf { link -> films.none { it.link == link } }?.let { Film(it) }

    /** The next video plays by itself. */
    var goesOn by mutableStateOf(settings.getBoolean("goesOn", true))
        private set
    fun goOn(on: Boolean) { goesOn = on; settings.edit { putBoolean("goesOn", on) } }

    /** Between two of them it asks, when nobody has touched it for long. */
    var minds by mutableStateOf(settings.getBoolean("minds", true))
        private set
    fun mind(on: Boolean) { minds = on; settings.edit { putBoolean("minds", on) } }

    /** Nobody touched it for hours, so it waits for a word. */
    var asks by mutableStateOf(false)
        private set
    private var goOn: () -> Unit = {}
    internal var touchedAt = SystemClock.elapsedRealtime()
    fun touch() { touchedAt = SystemClock.elapsedRealtime() }

    /** Plays one of the row. What he did not pick himself does not open the player. */
    fun see(new: Int, opens: Boolean = false) {
        films.getOrNull(new)?.let { at = new; watch(it, opens) }
    }

    // How he likes it: apart for his own library and for YouTube, where a video that repeats is not what he wants after a song that does

    private val isYouTube get() = films.isNotEmpty()
    private fun habit(name: String) = if (isYouTube) "$name YouTube" else name

    private fun takeHabits() {
        queue = queue.copy(repeat = Repeat.valueOf(settings.getString(habit("repeat"), null) ?: "Off"))
        speed = settings.getFloat(habit("speed"), 1f)
    }

    /** Seconds that the two round buttons jump. */
    var back by mutableStateOf(settings.getInt("back", 15))
        private set
    var ahead by mutableStateOf(settings.getInt("ahead", 15))
        private set
    fun jumpBack(seconds: Int) { back = seconds; settings.edit { putInt("back", seconds) }; onChange() }
    fun jumpAhead(seconds: Int) { ahead = seconds; settings.edit { putInt("ahead", seconds) }; onChange() }
    fun skipBack() = skip(-back * 1000L)
    fun skipAhead() = skip(ahead * 1000L)

    /** The phone's own line of clock, battery and signs stays away. */
    var hidesClock by mutableStateOf(settings.getBoolean("hidesClock", true))
        private set
    fun hideClock(on: Boolean) { hidesClock = on; settings.edit { putBoolean("hidesClock", on) } }

    // Starting something

    /** Plays one item; the rest of what he is looking at follows it. */
    fun play(item: Item, among: List<Item>) {
        films = emptyList()
        at = 0
        queue = queue.play(item.id, among.filter { it.uri != null }.map { it.id })
        start(item)
    }

    fun playAll(items: List<Item>, shuffled: Boolean = false) {
        val playable = items.filter { it.uri != null }
        val first = (if (shuffled) playable.randomOrNull() else playable.firstOrNull()) ?: return
        shuffle(shuffled)
        play(first, playable)
    }

    /** These follow what plays now. With nothing playing they start. */
    fun playNext(items: List<Item>) {
        val playable = items.filter { it.uri != null }
        if (now == null) return playAll(playable)
        queue = queue.next(playable.map { it.id })
        keepPlace()
        onChange()
        store.say(if (playable.size == 1) tr("Plays next") else tr("{} play next", playable.size))
    }

    fun playQueued(id: String, fromStart: Boolean = false, opens: Boolean = true) {
        val item = store.item(id) ?: return
        queue = queue.move(id)
        start(item, fromStart, opens)
    }

    /** What he picks or goes back to goes on where he left it. A song that only comes next in the row starts at its start. */
    private fun start(item: Item, fromStart: Boolean = false, opens: Boolean = true) {
        val uri = item.uri ?: return
        if (!store.has(uri)) return store.say(tr("“{}” is no longer where it was.", item.title ?: tr("That file")))
        begin(Now(item.id, item.link, uri, item.title.orEmpty(), item.channel, item.kind))
        length = (item.seconds ?: 0) * 1000L
        ads = item.ads.orEmpty()
        scope.launch {
            val found = store.findAds(item)
            if (now?.id == item.id) ads = found
        }
        scope.launch {
            val kept = store.words(item) ?: return@launch
            if (now?.id != item.id) return@launch
            captions = listOf(kept.caption)
            showWanted()
        }
        if (item.kind == Format.Kind.Video && opens) isOpen = true
        open(Uri.parse(uri), if (fromStart && length in 1..LONG) 0 else item.position)
    }

    /** A file another app handed over for this moment. */
    fun playLent(uri: Uri) {
        scope.launch {
            val found = store.lent(uri) ?: return@launch store.say(tr("No song or video there."))
            queue = queue.clear()
            films = emptyList()
            begin(Now(null, null, uri.toString(), found.title, found.artist, found.kind))
            isOpen = true
            open(uri, 0)
        }
    }

    /** Watches a YouTube video without saving it. The saved file is used when there is one. */
    fun watch(link: String, title: String?, after: List<Film> = emptyList()) {
        films = listOf(Film(link, title.orEmpty())) + after
        at = 0
        watch(films[0], opens = true)
    }

    private fun watch(film: Film, opens: Boolean) {
        val (link, title) = film
        if (opens) isOpen = true
        store.items.firstOrNull { it.link == link && it.kind == Format.Kind.Video && it.uri != null }?.let {
            queue = queue.play(it.id, listOf(it.id))
            return start(it, opens = opens)
        }
        if (link == now?.link && failure == null && now?.id == null && isLoaded) return
        queue = queue.clear()
        begin(Now(null, link, null, title, null, Format.Kind.Video))
        onWatch(link)
        isWaiting = true
        // His place from the start, so it is not lost when YouTube refuses or there is no connection.
        time = settings.getLong(place(link), 0)
        scope.launch { store.shared.ads.find(link)?.let { if (now?.link == link) ads = it } }
        scope.launch {
            val name = Titles.fetch(link) ?: return@launch
            if (now?.link == link) { now = now?.copy(title = name.title, channel = name.channel, maker = name.maker); onChange() }
        }
        asking = scope.launch {
            try {
                val stream = store.engine.stream(link)
                // The title of a live one comes with today's date in it.
                now = now?.let { it.copy(title = it.title.ifEmpty { stream.title }, channel = it.channel ?: stream.channel) }
                isLive = stream.isLive
                length = (stream.seconds ?: 0) * 1000L
                qualities = stream.qualities
                captions = stream.captions
                scope.launch { showWanted() }
                open(Uri.parse(stream.address), if (stream.isLive) 0 else time)
                delay(10_000)
                this@Player.film?.let { next -> if (goesOn && store.items.none { it.link == next.link && it.uri != null }) store.engine.ahead(next.link) }
            } catch (wrong: DownloadFailure) {
                if (wrong.isForPage && isOpen && isSeen) watchOnYouTube() else refuse(wrong.message)
            }
        }
    }

    private fun begin(new: Now) {
        keepPlace()
        takeHabits()
        asks = false
        asking?.cancel()
        backend?.close()
        now = new
        time = 0
        length = 0
        isLive = false
        failure = null
        isPlaying = false
        choices = emptyList()
        ads = emptyList()
        captions = emptyList()
        words = null
        qualities = emptyList()
        height = null
        opened = null
        PlaybackService.start(context)
    }

    private fun open(uri: Uri, at: Long, with: Backend = phone, subtitles: Uri? = null) {
        if (backend !== with) { backend?.close(); backend = with }
        time = at
        stopped = 0
        isWaiting = true
        with.volume(1f)
        with.quality(if (qualities.isEmpty()) null else quality)
        with.open(uri, at, speed, subtitles)
        opened = uri
        onChange()
    }

    private var opened by mutableStateOf<Uri?>(null)
    /** The address of the video is being asked for. */
    val isAsking get() = opened == null && isWaiting

    /** Not so for what was on when the app closed, until he plays it. */
    private val isLoaded get() = opened != null || isWaiting || failure != null

    /** Shows the player. What was left from last time goes on at once. */
    fun show() {
        isOpen = true
        if (!isLoaded) play()
    }

    private fun listen(engine: Backend) {
        engine.report = { if (engine === backend && now != null) heard(it) }
    }

    private fun heard(report: Report) {
        when (report) {
            is Report.Time -> {
                val last = time
                time = report.at
                if (!isLive) ads.landing(last / 1000.0, time / 1000.0, length / 1000.0)?.let {
                    seek((it * 1000).toLong())
                    store.say(tr("Ad skipped"))
                }
                if (System.currentTimeMillis() - kept > 5_000) keepPlace()
                return
            }
            is Report.Length -> if (report.of > 0 && abs(report.of - length) > 50) {
                length = report.of
                now?.id?.let { store.learned((report.of / 1000f).roundToInt(), it) }
            }
            is Report.Playing -> isPlaying = report.on
            is Report.Waiting -> isWaiting = report.on
            Report.Choices -> learnChoices()
            is Report.Picture -> height = report.height
            Report.Ended -> finished()
            is Report.Refused -> {
                Log.w("Otium", "${now?.title}: ${report.why}")
                val uri = opened
                val link = now?.link
                if (backend === phone && uri != null && now?.uri != null) open(uri, time, vlc)
                // The answer was from before, perhaps from another connection.
                else if (now?.uri == null && link != null && store.engine.forget(link)) { val was = Film(link, now?.title.orEmpty()); keepPlace(); now = null; watch(was, isOpen) }
                else refuse(if (now?.uri != null) tr("This file does not play.") else tr("The video stopped. Check the connection."))
            }
        }
        onChange()
    }

    private fun refuse(text: String) {
        failure = text
        isWaiting = false
        isPlaying = false
        onChange()
    }

    private var stopped = 0L

    private fun finished() {
        time = 0
        keepPlace()
        // The end can be reported just after he, or the sleep timer, stopped it.
        if (System.currentTimeMillis() - stopped < 1000) return rest()
        if (sleep == Sleep.EndOfThis) { sleep = null; return rest() }
        if (queue.repeat == Repeat.One || (films.isEmpty() && queue.items.all { it == queue.now } && queue.repeat == Repeat.All)) {
            backend?.seek(0)
            backend?.play()
            return
        }
        val next = follower(auto = true) ?: return rest()
        val patience = if (now?.watched != null) PATIENCE else PATIENCE * 2
        if (!minds || SystemClock.elapsedRealtime() - touchedAt < patience) return next()
        rest()
        goOn = next
        asks = true
        onChange()
    }

    /** What comes after this: his own row first, then the videos below the one he picked, then what YouTube would play. */
    private fun follower(auto: Boolean): (() -> Unit)? {
        queue.next(auto)?.takeIf { films.isEmpty() || it != queue.now }?.let { id -> return { playQueued(id, fromStart = true, opens = !auto) } }
        val film = film.takeIf { goesOn || !auto } ?: return null
        return {
            if (at + 1 !in films.indices) films = films + film
            see(at + 1)
        }
    }

    /** At the end: quiet, at the start, ready to play again. */
    private fun rest() {
        backend?.pause()
        backend?.seek(0)
        isPlaying = false
    }

    // Buttons

    /** Playing, or about to. */
    val isOn get() = isPlaying || (isWaiting && failure == null)

    fun toggle() = if (isOn) pause() else play()

    fun play() {
        val was = now ?: return
        if (asks) { asks = false; touch(); return goOn() }
        if (!isLoaded && was.id != null) {
            keepPlace()
            return store.item(was.id)?.let { start(it) } ?: stop()
        }
        if (opened == null || (failure != null && was.uri == null)) {
            if (was.link != null && was.id == null) { keepPlace(); now = null; watch(Film(was.link, was.title), isOpen) }
            return
        }
        if (failure != null) return
        if (length > LONG && time > 3_000) seek(time - 2_000)
        PlaybackService.start(context)
        stopped = 0
        backend?.play()
    }

    fun pause() {
        if (opened == null) { asking?.cancel(); isWaiting = false; return onChange() }
        stopped = System.currentTimeMillis()
        backend?.pause()
        keepPlace()
    }

    fun seek(to: Long) {
        time = to.coerceIn(0, if (length > 0) length else Long.MAX_VALUE)
        backend?.seek(time)
        onChange()
    }

    fun skip(by: Long) = seek(time + by)

    fun next() { follower(auto = false)?.invoke() }

    /** As on every player: back to the start first, then to the one before. */
    fun previous() {
        val before = queue.previous()
        if (time > 3_000 || (before == null && at == 0)) seek(0) else before()
    }

    /** The lock screen knows two buttons here: this one never goes to the start. */
    fun before() { queue.previous()?.let { playQueued(it) } ?: see(at - 1) }

    fun playAt(new: Float) {
        speed = ((new * 20).roundToInt() / 20f).coerceIn(SPEEDS)
        settings.edit { putFloat(habit("speed"), speed) }
        backend?.speed(speed)
        onChange()
    }

    fun turnRepeat() {
        // YouTube has no list of his to start over.
        val turns = if (isYouTube) listOf(Repeat.Off, Repeat.One) else Repeat.entries
        queue = queue.copy(repeat = turns[(turns.indexOf(queue.repeat) + 1) % turns.size])
        settings.edit { putString(habit("repeat"), queue.repeat.name) }
        onChange()
    }

    fun shuffle(on: Boolean) {
        queue = queue.shuffle(on)
        settings.edit { putBoolean("shuffle", on) }
        onChange()
    }

    fun choose(id: String?, kind: Choice.Kind) {
        if (kind == Choice.Kind.Words) {
            val caption = captions.firstOrNull { it.id == id }
            settings.edit {
                putBoolean("captions", id != null)
                if (caption != null) putString("captionLanguage", caption.language.takeIf { caption != captions.first() })
            }
            backend?.choose(id.takeIf { caption == null }, kind)
            scope.launch { show(caption); learnChoices() }
        } else {
            backend?.choose(id, kind)
        }
        learnChoices()
    }

    /** As he left it on the last video: off, or on in the language that is spoken, or in another he chose. */
    private suspend fun showWanted() {
        if (settings.getBoolean("captions", false)) {
            val wanted = settings.getString("captionLanguage", null)
            show(captions.firstOrNull { it.language == wanted } ?: captions.firstOrNull())
        }
        learnChoices()
    }

    private suspend fun show(caption: Caption?) {
        if (caption == null) { words = null; return }
        val at = now
        val found = at?.id?.let(store::item)?.let { store.words(it) } ?: Words(caption, caption.cues())
        if (now?.link != at?.link) return
        if (found.cues.isEmpty()) store.say(tr("The captions did not arrive.")) else words = found
    }

    /** YouTube's captions are drawn by the app, the same with and without a connection. Those inside a file are drawn by the engine. */
    private fun learnChoices() {
        var found = backend?.choices().orEmpty()
        if (now?.uri == null) {
            if (found.any { it.kind == Choice.Kind.Words && it.isOn }) backend?.choose(null, Choice.Kind.Words)
            found = found.filter { it.kind != Choice.Kind.Words }
        }
        choices = captions.map { Choice(Choice.Kind.Words, it.id, it.label, it == words?.caption) } + found
    }

    fun ask(height: Int?) {
        quality = height
        settings.edit { putInt("quality", height ?: 0) }
        if (qualities.isNotEmpty()) backend?.quality(height)
    }

    fun addSubtitles(file: Uri) { opened?.let { open(it, time, vlc, file) } }

    /** Shows a video on YouTube's own page. */
    var onPage: (link: String, at: Long) -> Unit = { _, _ -> }
    /** Whether the app is on the screen. YouTube's page plays nothing behind another app. */
    var isSeen = false

    /** The way out when YouTube does not hand the video over: its own page, with its own player. */
    fun watchOnYouTube() {
        val link = now?.link ?: return
        val at = time
        stop()
        onPage(link, at)
    }

    /** Closes the player and forgets what was playing. */
    fun stop() {
        keepPlace()
        asking?.cancel()
        backend?.close()
        now = null
        isOpen = false
        isPlaying = false
        isWaiting = false
        queue = queue.clear()
        films = emptyList()
        asks = false
        sleepAt(null)
        settings.edit { remove("last") }
        onChange()
    }

    /** The app is swiped away while nothing plays: quiet, and ready to go on. */
    fun letGo() {
        if (now?.id == null && now?.link == null) return stop()
        keepPlace()
        asking?.cancel()
        backend?.close()
        opened = null
        failure = null
        isOpen = false
        isPlaying = false
        isWaiting = false
    }

    private fun bringBack() {
        val last = settings.getString("last", null)?.let { try { Shared.json.decodeFromString<Last>(it) } catch (_: SerializationException) { null } } ?: return
        if (last.now.id != null && store.item(last.now.id)?.uri == null) return
        now = last.now
        queue = last.queue.keep { store.item(it) != null }
        time = last.time
        length = last.length
        films = last.films
        at = last.at
        takeHabits()
    }

    private fun followStore() {
        val id = now?.id
        if (id != null && store.item(id) == null) return stop()
        queue = queue.keep { store.item(it) != null }
        id?.let(store::item)?.let { now = now?.copy(title = it.title.orEmpty()) }
        onChange()
    }

    // Sleep

    fun sleepAt(new: Sleep?) {
        sleeping?.cancel()
        sleep = new
        backend?.volume(1f)
        if (new !is Sleep.At) return
        sleeping = scope.launch {
            delay((new.time - System.currentTimeMillis() - FADE).coerceAtLeast(0))
            val step = (new.time - System.currentTimeMillis()).coerceIn(0, FADE) / 20
            for (part in 20 downTo 0) {
                backend?.volume(part / 20f)
                delay(step)
            }
            pause()
            sleep = null
            backend?.volume(1f)
        }
    }

    val sleepMinutes get() = (sleep as? Sleep.At)?.let { ceil((it.time - System.currentTimeMillis()) / 60_000.0).toInt().coerceAtLeast(1) } ?: 0

    // Places

    private fun place(link: String) = "place " + Links.videoId(link)

    /** Remembers what is on and where he is in it. The first and the last seconds count as the start. */
    fun keepPlace() {
        kept = System.currentTimeMillis()
        val now = now ?: return
        val place = if (!isLive && (length <= 0 || time > EDGE && time < length - EDGE)) time else 0
        // A file that another app lent is gone with that app.
        if (now.id != null || now.link != null) settings.edit { putString("last", Shared.json.encodeToString(Last(now, queue, place, length, films, at))) }
        if (now.id != null) store.keep(place, now.id)
        else if (now.link != null) settings.edit { if (place > 0) putLong(place(now.link), place) else remove(place(now.link)) }
    }

    init {
        // Until 2.10 there was one speed for both.
        if ("speed YouTube" !in settings) settings.edit { putFloat("speed YouTube", settings.getFloat("speed", 1f)) }
        takeHabits()
        bringBack()
    }

    companion object {
        /** Longer than this is no song: it goes on where he left it even when it only comes next. */
        private const val LONG = 600_000L
        private const val EDGE = 5_000L
        internal const val PATIENCE = 7_200_000L
        private const val FADE = 10_000L
        val SPEEDS = 0.5f..2.5f
        const val FARTHEST_SLEEP = 180
    }
}
