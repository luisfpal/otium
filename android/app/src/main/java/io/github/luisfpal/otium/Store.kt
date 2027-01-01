package io.github.luisfpal.otium

import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.edit
import kotlinx.serialization.SerializationException
import android.util.Log
import com.yausername.youtubedl_android.YoutubeDLException
import io.github.luisfpal.otium.Item.State
import java.io.File
import java.io.IOException
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** A playlist or channel being read for the save sheet. No result yet means that it is being read. */
data class Reading(val link: String, val title: String?, val result: Result? = null) {
    sealed interface Result {
        data object Found : Result
        data object Had : Result
        data class Failed(val why: String) : Result
    }
}

/** Everything the app knows and does. Lives as long as the process; touched only on the main thread. */
class Store(private val context: Context, private val scope: CoroutineScope) {
    val shared = Shared(context.assets::open)
    val engine = Engine(context, shared)
    private val shelf = Shelf(context)
    private val file = ListFile(File(context.filesDir, "items.json"), Item.serializer())
    private val listFile = ListFile(File(context.filesDir, "playlists.json"), Playlist.serializer())
    private val settings = context.getSharedPreferences("settings", Context.MODE_PRIVATE)
    private val jobs = mutableMapOf<String, Job>()
    /** The connection is gone. What waits goes on by itself: it is tried again after a while, and ever less often. */
    var isOffline by mutableStateOf(false)
        private set
    private var pause = FIRST_PAUSE

    var items by mutableStateOf(file.load().filter { it.state != State.Ready || it.isPicked }.map { if (it.state == State.Saving) it.copy(state = State.Waiting) else it })
        private set
    var playlists by mutableStateOf(listFile.load())
        private set
    /** Told when items leave or change their name, so the player follows. */
    var onChanged: () -> Unit = {}
    /** Reads a playlist where he is signed in, for those that only he can see. */
    var readSignedIn: suspend (String) -> Engine.VideoList? = { null }
    /** Playlists being chosen from; saving them makes the same playlists here. */
    private var gathered = emptyList<Pair<String, List<String>>>()
    val progress = mutableStateMapOf<String, Float>()
    /** The playlists he asked for, in the save sheet until it closes: being read, or with what came of them. */
    var readings by mutableStateOf(emptyList<Reading>())
        private set
    var notice by mutableStateOf<String?>(null)
        private set
    /** Takes back what the notice tells, while it is there. */
    var undo by mutableStateOf<(() -> Unit)?>(null)
        private set
    private var telling: Job? = null
    var kind by mutableStateOf(Format.Kind.valueOf(settings.getString("kind", null) ?: Format.Kind.Video.name))
        private set
    private var formatIds by mutableStateOf(
        mapOf(
            Format.Kind.Video to (settings.getString("video", null) ?: "video-1080"),
            Format.Kind.Audio to (settings.getString("audio", null) ?: "audio-m4a"),
        ),
    )

    val format get() = shared.format(formatIds.getValue(kind))
    /** Everything he has or that is on its way. */
    val library get() = items.filter { it.state != State.Ready }
    val ready get() = items.filter { it.state == State.Ready }
    /** What he ticked himself: the only videos with a tick in YouTube's pages. */
    val picked get() = ready.filter { it.isPicked }
    /** A playlist is being read, so what it holds is not known yet. */
    val isReading get() = readings.any { it.result == null }
    /** Something waits for him in the save sheet. */
    val isChoosing get() = ready.isNotEmpty() || readings.isNotEmpty()
    val unfinished get() = items.count { it.isUnfinished }

    init {
        scope.launch {
            if (System.currentTimeMillis() - settings.getLong("engineChecked", 0) > DAY) updateEngine()
        }
        scope.launch { fill() }
    }

    // Format

    fun choose(kind: Format.Kind) {
        this.kind = kind
        applyToReady()
    }

    fun choose(format: Format) {
        formatIds = formatIds + (format.kind to format.id)
        applyToReady()
    }

    fun choose(format: Format, id: String) = change(id) { it.copy(formatId = format.id, kind = format.kind) }

