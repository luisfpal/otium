import Foundation
import Testing
@testable import OtiumCore

let root = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
let shared = try! Shared(folder: root.appending(path: "shared"))

func temporaryFolder() throws -> URL {
    let url = FileManager.default.temporaryDirectory.appending(path: "otium-\(UUID().uuidString)")
    try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
    return url
}

struct LinkCase: Decodable, Sendable { let text: String; let links: [String] }
let linkCases = try! JSONDecoder().decode([LinkCase].self, from: Data(contentsOf: root.appending(path: "shared/links.json")))

@Test(arguments: linkCases)
func findsTheLinksInAnyPastedText(_ example: LinkCase) {
    #expect(Links.find(in: example.text).map(\.absoluteString) == example.links)
}

@Test func everyFormatHasAKindAndArguments() {
    #expect(shared.formats(of: .video).map(\.label) == ["4K", "1080p", "720p", "480p"])
    #expect(shared.formats(of: .audio).map(\.label) == ["M4A", "MP3"])
    #expect(shared.formats.allSatisfy { !$0.args.isEmpty })
}

@Test func readsEveryLineTheEnginePrints() {
    #expect(OutputLine("OGI|635|Blender|A | B: the film") == .info(title: "A | B: the film", channel: "Blender", seconds: 635))
    #expect(OutputLine("OGI|NA|NA|Untimed") == .info(title: "Untimed", channel: nil, seconds: nil))
    #expect(OutputLine("OG|298|1024|4096") == .progress(stream: "298", done: 1024, total: 4096))
    #expect(OutputLine("OG|298|1024|NA") == .progress(stream: "298", done: 1024, total: nil))
    #expect(OutputLine("OGF|/tmp/a b.mp4") == .file(URL(filePath: "/tmp/a b.mp4")))
    #expect(OutputLine("WARNING: something") == nil)
}

@Test func videoProgressNeverGoesBackWhenTheSoundStarts() {
    var progress = ProgressLine(kind: .video)
    let steps = [("v", 50.0), ("v", 100), ("a", 0), ("a", 50), ("a", 100)].map { progress.update(stream: $0.0, done: $0.1, total: 100) }
    #expect(steps == steps.sorted())
    #expect(steps.last == 1)
}

@Test func failuresAreExplainedInOneSentence() {
    #expect(shared.failures.explain("ERROR: [youtube] x: Private video. Sign in").message == "This video is private.")
    // Its own page still plays what YouTube refuses the app. A private video plays nowhere.
    #expect(shared.failures.explain("ERROR: [youtube] x: Sign in to confirm you’re not a bot.").isForPage)
    #expect(!shared.failures.explain("ERROR: [youtube] x: Private video.").isForPage)
    let unknown = shared.failures.explain("ERROR: nsig extraction failed")
    #expect(unknown.engineMayBeOld)
}

struct NameCase: Decodable, Sendable { let title: String; let file: String }
let nameCases = try! JSONDecoder().decode([NameCase].self, from: Data(contentsOf: root.appending(path: "shared/names.json")))

@Test(arguments: nameCases)
func everyTitleBecomesAFileName(_ example: NameCase) {
    #expect(Names.file(for: example.title) == example.file)
}

struct QueueFile: Decodable {
    struct Case: Decodable, Sendable {
        let items: String, now: String, `repeat`: Repeat, auto: Bool
        let next: String?, previous: String?, put: String
        private enum CodingKeys: CodingKey { case items, now, `repeat`, auto, next, previous, put }
        let asksPrevious: Bool
        init(from decoder: any Decoder) throws {
            let box = try decoder.container(keyedBy: CodingKeys.self)
            items = try box.decode(String.self, forKey: .items)
            now = try box.decode(String.self, forKey: .now)
            `repeat` = try box.decode(Repeat.self, forKey: .repeat)
            auto = try box.decode(Bool.self, forKey: .auto)
            next = try box.decodeIfPresent(String.self, forKey: .next)
            previous = try box.decodeIfPresent(String.self, forKey: .previous)
            put = try box.decodeIfPresent(String.self, forKey: .put) ?? ""
            asksPrevious = box.contains(.previous)
        }
    }
    let cases: [Case]
}
let queueCases = try! JSONDecoder().decode(QueueFile.self, from: Data(contentsOf: root.appending(path: "shared/queue.json"))).cases

