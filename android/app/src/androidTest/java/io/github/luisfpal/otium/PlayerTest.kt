package io.github.luisfpal.otium

import android.content.ContentValues
import android.content.Intent
import android.net.Uri
import android.provider.MediaStore
import android.util.Log
import androidx.media3.common.Player as Media3Player
import androidx.media3.session.MediaController
import androidx.media3.session.SessionToken
import android.content.ComponentName
import androidx.lifecycle.Lifecycle
import androidx.test.core.app.ActivityScenario
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import java.io.File
import java.util.concurrent.TimeUnit
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

/** The real player on real files. */
@RunWith(AndroidJUnit4::class)
class PlayerTest {
    private val context = InstrumentationRegistry.getInstrumentation().targetContext
    private val media = InstrumentationRegistry.getInstrumentation().context.assets
    private val app = context.applicationContext as OtiumApp
    private val store get() = app.store
    private val player get() = app.player
    private val made = mutableListOf<Uri>()

    @Before fun freshPhone() {
        listOf("items.json", "playlists.json").forEach { File(context.filesDir, it).delete() }
        context.getSharedPreferences("player", 0).edit().clear().commit()
        onMain(app::start)
    }

    @After fun cleanUp() {
        onMain { player.stop(); store.items.forEach(store::delete) }
        made.forEach { context.contentResolver.delete(it, null, null) }
    }

    @Test fun playsEveryKindOfFile() {
        val wrong = media.list("")!!.filter { it.startsWith("a.") && it != "a.srt" }.mapNotNull { name ->
            val uri = put(name)
            onMain { player.playLent(uri) }
            val began = until(15) { player.isPlaying && player.time > 700 || player.failure != null }
            val seen = get { "$name: time ${player.time} of ${player.length}, ${player.backend?.javaClass?.simpleName}, ${player.failure}" }
            Log.i("OtiumTest", seen)
            val long = get { player.length in 5_800..6_300 }
            onMain { player.seek(4_000) }
            val jumped = until(5) { player.time in 4_100..5_900 }
            onMain { player.pause() }
            val paused = until(5) { !player.isPlaying }
            if (began && long && jumped && paused) null else "$seen began $began length $long jumped $jumped paused $paused"
        }
        assertEquals(emptyList<String>(), wrong)
    }

    /** Asks YouTube for real, so only when told to: `-e live 1`. Says in the log where the time goes. */
    @Test fun aYouTubeVideoStartsFast() {
        org.junit.Assume.assumeTrue(InstrumentationRegistry.getArguments().getString("live") != null)
        Thread.sleep(4_000) // As when he has looked for a video: the engine is awake.
        for (id in listOf("aqz-KE-bpKQ", "aircAruvnKk", "eRsGyueVLvQ")) {
            val from = System.currentTimeMillis()
            fun since() = System.currentTimeMillis() - from
            onMain { player.watch("https://www.youtube.com/watch?v=$id", "") }
            until(40) { !player.isAsking || player.failure != null }
            val answered = since()
            until(40) { player.isPlaying && !player.isWaiting && player.time > 0 || player.failure != null }
            Log.i("OtiumTest", "START $id answered $answered ms, on at ${since()} ms, ${get { "${player.height} ${player.failure}" }}")
            onMain { player.stop() }
            Thread.sleep(3_000)
        }
    }

    /** A picture from inside the file is of another kind than one from the web: both must show. */
    @Test fun showsThePictureInsideHisOwnFile() {
        val uri = put("a.mp4")
        ActivityScenario.launch(MainActivity::class.java).use {
            onMain { player.playLent(uri) }
            assertTrue(until(10) { player.isPlaying && player.isOpen })
            onMain { player.isOpen = false }
            Thread.sleep(1_500)
            assertEquals(Lifecycle.State.RESUMED, it.state)
        }
    }

    @Test fun readsWhoMadeASong() {
        val uri = put("a.mp3")
        onMain { player.playLent(uri) }
        assertTrue(until(10) { player.now?.channel == "Test Artist" })
    }

