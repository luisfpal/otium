package io.github.luisfpal.otium

import org.junit.Assert.assertThrows
import kotlinx.serialization.json.jsonPrimitive
import java.security.GeneralSecurityException
import java.io.File
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import kotlinx.coroutines.runBlocking
import org.junit.Test

class CoreTest {
    private val folder = File("../../shared")
    private val shared = Shared { File(folder, it).inputStream() }

    @Serializable private class LinkCase(val text: String, val links: List<String>)

    @Test fun `finds the links in any pasted text`() {
        val cases = Shared.json.decodeFromString<List<LinkCase>>(File(folder, "links.json").readText())
        assertTrue(cases.size > 10)
        cases.forEach { assertEquals(it.text, it.links, Links.find(it.text)) }
    }

    @Test fun `reads every line the engine prints`() {
        assertEquals(OutputLine.Info("A | B: the film", "Blender", 635), OutputLine.parse("OGI|635|Blender|A | B: the film"))
        assertEquals(OutputLine.Info("Untimed", null, null), OutputLine.parse("OGI|NA|NA|Untimed"))
        assertEquals(OutputLine.Step("298", 1024.0, 4096.0), OutputLine.parse("OG|298|1024|4096"))
        assertEquals(OutputLine.Step("298", 1024.0, null), OutputLine.parse("OG|298|1024|NA"))
        assertEquals(OutputLine.Finished("/tmp/a | b.mp4"), OutputLine.parse("OGF|/tmp/a | b.mp4"))
        assertEquals(null, OutputLine.parse("WARNING: something"))
    }

    @Test fun `video progress never goes back when the sound starts`() {
        val line = ProgressLine(Format.Kind.Video)
        val steps = listOf("v" to 50.0, "v" to 100.0, "a" to 0.0, "a" to 50.0, "a" to 100.0).map { line.update(OutputLine.Step(it.first, it.second, 100.0)) }
        assertEquals(steps.sorted(), steps)
        assertEquals(1f, steps.last())
    }

    @Test fun `failures are explained in one sentence`() {
        assertEquals("This video is private.", shared.explain("ERROR: Private video. Sign in").message)
        assertTrue(shared.explain("ERROR: nsig extraction failed").engineMayBeOld)
    }

    @Serializable private class UpdateCase(val key: String, val list: String, val signature: String)

    @Test fun `believes only a list that the right key signed`() {
        val file = File(folder, "update-case.json").readText()
        val case = Shared.json.decodeFromString<UpdateCase>(file)
        val release = Release.read(file, case.key)
        assertEquals("2.10", release.version)
        assertEquals("Otium.zip", release.files.getValue("android").name)
        assertTrue(release.isNewerThan("2.9") && release.isNewerThan("2.0") && !release.isNewerThan("2.10") && !release.isNewerThan("2.10.0") && !release.isNewerThan("3.0"))
        val real = Shared.json.parseToJsonElement(File(folder, "updates.json").readText()).jsonObject.getValue("key").jsonPrimitive.content
        assertThrows(GeneralSecurityException::class.java) { Release.read(file, real) }
        assertThrows(GeneralSecurityException::class.java) { Release.read(file.replace(case.list, case.list.replaceFirst("ey", "ez")), case.key) }
    }

    @Test fun `playlists inside channels are flattened`() {
        val json = """{"title":"C","entries":[{"title":"Videos","entries":[{"url":"https://www.youtube.com/watch?v=aqz-KE-bpKQ","title":"A","duration":61.0}]},{"url":"https://www.youtube.com/shorts/NxYEzbbpk-4","title":"B"}]}"""
        assertEquals(listOf("A", "B"), Engine.parseEntries(json)!!.entries.map { it.title })
    }

    @Test fun `automatic captions become one line at a time`() {
        val json = """{"events":[{"tStartMs":0,"dDurationMs":9000,"id":1},{"tStartMs":100,"dDurationMs":4000,"segs":[{"utf8":"This"},{"utf8":" is","tOffsetMs":200}]},{"tStartMs":2000,"dDurationMs":10,"aAppend":1,"segs":[{"utf8":"\n"}]},{"tStartMs":2100,"dDurationMs":3000,"segs":[{"utf8":"a three"}]}]}"""
        val cues = Cue.read(json)
        assertEquals(listOf(Cue(100, 2100, "This is"), Cue(2100, 5100, "a three")), cues)
        assertEquals(listOf("This is", "a three", null), listOf(1000L, 3000L, 6000L).map(cues::said))
    }

    @Test fun `the spoken language comes first`() {
        fun form(name: String) = """[{"ext":"vtt","url":"https://a/v","name":"$name"},{"ext":"json3","url":"https://a/$name","name":"$name"}]"""
        val json = """{"title":"T","language":"en-US","subtitles":{"ar":${form("Arabic")},"en":${form("English")},"live_chat":[]},"automatic_captions":{"en-orig":${form("Heard")},"fr":${form("Translated")}},
            "formats":[{"vcodec":"none","height":90},{"manifest_url":"https://a/hls/x"},{"url":"https://a/1","vcodec":"avc1","height":720},{"url":"https://a/2","vcodec":"av01","height":1080},{"url":"https://a/3","vcodec":"vp9","height":720}]}"""
        val stream = Engine.parseStream(json)!!
        assertEquals(listOf(1080, 720), stream.qualities)
        assertEquals(listOf("youtube en", "youtube en automatic", "youtube ar"), stream.captions.map { it.id })
    }