@Test(arguments: queueCases)
func whatPlaysNext(_ example: QueueFile.Case) {
    let ids = Dictionary(uniqueKeysWithValues: Set(example.items + example.put).map { (String($0), UUID()) })
    var queue = Queue()
    queue.repeat = example.repeat
    queue.play(ids[example.now]!, among: example.items.map { ids[String($0)]! })
    queue.next(example.put.map { ids[String($0)]! })
    if example.asksPrevious {
        #expect(queue.previous() == example.previous.map { ids[$0]! })
    } else {
        #expect(queue.next(auto: example.auto) == example.next.map { ids[$0]! })
    }
}

@Test func shufflePlaysEverythingOnceAndComesBackToTheSameOrder() {
    let ids = (0..<50).map { _ in UUID() }
    var queue = Queue()
    queue.play(ids[7], among: ids)
    queue.shuffle(true)
    #expect(queue.items.first == ids[7] && Set(queue.items) == Set(ids) && queue.items.count == 50 && queue.items != ids)
    queue.shuffle(false)
    #expect(queue.items == ids && queue.next(auto: true) == ids[8])
}

private func makeShelf() throws -> (Shelf, URL) {
    let folder = try temporaryFolder()
    return (Shelf(movies: folder.appending(path: "Movies"), music: folder.appending(path: "Music")), folder)
}

private func file(_ text: String, in folder: URL) throws -> URL {
    let url = folder.appending(path: "\(UUID().uuidString).m4a")
    try Data(text.utf8).write(to: url)
    return url
}

@Test func filesWithTheSameNameAreAllKept() throws {
    let (shelf, folder) = try makeShelf()
    let kept = try ["Song", "Song", "SONG", "S?ong"].map { try shelf.add(file($0, in: folder), title: $0, kind: .audio) }
    #expect(kept.map(\.lastPathComponent) == ["Song.m4a", "Song 2.m4a", "SONG 3.m4a", "Song 4.m4a"])
    #expect(try kept.map { try String(contentsOf: $0, encoding: .utf8) } == ["Song", "Song", "SONG", "S?ong"])
}

@Test func aRenameMovesTheFileAndNeverLandsOnAnother() throws {
    let (shelf, folder) = try makeShelf()
    let one = try shelf.add(file("1", in: folder), title: "One", kind: .audio)
    let two = try shelf.add(file("2", in: folder), title: "Two", kind: .audio)
    let clash = try shelf.rename(two, to: "One")
    #expect(clash.lastPathComponent == "One 2.m4a")
    #expect(try shelf.rename(clash, to: "One").lastPathComponent == "One 2.m4a")
    #expect(try shelf.rename(one, to: "ONE").lastPathComponent == "ONE.m4a")
    #expect(try shelf.files().map { try String(contentsOf: $0.file, encoding: .utf8) }.sorted() == ["1", "2"])
}

@Test func aFileElsewhereOnTheMacIsNeverRenamed() throws {
    let (shelf, folder) = try makeShelf()
    let his = try file("his", in: folder)
    #expect(try shelf.rename(his, to: "Other") == his)
}

@Test func filesAreFoundAfterTheAppsFolderMoved() throws {
    let (shelf, folder) = try makeShelf()
    let kept = try shelf.add(file("1", in: folder), title: "One", kind: .audio)
    #expect(shelf.locate(URL(filePath: "/old/place/Documents/Music/One.m4a")) == kept)
}

@Test func aListFromTheFirstVersionStillOpens() throws {
    let old = #"[{"id":"6B1E1D0C-7B0B-4B52-9E0E-0C0C4A8D3A11","link":"https://www.youtube.com/watch?v=aqz-KE-bpKQ","title":"T","formatID":"audio-m4a","state":{"saved":{"file":"file:///a/T.m4a","bytes":5}}}]"#
    let items = try JSONDecoder().decode([Item].self, from: Data(old.utf8))
    #expect(items[0].kind == .audio && items[0].position == 0 && items[0].file?.lastPathComponent == "T.m4a")
}