    @Test fun oneAfterAnotherThenRepeats() {
        val items = songs(3)
        onMain { player.play(items[0], items) }
        assertTrue(until(12) { player.now?.id == items[1].id && player.time > 300 })
        onMain { player.seek(5_500) }
        assertTrue(until(8) { player.now?.id == items[2].id && player.time > 300 })
        onMain { repeat(2) { player.turnRepeat() }; player.seek(5_500) }
        assertEquals(Repeat.One, get { player.queue.repeat })
        assertTrue(until(8) { player.time in 300..4_000 })
        assertEquals(items[2].id, get { player.now?.id })
    }

    @Test fun repeatsWithTheOtherEngineToo() {
        val uri = put("a.wma")
        onMain { repeat(2) { player.turnRepeat() }; player.playLent(uri) }
        assertTrue(until(10) { player.isPlaying && player.time > 500 })
        onMain { player.seek(5_300) }
        assertTrue(until(8) { player.time in 300..4_000 })
    }

    @Test fun sleepsAtTheEndAndByTheClock() {
        val items = songs(2)
        onMain { player.play(items[0], items); player.sleepAt(Sleep.EndOfThis) }
        assertTrue(until(5) { player.time > 500 })
        onMain { player.seek(5_300) }
        assertTrue(until(6) { !player.isPlaying })
        assertEquals(items[0].id, get { player.now?.id })
        onMain { player.play(items[0], items); player.sleepAt(Sleep.At(System.currentTimeMillis() + 2_000)) }
        assertTrue(until(6) { !player.isPlaying && player.sleep == null })
    }

    @Test fun renamingWhilePlayingKeepsPlayingAndSameNamesLiveTogether() {
        val items = songs(3)
        onMain { player.play(items[0], items); store.rename(items[0].id, "AC/DC: live?"); store.rename(items[1].id, "AC/DC: live?") }
        assertTrue(until(5) { player.now?.title == "AC/DC: live?" })
        assertTrue(until(5) { player.time > 1_500 && player.isPlaying })
        val shelf = Shelf(context)
        assertTrue(until(5) { shelf.name(Uri.parse(store.item(items[1].id)!!.uri)) == "AC-DC- live 2.mp3" })
        assertEquals("AC-DC- live.mp3", shelf.name(Uri.parse(items[0].uri)))
        onMain { store.delete(store.item(items[0].id)!!) }
        assertNull(get { player.now })
        assertTrue(!store.has(items[0].uri!!))
    }

    @Test fun aFileDeletedElsewhereIsNoTrouble() {
        val items = songs(2)
        context.contentResolver.delete(Uri.parse(items[0].uri), null, null)
        onMain { player.play(items[0], items) }
        assertNull(get { player.now })
        assertTrue(store.notice!!.contains("no longer"))
        onMain { store.delete(items[0]) }
        assertEquals(1, store.items.size)
    }

    @Test fun playlistsSurviveClosingTheApp() {
        val items = songs(3)
        onMain {
            val list = store.addPlaylist("Night", items.map { it.id })
            store.addPlaylist("Night")
            store.move(items[2].id, list.id, -1)
            store.remove(setOf(items[0].id))
            app.start()
        }
        assertEquals(listOf("Night", "Night 2"), store.playlists.map { it.name })
        assertEquals(listOf(items[2].id, items[1].id), store.playlists[0].items)
    }

    @Test fun deletingCanBeTakenBack() {
        val items = songs(3)
        val list = get { store.addPlaylist("Night", items.map { it.id }) }
        onMain { store.discard(setOf(items[1].id), withFiles = true) }
        assertTrue(get { store.items.size == 2 && !store.has(items[1].uri!!) && store.playlists[0].items.size == 2 })
        onMain { store.undo!!() }
        assertTrue(get { store.items.map { it.id } == items.map { it.id } && store.has(items[1].uri!!) && store.playlists[0].items == items.map { it.id } && store.notice == null })
        onMain { store.removePlaylist(list.id); store.undo!!() }
        assertEquals(listOf("Night"), get { store.playlists.map { it.name } })
    }