    /** As YouTube answers for a video in English that it dubs into twenty languages: it hears words in each dub. */
    @Test fun `a dub is not the language that is spoken`() {
        fun heard(vararg codes: String) = codes.joinToString { """"$it-orig":[{"ext":"json3","url":"https://a/$it","name":"$it"}]""" }
        fun captions(language: String, heard: String) = Engine.parseStream("""{"title":"T",$language"automatic_captions":{$heard},"formats":[{"url":"https://a/1","vcodec":"avc1","acodec":"mp4a"}]}""")!!.captions.map { it.language }
        assertEquals(listOf("en"), captions(""""language":"en-US",""", heard("ar", "bn", "nl", "en", "fr")))
        assertEquals(listOf("es"), captions("", heard("es")))
        assertEquals(listOf("ar", "en"), captions("", heard("ar", "en")))
    }

    @Test fun `an answer is used again, and the next one is there before he wants it`() = runBlocking {
        val questions = mutableListOf<String>()
        var now = 0L
        val asked = Asked(this, { now }) { link ->
            questions += link
            if (link == "gone") throw DownloadFailure("Gone.", false)
            Engine.Stream("$link ${questions.size}", link, null, null, isLive = link == "live")
        }
        assertEquals("a 1", asked.of("a").address)
        assertEquals("a 1", asked.of("a").address)
        asked.ahead("b")
        assertEquals("b 2", asked.of("b").address)
        asked.ahead("b")
        assertEquals(listOf("a", "b"), questions)
        // What went wrong ahead of time is asked again, and said.
        asked.ahead("gone")
        assertEquals("Gone.", runCatching { asked.of("gone") }.exceptionOrNull()?.message)
        assertEquals(4, questions.size)
        // A refused answer is asked again once in silence, not forever.
        assertTrue(asked.forget("b"))
        now = 120_000
        assertTrue(asked.forget("a"))
        assertFalse(asked.forget("a"))
        assertEquals("a 5", asked.of("a").address)
        assertFalse(asked.forget("a"))
        now += 4 * 3_600_000L
        assertEquals("a 6", asked.of("a").address)
        // What is on air moves on.
        asked.of("live"); asked.of("live")
        assertEquals(8, questions.size)
    }

    @Serializable private class NameCase(val title: String, val file: String)

    @Test fun `every title becomes a file name`() =
        Shared.json.decodeFromString<List<NameCase>>(File(folder, "names.json").readText()).forEach { assertEquals(it.file, Names.file(it.title)) }

    @Test fun `files with the same name are all kept`() {
        val taken = setOf("Song", "Song 2")
        assertEquals("Song 3", Names.free("Song") { it in taken })
        assertEquals("Other", Names.free("Other") { it in taken })
    }

    @Serializable private class QueueCase(val items: String, val now: String, val repeat: Repeat, val auto: Boolean, val next: String? = null, val previous: String? = null, val put: String = "")
    @Serializable private class QueueCases(val cases: List<QueueCase>)

    @Test fun `what plays next`() {
        val text = File(folder, "queue.json").readText()
        val raw = Shared.json.parseToJsonElement(text).jsonObject["cases"]!!.jsonArray
        Shared.json.decodeFromString<QueueCases>(text).cases.zip(raw).forEach { (case, source) ->
            val queue = Queue(repeat = case.repeat).play(case.now, case.items.map { it.toString() }).next(case.put.map { it.toString() })
            if ("previous" in source.jsonObject) assertEquals("$source", case.previous, queue.previous()) else assertEquals("$source", case.next, queue.next(case.auto))
        }
    }

    @Test fun `what he puts after a video from YouTube follows it`() {
        val queue = Queue().next(listOf("a", "b"))
        assertEquals("a", queue.next(auto = true))
        assertEquals(null, queue.previous())
    }

    @Test fun `shuffle plays everything once and comes back to the same order`() {
        val items = (1..50).map { "$it" }
        val queue = Queue().play("7", items).shuffle(true)
        assertEquals("7", queue.items.first())
        assertEquals(items.toSet(), queue.items.toSet())
        assertEquals(items, queue.shuffle(false).items)
    }

    @Test fun `a list from the first version still opens`() {
        val old = """[{"link":"https://www.youtube.com/watch?v=aqz-KE-bpKQ","formatId":"audio-m4a","title":"A","state":{"type":"io.github.luisfpal.otium.Item.State.Saved","uri":"content://media/1","bytes":5},"id":"x"}]"""
        val item = Shared.json.decodeFromString<List<Item>>(old).single()
        assertEquals(Format.Kind.Audio, item.kind)
        assertEquals("content://media/1", item.uri)
    }

    @Serializable private class AdsFile(val video: String, val hash: String, val length: Double, val answer: JsonElement, val moments: List<Moment>)
    @Serializable private class Moment(val why: String, val from: Double, val to: Double, val lands: Double? = null)

    @Test fun skipsAnAdOnlyWhenPlayingRunsIntoIt() {
        val file = Shared.json.decodeFromString<AdsFile>(File(folder, "ads.json").readText())
        val ads = Ads.read(file.answer.toString(), file.video)
        assertEquals(3, ads.size)
        file.moments.forEach { assertEquals(it.why, it.lands, ads.landing(it.from, it.to, file.length)) }
        assertEquals(file.hash, Ads.hash(file.video))
    }

    /** The Wi-Fi of a hotel answers every question with its own page. */
    @Test fun aPageInsteadOfAnAnswerIsNoTrouble() {
        val page = "<html><body>Welcome! Please sign in to our Wi-Fi</body></html>"
        assertNull(Titles.read(page))
        assertNull(Engine.parseStream(page))
        assertNull(Engine.parseEntries(page))
        assertNull(Engine.parseEntries(""))
    }
}