    private fun applyToReady() {
        settings.edit {
            putString("kind", kind.name)
            putString("video", formatIds[Format.Kind.Video])
            putString("audio", formatIds[Format.Kind.Audio])
        }
        put(items.map { if (it.state == State.Ready) it.copy(formatId = format.id, kind = format.kind) else it })
    }

    // Adding

    /** [isHis]: he asked for these videos. The app also offers a link he has just copied, which is not a choice of his. */
    fun add(text: String, title: String? = null, isHis: Boolean = true) {
        val links = Links.find(text)
        if (links.isEmpty()) return say(tr("That is not a YouTube video or playlist."))
        val (lists, videos) = links.partition(Links::isList)
        insert(videos.map { Item(it, format.id, isPicked = isHis) })
        lists.forEach { read(it, title) }
    }

    fun read(list: String, title: String? = null) {
        val name = title ?: readings.firstOrNull { it.link == list }?.title
        if (readings.any { it.link == list && it.result == null }) return
        readings = readings.filter { it.link != list } + Reading(list, name)
        scope.launch {
            var why: String? = null
            val found = try { engine.entries(list) } catch (failure: DownloadFailure) { why = failure.message; readSignedIn(list) }
            // He closed the sheet meanwhile, so nothing of it may stay chosen.
            if (readings.none { it.link == list }) return@launch
            val result = found?.let { take(it, name) } ?: Reading.Result.Failed(why.orEmpty())
            readings = readings.map { if (it.link == list) it.copy(result = result) else it }
        }
    }

    /** The sheet closed: only what he picked himself stays chosen. */
    fun endChoosing() {
        readings = emptyList()
        gathered = emptyList()
        val left = ready.filter { !it.isPicked }.map { it.id }.toSet()
        if (left.isNotEmpty()) remove(left)
    }

    /** Only what he does not have yet waits to be saved, so a playlist that grew can be taken again. */
    private fun take(list: Engine.VideoList, title: String?): Reading.Result {
        val fresh = mutableListOf<Item>()
        val ids = list.entries.map { entry ->
            items.firstOrNull { it.link == entry.link && (it.state == State.Ready || it.isUnfinished || (it.uri != null && it.kind == kind)) }?.id
                ?: Item(entry.link, format.id, entry.title, entry.channel, entry.seconds).also(fresh::add).id
        }
        if (ids.isEmpty()) return Reading.Result.Failed("Nothing to save there.")
        put(fresh + items)
        (list.title ?: title)?.let { gathered = gathered + (it to ids) }
        if (fresh.isNotEmpty() || ids.any { item(it)?.state == State.Ready }) return Reading.Result.Found
        keepGathered()
        return Reading.Result.Had
    }

    private fun keepGathered() {
        gathered.forEach { (name, all) ->
            val ids = all.filter { item(it) != null }
            val same = playlists.firstOrNull { it.name == name }
            if (ids.isNotEmpty()) { if (same != null) put(ids, same.id) else addPlaylist(name, ids) }
        }
        gathered = emptyList()
    }

    /** The button on a video in YouTube's page: in, or out again. */
    fun turn(link: String, title: String?) {
        ready.firstOrNull { it.link == link }?.let { return remove(setOf(it.id)) }
        insert(listOf(Item(link, format.id, title, isPicked = true)))
    }

    /** The same thing is not added twice, but one video can be saved both as picture and as sound. */
    private fun insert(new: List<Item>) {
        val open = items.filter { it.state == State.Ready || it.isUnfinished }.map { it.link to it.formatId }.toSet()
        val fresh = new.filter { it.link to it.formatId !in open }
        if (fresh.isEmpty() && new.any { one -> items.any { it.link == one.link && it.isUnfinished } }) say(tr("Already on its way."))
        put(fresh + items)
        fresh.filter { it.title == null }.forEach { item ->
            scope.launch {
                val title = Titles.fetch(item.link!!) ?: return@launch
                change(item.id) { if (it.isRenamed) it else it.copy(title = title.title, channel = title.channel) }
            }
        }
    }

    // Downloading

    fun downloadReady() {
        keepGathered()
        put(items.map { if (it.state == State.Ready) it.copy(state = State.Waiting) else it })
        fill()
    }