    @Test fun whatHeSendsToPlayNextIsNext() {
        val items = songs(3)
        onMain { player.play(items[0], items); player.playNext(listOf(items[2])) }
        assertTrue(until(12) { player.now?.id == items[2].id && player.isPlaying })
    }

    /** He closes Otium in the middle of a song, and opens it again. */
    @Test fun whatPlayedIsThereAgainAtTheSameSecond() {
        val items = songs(2, minute())
        onMain { player.play(items[0], items) }
        assertTrue(until(8) { player.isPlaying && player.length > 50_000 })
        onMain { player.seek(30_000) }
        assertTrue(until(5) { player.time > 30_300 })
        onMain { player.pause(); player.letGo(); app.start() }
        assertEquals(items[0].id, get { player.now?.id })
        assertTrue(get { !player.isOn && player.time in 30_000..33_000 && player.hasNext })
        onMain { player.show() }
        assertTrue(until(8) { player.isPlaying && player.time in 30_300..36_000 })
        // Skipped, it keeps his place, and the next one starts at its start.
        onMain { player.next() }
        assertTrue(until(8) { player.now?.id == items[1].id && player.isPlaying && player.time < 5_000 })
        assertTrue(get { store.item(items[0].id)!!.position } > 29_000)
        // Closed by himself, it does not come back.
        onMain { player.stop(); app.start() }
        assertNull(get { player.now })
    }

    /** Only what he ticks himself is chosen: what a playlist left behind is gone, also from lists written by an older version. */
    @Test fun nothingIsChosenButWhatHeTicked() {
        fun one(id: String, isPicked: Boolean) = Item("https://www.youtube.com/watch?v=$id", "video-1080", id, isPicked = isPicked)
        File(context.filesDir, "items.json").writeText(Shared.json.encodeToString(List(152) { one("list%07d".format(it), false) } + one("hishishishi", true)))
        onMain { app.start() }
        assertEquals(listOf("hishishishi"), get { store.ready.map { it.title } })
        onMain { store.turn("https://www.youtube.com/watch?v=bbbbbbbbbbb", "b"); store.add("https://youtu.be/ccccccccccc", isHis = false) }
        assertEquals(3, get { store.ready.size })
        assertEquals(2, get { store.picked.size })
        onMain { store.endChoosing() }
        assertEquals(listOf("b", "hishishishi"), get { store.ready.map { it.title } })
        onMain { store.turn("https://www.youtube.com/watch?v=bbbbbbbbbbb", "b"); store.turn("https://www.youtube.com/watch?v=hishishishi", null) }
        assertTrue(get { store.items.isEmpty() })
    }

    /** He ticked it in the page, then opened it and saved it from there. */
    @Test fun whatHeTickedCanAlsoBeSavedFromThePlayer() {
        val link = "https://www.youtube.com/watch?v=aaaaaaaaaaa"
        onMain { store.turn(link, "a"); store.save(link, "a", null, store.format) }
        assertTrue(get { "${store.notice} ${store.items}" }, get { store.ready.isEmpty() && store.items.size == 1 && store.notice != "You already have it." })
        onMain { store.remove(store.items.map { it.id }.toSet()) }
        File(context.filesDir, "items.json").writeText(Shared.json.encodeToString(listOf(Item(link, store.format.id, state = Item.State.Failed("No connection.")))))
        onMain { app.start(); store.save(link, "a", null, store.format) }
        assertEquals("A second try is the same one again", 1, get { store.items.size })
        onMain { store.remove(store.items.map { it.id }.toSet()) }
    }

    /** He opens the app with downloads left over from yesterday and no connection: they go on, and wait. */
    @Test fun whatWasOnItsWayGoesOn() {
        File(context.filesDir, "items.json").writeText(Shared.json.encodeToString((1..4).map { Item("http://127.0.0.1:9/$it.mp4", "video-1080", state = if (it == 1) Item.State.Saving else Item.State.Waiting) }))
        onMain(app::start)
        assertTrue(until(20) { store.isOffline })
        assertTrue(get { "${store.items}" }, until(20) { store.items.all { it.state == Item.State.Waiting } })
        onMain { store.remove(store.items.map { it.id }.toSet()) }
    }

