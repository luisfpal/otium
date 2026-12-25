package io.github.luisfpal.otium

import android.media.MediaExtractor
import android.media.MediaFormat
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.util.Log
import android.view.ViewGroup
import androidx.test.core.app.ActivityScenario
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import io.github.luisfpal.otium.Item.State
import java.io.File
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

/** Real downloads on a real Android, judged by the phone's own media readers. */
@RunWith(AndroidJUnit4::class)
class LiveTest {
    private val context = InstrumentationRegistry.getInstrumentation().targetContext
    private val app = context.applicationContext as OtiumApp
    private val store get() = app.store

    /** A 53 second Computerphile clip: short, public, with picture and sound. */
    private val clip = "https://youtu.be/NxYEzbbpk-4"
    private val film = "https://youtu.be/aqz-KE-bpKQ"

    @Before fun freshPhone() {
        File(context.filesDir, "items.json").delete()
        onMain(app::start)
    }

    @After fun cleanUp() = onMain { store.items.forEach(store::delete) }

    @Test fun qualityAndCaptionsWhileWatching() = ActivityScenario.launch(MainActivity::class.java).use { _ ->
        onMain { app.player.watch("https://www.youtube.com/watch?v=aircAruvnKk", null) }
        until(60) { app.player.time > 2_000 && app.player.choices.any { it.kind == Choice.Kind.Words } }
        val first = app.player.choices.first { it.kind == Choice.Kind.Words }
        assertTrue(first.id, first.id.startsWith("youtube en"))
        assertTrue("${app.player.qualities}", app.player.qualities.containsAll(listOf(1080, 360)))
        onMain { app.player.choose(first.id, Choice.Kind.Words); app.player.ask(360) }
        until(60) { app.player.said != null && app.player.height == 360 }
        shot("captions")
        onMain { app.player.ask(720) }
        until(60) { app.player.height == 720 }
        // The next one starts with captions by itself.
        onMain { app.player.ask(null); app.player.watch("https://www.youtube.com/watch?v=fNk_zzaMoSs", null) }
        until(60) { app.player.said != null }
        onMain { app.player.choose(null, Choice.Kind.Words); app.player.stop() }
    }

    /** For looking at: adb pull /sdcard/Pictures/otium-looks. */
    private fun shot(name: String) {
        InstrumentationRegistry.getInstrumentation().uiAutomation.executeShellCommand("mkdir -p /sdcard/Pictures/otium-looks").close()
        Thread.sleep(500)
        InstrumentationRegistry.getInstrumentation().uiAutomation.executeShellCommand("screencap -p /sdcard/Pictures/otium-looks/$name.png").close()
        Thread.sleep(1500)
    }

    /** How his private playlists come in: from the page, where he is signed in. */
    @Test fun readsAPlaylistFromThePageToItsEnd() = ActivityScenario.launch(MainActivity::class.java).use { screen ->
        screen.onActivity { it.addContentView(app.youTube.view(it), ViewGroup.LayoutParams(-1, -1)) }
        val list = runBlocking(Dispatchers.Main) {
            app.youTube.signedInForTests()
            withTimeout(90_000) { app.youTube.read("https://www.youtube.com/playlist?list=UUYO_jab_esuFRV4b17AJtAw") }
        }
        assertEquals("Uploads from 3Blue1Brown", list?.title)
        assertTrue("${list?.entries?.size}", list!!.entries.size > 200 && list.entries.all { !it.title.isNullOrEmpty() })
    }

    @Test fun savesEveryFormat() {
        store.shared.formats.forEach { format ->
            onMain {
                store.choose(format.kind)
                store.choose(format)
                store.add(clip)
                store.downloadReady()
            }
        }
        until(100) { store.unfinished == 0 }
        assertEquals(store.shared.formats.map { it.id }, store.items.map { it.formatId }.reversed())
        val names = store.items.map { Shelf(context).name(Uri.parse(it.uri)) }
        assertEquals("$names", store.items.size, names.distinct().size)
        store.items.forEach { item ->
            val saved = item.state as? State.Saved ?: error("${item.formatId}: ${item.state}")
            val types = trackTypes(Uri.parse(saved.uri))
            val isVideo = store.shared.format(item.formatId).kind == Format.Kind.Video
            assertEquals("${item.formatId} $types", isVideo, types.any { it.startsWith("video/") })
            assertTrue("${item.formatId} $types", types.any { it.startsWith("audio/") })
            assertNotNull("${item.formatId} has no cover", cover(Uri.parse(saved.uri)))
        }
    }

    @Test fun aPlaylistBecomesItsVideos() {
        onMain { store.add("https://www.youtube.com/playlist?list=PLzH6n4zXuckpfMu_4Ff8E7Z1behQks5ba") }
        until(60) { store.readings.none { it.result == null } }
        assertEquals(11, store.items.size)
    }

    @Test fun stoppingTakesItAway() {
        onMain { store.add(film); store.downloadReady() }
        val id = store.items.single().id
        until(60) { store.progress[id] != null }
        onMain { store.stop(id) }
        assertTrue(store.items.isEmpty())
        until(10) { store.progress.isEmpty() }
    }

    @Test fun anInterruptedDownloadPicksUpAgain() {
        onMain { store.choose(Format.Kind.Audio); store.add(film); store.downloadReady() }
        until(60) { store.progress.isNotEmpty() || store.items.single().state is State.Saved }
        onMain(app::start)
        until(90) { store.items.single().state is State.Saved }
    }

    @Test fun watchesWithoutSaving() {
        val began = System.currentTimeMillis()
        onMain { app.player.watch(store.shared.let { Links.find(film).single() }, null) }
        until(40) { app.player.failure != null || app.player.time > 500 }
        Log.i("OtiumTest", "tap to picture ${System.currentTimeMillis() - began - 500} ms, ${app.player.failure}, ${app.player.length}")
        assertEquals(null, app.player.failure)
        assertTrue(app.player.length in 630_000..640_000)
        onMain { app.player.seek(300_000) }
        until(20) { app.player.time > 301_000 }
        onMain { app.player.stop() }
    }

    private fun trackTypes(uri: Uri): List<String> {
        val extractor = MediaExtractor()
        extractor.setDataSource(context, uri, null)
        return (0 until extractor.trackCount).mapNotNull { extractor.getTrackFormat(it).getString(MediaFormat.KEY_MIME) }.also { extractor.release() }
    }

    private fun cover(uri: Uri) = MediaMetadataRetriever().use {
        it.setDataSource(context, uri)
        it.embeddedPicture
    }

    private fun onMain(action: () -> Unit) = InstrumentationRegistry.getInstrumentation().runOnMainSync(action)

    private fun until(seconds: Long, done: () -> Boolean) = runBlocking {
        withTimeout(seconds * 1000) { while (!withContext(Dispatchers.Main) { done() }) delay(100) }
    }

    /** A real video with a real ad, marked by viewers at 0:35 to 2:18. */
    @Test fun skipsARealAd() {
        onMain { app.player.watch("https://www.youtube.com/watch?v=OT3_DNm09-I", null) }
        until(60) { app.player.time > 1_000 }
        onMain { app.player.seek(32_000) }
        until(30) { app.player.time > 130_000 }
        assertTrue(app.player.time < 150_000)
        onMain { app.player.stop() }
    }
}