    fun download(id: String) {
        change(id) { it.copy(state = State.Waiting) }
        isOffline = false
        fill()
    }

    /** Saves one video now, in one format. */
    fun save(link: String, title: String?, channel: String?, format: Format) {
        items.firstOrNull { it.link == link && it.formatId == format.id && it.state != State.Ready }?.let {
            return if (it.state is State.Failed) download(it.id) else say(if (it.isUnfinished) tr("Already on its way.") else tr("You already have it."))
        }
        // It no longer waits among those he ticked.
        ready.filter { it.link == link }.map { it.id }.toSet().let { if (it.isNotEmpty()) remove(it) }
        put(listOf(Item(link, format.id, title, channel, kind = format.kind, state = State.Waiting)) + items)
        fill()
    }

    fun stop(id: String) = remove(setOf(id))

    /** Leaves the list. The file stays. */
    fun remove(ids: Set<String>) {
        ids.forEach { jobs[it]?.cancel() }
        put(items.filter { it.id !in ids })
        put(lists = playlists.map { it.copy(items = it.items - ids) })
        scope.launch(Dispatchers.IO) { ids.forEach { staging(it).deleteRecursively(); wordsFile(it).delete() } }
        onChanged()
    }

    fun delete(item: Item) = discard(setOf(item.id), withFiles = true)

    /** As [remove], but he can take it back for a moment. [withFiles] also deletes the files the app saved. */
    fun discard(ids: Set<String>, withFiles: Boolean) {
        val were = items
        val lists = playlists
        val gone = were.filter { it.id in ids }.ifEmpty { return }
        val files = if (withFiles) gone.filter(::isOurs).map { Uri.parse(it.uri) } else emptyList()
        files.forEach(shelf::delete)
        remove(ids)
        val done = if (gone.size == 1) tr(if (files.isEmpty()) "“{}” is out of the library" else "“{}” is deleted", gone[0].title ?: tr("That one"))
        else tr(if (files.isEmpty()) "{} items are out of the library" else "{} items are deleted", gone.size)
        if (files.isNotEmpty() && !shelf.canRestore) return say(done)
        say(done) {
            files.forEach(shelf::restore)
            val now = items.associateBy { it.id }
            val back = were.mapNotNull { old -> now[old.id] ?: old.takeIf { it.id in ids }?.let { if (it.state == State.Saving) it.copy(state = State.Waiting) else it } }
            put(items.filter { new -> were.none { it.id == new.id } } + back)
            put(lists = playlists.map { list ->
                val old = lists.firstOrNull { it.id == list.id }?.items ?: return@map list
                list.copy(items = old.filter { it in list.items || it in ids } + (list.items - old.toSet()))
            })
            fill()
        }
    }

    fun isOurs(item: Item) = item.uri?.let { shelf.isOurs(Uri.parse(it)) } == true

    private fun waitForConnection(id: String) {
        change(id) { it.copy(state = State.Waiting) }
        if (isOffline) return
        isOffline = true
        scope.launch {
            delay(pause)
            pause = minOf(pause * 2, LAST_PAUSE)
            isOffline = false
            fill()
        }
    }

    private fun fill() {
        if (!isOffline) for (item in items) {
            if (jobs.size >= AT_ONCE) break
            if (item.state != State.Waiting || item.id in jobs) continue
            change(item.id) { it.copy(state = State.Saving) }
            jobs[item.id] = scope.launch { run(item) }
        }
        if (unfinished > 0) DownloadService.start(context)
    }

    private suspend fun run(item: Item) {
        try {
            val uri = save(item)
            change(item.id) { it.copy(state = State.Saved(uri.first.toString(), uri.second)) }
            pause = FIRST_PAUSE
            scope.launch { findAds(item); words(item) }
        } catch (cancelled: CancellationException) {
            throw cancelled
        } catch (failure: DownloadFailure) {
            if (failure.message == "No connection.") return waitForConnection(item.id)
            change(item.id) { it.copy(state = State.Failed(failure.message)) }
            if (failure.engineMayBeOld) retryWithNewerEngine(item.id)
        } catch (failure: Exception) {
            // The phone may refuse the file in ways of its own. Whatever it was, he sees it on the item and can try again.
            Log.w("Otium", "Not saved: ${item.link}", failure)
            change(item.id) { it.copy(state = State.Failed(if (failure is IOException) failure.message ?: "The file could not be written." else "The file could not be written.")) }
        } finally {
            jobs.remove(item.id)
            progress.remove(item.id)
            fill()
        }
    }