    /** The phone can cut anything short. What it broke is put aside, and the app opens and plays. */
    @Test fun brokenFilesAreNoTrouble() {
        val item = Item("https://www.youtube.com/watch?v=aaaaaaaaaaa", "video-1080", "a", kind = Format.Kind.Video)
        val words = File(context.filesDir, "captions/${item.id}.json").apply { parentFile?.mkdirs(); writeText("""{"caption":{"langu""") }
        assertNull(runBlocking(Dispatchers.Main) { withTimeoutOrNull(20_000) { store.words(item) } })
        words.delete()
        listOf("items.json", "playlists.json").forEach { File(context.filesDir, it).writeText("""[{"link":"https""") }
        onMain { app.start() }
        assertTrue(get { store.items.isEmpty() && store.playlists.isEmpty() })
    }

    /** The thumb he taps before YouTube has answered counts, and the answer does not take it back. */
    @Test fun aLikeTappedEarlyStays() {
        val page = app.youTube
        onMain { page.signedInForTests(); page.lookAt("https://www.youtube.com/watch?v=aaaaaaaaaaa"); page.rate("LIKE") }
        assertEquals("LIKE", get { page.like })
        onMain { page.hearForTests("""{"about":{"id":"aaaaaaaaaaa","like":"INDIFFERENT"}}""") }
        assertEquals("LIKE", get { page.like })
        onMain { page.hearForTests("""{"about":{"id":"aaaaaaaaaaa","like":"INDIFFERENT"}}""") }
        assertEquals("The answer comes twice", "LIKE", get { page.like })
        onMain { page.rate("LIKE") }
        assertEquals("INDIFFERENT", get { page.like })
        // The first of his playlists is the one of the liked videos.
        onMain { page.mark("https://www.youtube.com/watch?v=aaaaaaaaaaa", "a"); page.hearForTests("""{"marks":{"id":"aaaaaaaaaaa","lists":[{"id":"LL","title":"Liked videos","on":false}]}}"""); page.put(page.marking!!.lists!![0]) }
        assertEquals("LIKE", get { page.like })
        onMain { page.closeMarks(); page.lookAt(null) }
    }