@Test func playlistsInsideChannelsAreFlattened() throws {
    let json = #"{"title":"C","entries":[{"title":"Videos","entries":[{"url":"https://www.youtube.com/watch?v=aqz-KE-bpKQ","title":"A","duration":61.0}]},{"url":"https://www.youtube.com/shorts/NxYEzbbpk-4","title":"B"}]}"#
    #expect(try EngineAnswer.entries(Data(json.utf8)).entries.map(\.title) == ["A", "B"])
}

@Test func readsTheChecksumOfOneFile() {
    #expect(EngineUpdate.checksum(of: "yt-dlp_macos.zip", in: "aa  yt-dlp_macos\nbb  yt-dlp_macos.zip\n") == "bb")
}

struct AdsFile: Decodable {
    struct Moment: Decodable, Sendable { let why: String; let from: Double; let to: Double; let lands: Double? }
    let video: String; let hash: String; let length: Double; let moments: [Moment]
}
let adsData = try! Data(contentsOf: root.appending(path: "shared/ads.json"))
let adsFile = try! JSONDecoder().decode(AdsFile.self, from: adsData)

@Test(arguments: adsFile.moments)
func skipsAnAdOnlyWhenPlayingRunsIntoIt(_ moment: AdsFile.Moment) throws {
    let answer = try JSONSerialization.data(withJSONObject: (JSONSerialization.jsonObject(with: adsData) as! [String: Any])["answer"]!)
    let ads = try #require(Ads.read(answer, adsFile.video))
    #expect(ads.count == 3)
    #expect(ads.landing(from: moment.from, to: moment.to, length: adsFile.length) == moment.lands, "\(moment.why)")
}