    private suspend fun save(item: Item): Pair<Uri, Long> {
        val format = shared.format(item.formatId)
        val steps = ProgressLine(format.kind)
        val finished = engine.download(item.link!!, format, File(staging(item.id), format.id)) { line ->
            scope.launch { show(line, item.id, steps) }
        }
        return withContext(Dispatchers.IO) {
            val bytes = finished.length()
            val uri = shelf.add(finished, items.firstOrNull { it.id == item.id }?.title ?: finished.nameWithoutExtension, format.kind)
            staging(item.id).deleteRecursively()
            uri to bytes
        }
    }

    private fun show(line: OutputLine, id: String, steps: ProgressLine) {
        when (line) {
            is OutputLine.Info -> change(id) { it.copy(title = if (it.isRenamed) it.title else line.title, channel = line.channel ?: it.channel, seconds = line.seconds ?: it.seconds) }
            is OutputLine.Step -> if (id in jobs) progress[id] = steps.update(line)
            is OutputLine.Finished -> Unit
        }
    }

    // Engine

    /** YouTube changes and an old engine stops working. */
    private fun retryWithNewerEngine(id: String) {
        scope.launch { if (updateEngine()) download(id) }
    }

    private suspend fun updateEngine(): Boolean = try {
        engine.update().also { settings.edit { putLong("engineChecked", System.currentTimeMillis()) } }
    } catch (_: DownloadFailure) {
        false // It could not even be unpacked.
    } catch (_: YoutubeDLException) {
        false // Offline, or GitHub is down: the engine in place stays.
    }

    // Files