    /** What the share button of a browser does. */
    @Test fun aSharedLinkNeverAsksForALink() {
        val link = "https://www.youtube.com/watch?v=aaaaaaaaaaa"
        fun share(text: CharSequence, then: () -> Boolean) {
            context.startActivity(Intent(context, MainActivity::class.java).setAction(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, text).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
            assertTrue("$text: ${get { "${app.isAdding} ${store.notice} ${store.items}" }}", until(5, then))
        }
        share(android.text.SpannableString("https://m.youtube.com/watch?v=aaaaaaaaaaa&pp=ygUE")) { app.isAdding && store.ready.singleOrNull()?.link == link }
        File(context.filesDir, "items.json").writeText(Shared.json.encodeToString(listOf(Item(link, "video-1080", state = Item.State.Saving))))
        onMain { app.isAdding = false; app.start() }
        share(link) { !app.isAdding && store.notice == "Already on its way." }
        share("https://m.youtube.com/") { !app.isAdding && store.notice?.contains("not a YouTube video") == true }
        onMain { store.remove(store.items.map { it.id }.toSet()) }
    }

    @Test fun theLockScreenHasTheButtons() {
        val items = songs(2)
        onMain { player.play(items[0], items) }
        assertTrue(until(5) { player.isPlaying })
        val controller = MediaController.Builder(context, SessionToken(context, ComponentName(context, PlaybackService::class.java))).setApplicationLooper(android.os.Looper.getMainLooper()).buildAsync().get(10, TimeUnit.SECONDS)
        assertTrue(until(5) { controller.isPlaying && controller.mediaMetadata.title == items[0].title })
        onMain { controller.pause() }
        assertTrue(until(5) { !player.isPlaying })
        onMain { controller.play() }
        assertTrue(until(5) { player.isPlaying })
        onMain { controller.seekToNext() }
        assertTrue(until(5) { player.now?.id == items[1].id && controller.mediaMetadata.title == items[1].title })
        assertTrue(get { !controller.isCommandAvailable(Media3Player.COMMAND_SET_VOLUME) })
        onMain { controller.release() }
    }

    @Test fun subtitlesFromAFile() {
        val film = put("a.mp4")
        val words = put("a.srt")
        onMain { player.playLent(film) }
        assertTrue(until(10) { player.isPlaying })
        onMain { player.addSubtitles(words) }
        assertTrue(until(10) { player.choices.any { it.kind == Choice.Kind.Words && it.isOn } && player.isPlaying })
    }

    /** One minute of silence as a WAV file: 8000 samples a second, one byte each. */
    private fun minute(): ByteArray {
        val size = 480_000
        return java.nio.ByteBuffer.allocate(44 + size).order(java.nio.ByteOrder.LITTLE_ENDIAN)
            .put("RIFF".toByteArray()).putInt(36 + size).put("WAVEfmt ".toByteArray()).putInt(16).putShort(1).putShort(1).putInt(8000).putInt(8000).putShort(1).putShort(8)
            .put("data".toByteArray()).putInt(size).put(ByteArray(size) { -128 }).array()
    }

    /** Videos of YouTube's that he has already, so that they play without it. */
    private fun films(count: Int): List<Film> {
        val list = (1..count).map { Item("https://www.youtube.com/watch?v=aircAruvnK$it", "", "Film $it", "Channel", 6, Item.State.Saved(put("a.mp4").toString(), 0), kind = Format.Kind.Video) }
        File(context.filesDir, "items.json").writeText(Shared.json.encodeToString(list))
        onMain(app::start)
        return list.map { Film(it.link!!, it.title!!) }
    }

    @Test fun theVideosBelowFollowByThemselves() {
        val films = films(3)
        onMain { player.watch(films[0].link, films[0].title, films.drop(1)) }
        assertTrue(until(10) { player.isPlaying && player.isOpen && player.hasNext && !player.hasPrevious })
        onMain { player.isOpen = false; player.seek(5_500) }
        assertTrue(until(12) { player.now?.title == "Film 2" && player.time > 300 })
        assertTrue("it does not open by itself", !get { player.isOpen })
        // The app is killed and opened again: the row is still there.
        onMain { player.pause(); app.start() }
        assertEquals(1, get { player.at }); assertEquals(3, get { player.films.size })
        onMain { player.play() }
        assertTrue(until(10) { player.isPlaying })
        onMain { player.next() }
        assertTrue(until(10) { player.now?.title == "Film 3" && player.isPlaying && !player.hasNext })
        onMain { player.previous() }
        assertTrue(until(10) { player.now?.title == "Film 2" })
        onMain { player.goOn(false); player.seek(5_500) }
        assertTrue(until(10) { !player.isPlaying })
        Thread.sleep(1_000)
        assertEquals("Film 2", get { player.now?.title })
    }

    /** One song goes round and round. A video of YouTube's after it does not, and the song still does when he comes back. */
    @Test fun aSongOnRepeatLeavesYouTubeAlone() {
        val films = films(3)
        val song = store.items[2]
        onMain { player.play(song, listOf(song)); repeat(2) { player.turnRepeat() }; player.playAt(1.5f) }
        onMain { player.watch(films[0].link, films[0].title, films.subList(1, 2)) }
        assertEquals(Repeat.Off to 1f, get { player.queue.repeat to player.speed })
        assertTrue(until(10) { player.isPlaying && player.time > 300 })
        // On repeat it goes round too, though another waits behind it and may play by itself.
        onMain { player.turnRepeat() }
        repeat(2) {
            onMain { player.seek(5_500) }
            assertTrue(until(4) { player.time > 5_000 })
            assertTrue(until(8) { player.time in 300..4_000 })
            assertEquals("Film 1" to Repeat.One, get { player.now?.title to player.queue.repeat })
        }
        onMain { player.turnRepeat(); player.seek(5_500) }
        assertTrue(until(12) { player.now?.title == "Film 2" && player.time > 300 })
        // The other way round: YouTube repeats, his library does not.
        onMain { player.turnRepeat(); player.play(song, listOf(song)) }
        assertEquals(Repeat.One, get { player.queue.repeat })
        onMain { player.turnRepeat(); player.watch(films[0].link, films[0].title, films.subList(1, 2)) }
        assertEquals(Repeat.One, get { player.queue.repeat })
        onMain { player.turnRepeat(); player.play(song, listOf(song)) }
        assertEquals(Repeat.Off, get { player.queue.repeat })
        onMain { repeat(2) { player.turnRepeat() } }
        assertEquals(Repeat.One to 1.5f, get { player.queue.repeat to player.speed })
    }

    /** He leaves three of his in the middle, and finds each of them there. */
    @Test fun eachOneIsWhereHeLeftIt() {
        val long = songs(3, minute())
        fun playing(at: Int, from: Long) = assertTrue(get { "${at + 1} at ${player.time}" }, until(10) { player.now?.id == long[at].id && player.isPlaying && player.time in from..from + 9_000 })
        onMain { player.play(store.item(long[0].id)!!, store.items) }; playing(0, 0); onMain { player.seek(40_000) }
        onMain { player.play(store.item(long[1].id)!!, store.items) }; playing(1, 0); onMain { player.seek(20_000) }
        onMain { player.play(store.item(long[0].id)!!, store.items) }; playing(0, 40_000)
        // Next starts a song at its start; going back finds the one he left.
        onMain { player.next() }; playing(1, 0)
        onMain { player.before() }; playing(0, 40_000)
    }

    @Test fun asksWhenNobodyTouchedItForHours() {
        val films = films(2)
        onMain { player.watch(films[0].link, films[0].title, films.drop(1)); player.touchedAt -= Player.PATIENCE * 2 + 1; player.seek(5_500) }
        assertTrue(until(10) { player.asks && !player.isPlaying })
        assertEquals("Film 1", get { player.now?.title })
        onMain { player.play() }
        assertTrue(until(10) { player.now?.title == "Film 2" && player.isPlaying && !player.asks })
    }

    @Test fun startsInEveryLanguage() {
        try {
            for (language in listOf("es", "pt", "fr", "it", "de")) {
                onMain { Tongue.choose(language); player.turnRepeat(); app.start() }
                assertTrue(language, get { tr("Library") } != "Library" && get { tr("{} play next", 3) }.startsWith("3 "))
                ActivityScenario.launch(MainActivity::class.java).use { assertEquals(Lifecycle.State.RESUMED, it.state) }
            }
        } finally { onMain { Tongue.choose(null) } }
        assertEquals("Off", tr("Off"))
    }

    private fun songs(count: Int, sound: ByteArray? = null): List<Item> {
        val shelf = Shelf(context)
        val list = (1..count).map { number ->
            val file = File(context.cacheDir, "song.mp3").also { file -> if (sound != null) file.writeBytes(sound) else file.outputStream().use(media.open("a.mp3")::copyTo) }
            Item(null, "", "Song $number", null, if (sound == null) 6 else 60, Item.State.Saved(shelf.add(file, "Song $number", Format.Kind.Audio).toString(), 0), kind = Format.Kind.Audio)
        }
        File(context.filesDir, "items.json").writeText(Shared.json.encodeToString(list))
        onMain(app::start)
        return store.items
    }

    private fun put(name: String): Uri {
        val uri = context.contentResolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, ContentValues().apply { put(MediaStore.MediaColumns.DISPLAY_NAME, name) })!!
        context.contentResolver.openOutputStream(uri)!!.use(media.open(name)::copyTo)
        return uri.also(made::add)
    }

    private fun onMain(action: () -> Unit) = InstrumentationRegistry.getInstrumentation().runOnMainSync(action)
    private fun <T> get(read: () -> T): T { var value: T? = null; onMain { value = read() }; @Suppress("UNCHECKED_CAST") return value as T }

    private fun until(seconds: Long, done: () -> Boolean) = runBlocking {
        withTimeoutOrNull(seconds * 1000) { while (!withContext(Dispatchers.Main) { done() }) delay(50); true } ?: false
    }
}