@Test func asksForAGroupOfVideosNotForOne() { #expect(Ads.hash(adsFile.video) == adsFile.hash) }

@Test func automaticCaptionsBecomeOneLineAtATime() throws {
    let json = #"{"events":[{"tStartMs":0,"dDurationMs":9000,"id":1},{"tStartMs":100,"dDurationMs":4000,"segs":[{"utf8":"This"},{"utf8":" is","tOffsetMs":200}]},{"tStartMs":2000,"dDurationMs":10,"aAppend":1,"segs":[{"utf8":"\n"}]},{"tStartMs":2100,"dDurationMs":3000,"segs":[{"utf8":"a three"}]}]}"#
    let cues = try Cue.read(Data(json.utf8))
    #expect(cues == [Cue(start: 0.1, end: 2.1, text: "This is"), Cue(start: 2.1, end: 5.1, text: "a three")])
    #expect(cues.said(at: 1) == "This is" && cues.said(at: 3) == "a three" && cues.said(at: 6) == nil)
}

@MainActor @Test func anAnswerIsUsedAgainAndTheNextOneIsThereBeforeHeWantsIt() async throws {
    final class Notes: @unchecked Sendable { var asked: [String] = []; var now = ContinuousClock.now }
    let notes = Notes()
    func link(_ name: String) -> URL { URL(string: "https://a/\(name)")! }
    let asked = Asked(clock: { notes.now }) { url in
        let name = url.lastPathComponent
        await MainActor.run { notes.asked.append(name) }
        if name == "gone" { throw DownloadFailure(message: "Gone.", engineMayBeOld: false, log: "") }
        return Stream(address: url.appending(path: "\(notes.asked.count)"), title: name, channel: nil, seconds: nil, isLive: name == "live", qualities: [], captions: [])
    }
    #expect(try await asked.of(link("a")).address == link("a/1"))
    #expect(try await asked.of(link("a")).address == link("a/1"))
    asked.ahead(link("b"))
    #expect(try await asked.of(link("b")).address == link("b/2"))
    asked.ahead(link("b"))
    #expect(notes.asked == ["a", "b"])
    // What went wrong ahead of time is asked again, and said.
    asked.ahead(link("gone"))
    await #expect(throws: DownloadFailure.self) { try await asked.of(link("gone")) }
    #expect(notes.asked.count == 4)
    // A refused answer is asked again once in silence, not forever.
    #expect(asked.forget(link("b")))
    notes.now += .seconds(120)
    #expect(asked.forget(link("a")))
    #expect(!asked.forget(link("a")))
    #expect(try await asked.of(link("a")).address == link("a/5"))
    #expect(!asked.forget(link("a")))
    notes.now += .seconds(4 * 3600)
    #expect(try await asked.of(link("a")).address == link("a/6"))
}

@Test func theSpokenLanguageComesFirst() throws {
    func form(_ name: String) -> String { #"[{"ext":"vtt","url":"https://a/v","name":"\#(name)"},{"ext":"json3","url":"https://a/\#(name)","name":"\#(name)"}]"# }
    let json = """
    {"title":"T","language":"en-US","subtitles":{"ar":\(form("Arabic")),"en":\(form("English")),"live_chat":[]},"automatic_captions":{"en-orig":\(form("Heard")),"fr":\(form("Translated"))},
     "formats":[{"vcodec":"none","height":90},{"manifest_url":"https://a/hls/x"},{"url":"https://a/1","vcodec":"avc1","height":720},{"url":"https://a/2","vcodec":"av01","height":1080},{"url":"https://a/3","vcodec":"vp9","height":720}]}
    """
    let stream = try #require(try EngineAnswer.stream(Data(json.utf8)))
    #expect(stream.qualities == [1080, 720])
    #expect(stream.captions.map(\.id) == ["youtube en", "youtube en automatic", "youtube ar"])
}

@Test func aDubIsNotTheLanguageThatIsSpoken() throws {
    func heard(_ languages: String..., spoken: String?) throws -> [String] {
        let tracks = languages.map { #""\#($0)-orig":[{"ext":"json3","url":"https://a/\#($0)","name":"\#($0)"}]"# }.joined(separator: ",")
        let json = #"{\#(spoken.map { #""language":"\#($0)","# } ?? "")"automatic_captions":{\#(tracks)},"formats":[{"manifest_url":"https://a/hls/x"}]}"#
        return try #require(try EngineAnswer.stream(Data(json.utf8))).captions.map(\.id)
    }
    #expect(try heard("ar", "de", "en", "fr", spoken: "en-US") == ["youtube en automatic"])
    #expect(try heard("pt", spoken: "en") == ["youtube pt automatic"])
    #expect(try heard("pt", spoken: nil) == ["youtube pt automatic"])
}

#if os(macOS)
@Test(.timeLimit(.minutes(1))) func aProgramThatEndsAtOnceIsNeverWaitedForForever() async throws {
    try await withThrowingTaskGroup(of: Int32.self) { group in
        for _ in 0..<8 { group.addTask { var last: Int32 = 0; for _ in 0..<150 { last = try await Engine.run(URL(filePath: "/usr/bin/false"), []) { _ in }.status }; return last } }
        for try await status in group { #expect(status == 1) }
    }
}
#endif

private struct UpdateCase: Decodable { let key: Data }

@Test func believesOnlyAListThatTheRightKeySigned() throws {
    let file = try Data(contentsOf: root.appending(path: "shared/update-case.json"))
    let key = try JSONDecoder().decode(UpdateCase.self, from: file).key
    let real = try JSONDecoder().decode(UpdateCase.self, from: Data(contentsOf: root.appending(path: "shared/updates.json"))).key
    let release = try Release(signed: file, key: key)
    #expect(release.files["mac"]?.name == "Otium.zip")
    #expect(release.isNewer(than: "2.9") && release.isNewer(than: "2.0") && !release.isNewer(than: "2.10") && !release.isNewer(than: "2.10.0") && !release.isNewer(than: "3.0"))
    #expect(throws: UpdateFailure.self) { try Release(signed: file, key: real) }
}