    /** Songs and videos already on the phone, played from where they are. */
    fun add(files: List<Uri>, then: (List<Item>) -> Unit = {}) {
        scope.launch {
            val found = withContext(Dispatchers.IO) {
                files.mapNotNull { uri ->
                    val same = items.firstOrNull { it.uri == uri.toString() }
                    if (same != null) return@mapNotNull same
                    try {
                        context.contentResolver.takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION)
                    } catch (_: SecurityException) {
                        return@mapNotNull null // Lent only for now.
                    }
                    shelf.look(uri)?.let { Item(null, "", it.title, it.artist, it.seconds, State.Saved(uri.toString(), 0), kind = it.kind) }
                }
            }
            if (found.isEmpty()) return@launch say(tr("No song or video there."))
            put(found.filter { new -> items.none { it.id == new.id } } + items)
            then(found)
        }
    }

    /** The ads inside a saved video as they are known today, or as they were when it was last online. */
    suspend fun findAds(item: Item): List<Ad> {
        val found = item.link?.let { shared.ads.find(it) } ?: return item.ads.orEmpty()
        if (item(item.id)?.ads != found) change(item.id) { it.copy(ads = found) }
        return found
    }

    /** What is said in a saved video. Kept beside the list, so it is there without a connection too. */
    suspend fun words(item: Item): Words? {
        val link = item.link?.takeIf { item.kind == Format.Kind.Video } ?: return null
        val place = wordsFile(item.id)
        var old: Words? = null
        if (place.exists()) try {
            old = withContext(Dispatchers.IO) { Shared.json.decodeFromString<Words?>(place.readText()) }
            if (old == null || old.isReal || !old.caption.isAutomatic) return old
        } catch (_: SerializationException) {
            // It was cut short as it was written: asked for again.
        }
        val stream = try { engine.stream(link) } catch (_: DownloadFailure) { return old }
        val words = stream.captions.firstOrNull()?.let { caption -> Words(caption, caption.cues().ifEmpty { return old }, isReal = true) }
        if (item(item.id) == null) return null
        withContext(Dispatchers.IO) {
            place.parentFile?.mkdirs()
            val part = File("$place.new").apply { writeText(Shared.json.encodeToString(words)) }
            part.renameTo(place)
        }
        return words
    }

    private fun wordsFile(id: String) = File(context.filesDir, "captions/$id.json")

    /** A file another app lent for this moment: it plays, and is not kept. */
    suspend fun lent(uri: Uri) = withContext(Dispatchers.IO) { shelf.look(uri) }

    fun has(uri: String) = try { shelf.has(Uri.parse(uri)) } catch (_: SecurityException) { false }

    fun share(item: Item) {
        val uri = item.uri ?: return
        if (!has(uri)) return say(tr("That file is no longer on this phone."))
        context.startActivity(shelf.share(Uri.parse(uri)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }

    fun share(link: String) = context.startActivity(shelf.share(link).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))

    fun rename(id: String, title: String) {
        val clean = title.trim().ifEmpty { return }
        val item = item(id) ?: return
        change(id) { it.copy(title = clean, isRenamed = true) }
        onChanged()
        scope.launch {
            try {
                withContext(Dispatchers.IO) { item.uri?.let { shelf.rename(Uri.parse(it), clean) } }
            } catch (_: SecurityException) {
                // The file belongs to another app since a reinstall: the list keeps the new name.
            }
        }
    }

    fun item(id: String) = items.firstOrNull { it.id == id }

    fun learned(seconds: Int, id: String) { if (item(id)?.seconds != seconds) change(id) { it.copy(seconds = seconds) } }

    fun keep(position: Long, id: String) { if (item(id)?.position.let { it != null && it != position }) change(id) { it.copy(position = position) } }

    // Playlists

    fun items(list: Playlist) = list.items.mapNotNull(::item)

    fun addPlaylist(name: String, ids: List<String> = emptyList()): Playlist {
        val clean = name.trim().ifEmpty { tr("Playlist") }
        val list = Playlist(Names.free(clean) { wanted -> playlists.any { it.name == wanted } }, ids)
        put(lists = playlists + list)
        return list
    }

    fun put(ids: List<String>, into: String) = changeList(into) { it.copy(items = (it.items + ids).distinct()) }

    fun take(id: String, from: String) = changeList(from) { it.copy(items = it.items - id) }

    fun move(id: String, list: String, by: Int) = changeList(list) {
        val at = it.items.indexOf(id)
        val to = at + by
        if (at < 0 || to !in it.items.indices) it else it.copy(items = it.items.toMutableList().apply { add(to, removeAt(at)) })
    }

    fun renamePlaylist(id: String, name: String) {
        val clean = name.trim().ifEmpty { return }
        changeList(id) { list -> list.copy(name = Names.free(clean) { wanted -> playlists.any { it.name == wanted && it.id != id } }) }
    }

    fun removePlaylist(id: String) = playlists.firstOrNull { it.id == id }?.let { gone ->
        val at = playlists.indexOf(gone)
        put(lists = playlists - gone)
        say(tr("“{}” is deleted. What was in it stays in your library.", gone.name)) { put(lists = playlists.toMutableList().apply { add(at.coerceAtMost(size), gone) }) }
    }

    private fun changeList(id: String, edit: (Playlist) -> Playlist) = put(lists = playlists.map { if (it.id == id) edit(it) else it })

    @JvmName("putLists")
    private fun put(lists: List<Playlist>) {
        playlists = lists
        listFile.save(lists)
    }

    private fun staging(id: String) = File(context.filesDir, "partial/$id")

    private fun change(id: String, edit: (Item) -> Item) = put(items.map { if (it.id == id) edit(it) else it })

    private fun put(new: List<Item>) {
        items = new
        file.save(new)
    }

    fun say(text: String, undo: (() -> Unit)? = null) {
        telling?.cancel()
        notice = text
        this.undo = undo?.let { back -> { hush(); back() } }
        telling = scope.launch {
            delay(if (undo == null) 4_000 else 7_000)
            hush()
        }
    }

    private fun hush() {
        telling?.cancel()
        notice = null
        undo = null
    }

    private companion object {
        const val AT_ONCE = 3
        const val FIRST_PAUSE = 10_000L
        const val LAST_PAUSE = 120_000L
        const val DAY = 86_400_000L
    }
}
