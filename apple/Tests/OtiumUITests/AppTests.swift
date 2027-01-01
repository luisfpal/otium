import AppKit
import OtiumCore
import SwiftUI
import Testing
@testable import OtiumUI

let root = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
private let live = ProcessInfo.processInfo.environment["OTIUM_LIVE"] == "1"

/// One person's Mac: its own list, folders and settings, on the engine inside the built app.
/// Answers about a playlist when the test says so.
private actor SlowLists: MediaEngine {
    private var asked: [CheckedContinuation<VideoList, any Error>] = [], ready: [Result<VideoList, any Error>] = []
    func answer(_ result: Result<VideoList, any Error>) { if asked.isEmpty { ready.append(result) } else { asked.removeFirst().resume(with: result) } }
    func entries(of list: URL) async throws -> VideoList { ready.isEmpty ? try await withCheckedThrowingContinuation { asked.append($0) } : try ready.removeFirst().get() }
    func download(_ link: URL, as format: Format, staging: URL, onLine: @escaping @Sendable (OutputLine) -> Void) async throws -> URL { throw CancellationError() }
    func stream(_ link: URL) async throws -> OtiumCore.Stream { throw CancellationError() }
    func update() async throws -> Bool { false }
}

/// GitHub's Mac is several times slower than a real one.
private let patience = ProcessInfo.processInfo.environment["CI"] == nil ? 1.0 : 4.0

@MainActor func until(_ seconds: Double, at: SourceLocation = #_sourceLocation, _ holds: () async -> Bool) async throws {
    let end = Date.now + seconds * patience
    while await !holds() { try #require(Date.now < end, sourceLocation: at); try await Task.sleep(for: .milliseconds(50)) }
}

@MainActor final class Desk {
    let folder = FileManager.default.temporaryDirectory.appending(path: "otium-\(UUID().uuidString)")
    let settings = UserDefaults(suiteName: "otium-\(UUID().uuidString)")!
    var shelf: Shelf { Shelf(movies: folder.appending(path: "Movies"), music: folder.appending(path: "Music")) }

    init() {
        _ = NSApplication.shared
        settings.set(Date.now.timeIntervalSince1970, forKey: "engineChecked")
        settings.set("en", forKey: "language")
    }

    func open() throws -> Store {
        try .mac(resources: root.appending(path: "dist/Otium.app/Contents/Resources"), support: folder.appending(path: "Support"), shelf: shelf, settings: settings)
    }

    func page() -> YouTube { YouTube(script: try! String(contentsOf: root.appending(path: "shared/youtube.js"), encoding: .utf8), settings: settings) }

    func player(_ store: Store) -> Player {
        let player = Player(store: store, settings: settings)
        player.loudness = 0
        return player
    }

    /// Pictures the real window, held outside the screen, into build/looks.
    func look(_ store: Store, _ player: Player? = nil, _ name: String, dark: Bool = true, place: Place = .library, size: NSSize = NSSize(width: 1080, height: 720), youTube: YouTube? = nil, updater: Updater? = nil, wait: Double = 1.5) async throws {
        try await look(RootView(store: store, player: player ?? self.player(store), youTube: youTube ?? page(), updater: updater, place: place), name, dark: dark, size: size, wait: wait)
    }

    func look(_ view: some View, _ name: String, dark: Bool, size: NSSize, wait: Double) async throws {
        let window = NSWindow(contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .closable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
        window.contentViewController = NSHostingController(rootView: view)
        window.setContentSize(size)
        window.setFrameOrigin(NSPoint(x: -4000, y: 0))
        window.orderBack(nil)
        defer { window.contentViewController = nil; window.close() }
        try await Task.sleep(for: .seconds(wait))
        func split(_ view: NSView?) -> NSSplitView? { view as? NSSplitView ?? view?.subviews.lazy.compactMap(split).first }
        // Narrower than this, a longer language is cut.
        if let side = split(window.contentView)?.arrangedSubviews.first { #expect(side.frame.width >= Look.sidebar, "\(name)") }
        // Behind a locked screen macOS draws no window at all.
        if (CGSessionCopyCurrentDictionary() as? [String: Any])?["CGSSessionScreenIsLocked"] as? Bool == true { return print("LAP no picture of \(name): the screen is locked") }
        // A busy or sleeping screen draws late, and an empty picture hides every fault.
        var drawn: NSBitmapImageRep?
        try await OtiumUITests.wait(20) {
            drawn = ownWindow(window).map(NSBitmapImageRep.init(cgImage:)).flatMap { $0.isEmpty ? nil : $0 }
            return drawn != nil
        }
        let bitmap = try #require(drawn)
        let looks = root.appending(path: "build/looks")
        try FileManager.default.createDirectory(at: looks, withIntermediateDirectories: true)
        try bitmap.representation(using: .png, properties: [:])!.write(to: looks.appending(path: "mac-\(name)-\(dark ? "dark" : "light").png"))
    }

    /// An installed app of some version, as far as the updater looks.
    func updater(_ version: String) throws -> Updater {
        let app = folder.appending(path: "Installed \(version).app"), shared = app.appending(path: "Contents/Resources/shared")
        try FileManager.default.createDirectory(at: shared, withIntermediateDirectories: true)
        try FileManager.default.copyItem(at: root.appending(path: "shared/updates.json"), to: shared.appending(path: "updates.json"))
        try PropertyListSerialization.data(fromPropertyList: ["CFBundleShortVersionString": version], format: .xml, options: 0).write(to: app.appending(path: "Contents/Info.plist"))
        return try #require(Updater(app: app, support: folder.appending(path: "Support")))
    }

    /// Small silent files in formats of every kind, made on the spot.
    func media(_ names: [String], seconds: Int = 3) async throws -> [URL] {
        let place = folder.appending(path: "his files")
        try FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
        var made: [URL] = []
        for name in names {
            let file = place.appending(path: name)
            let picture = ["-f", "lavfi", "-i", "testsrc2=size=640x360:rate=24"], sound = ["-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo"]
            let codecs: [String] = switch file.pathExtension {
            case "mkv", "webm": picture + sound + ["-c:v", "libvpx-vp9", "-deadline", "realtime", "-c:a", "libopus"]
            case "avi": picture + sound + ["-c:v", "mpeg4", "-c:a", "libmp3lame"]
            case "mp4", "mov": picture + sound + ["-c:v", "h264_videotoolbox", "-c:a", "aac"]
            case "ogg": sound + ["-c:a", "libvorbis"]
            case "wma": sound + ["-c:a", "wmav2"]
            default: sound
            }
            let run = try await Engine.run(root.appending(path: "vendor/ffmpeg"), ["-loglevel", "error", "-y"] + codecs + ["-t", "\(seconds)", file.path(percentEncoded: false)]) { _ in }
            try #require(run.status == 0, "\(name): \(run.errors)")
            made.append(file)
        }
        return made
    }
}

/// A process may picture its own windows without screen recording permission, but Swift no longer imports the call.
@MainActor func ownWindow(_ window: NSWindow) -> CGImage? {
    typealias Capture = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
    guard let symbol = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "CGWindowListCreateImage") else { return nil }
    let onlyThisWindow: UInt32 = 1 << 3, withoutShadow: UInt32 = 1 << 0, sharp: UInt32 = 1 << 3
    return unsafeBitCast(symbol, to: Capture.self)(.null, onlyThisWindow, UInt32(window.windowNumber), withoutShadow | sharp)?.takeRetainedValue()
}

extension NSBitmapImageRep {
    /// One colour from edge to edge.
    var isEmpty: Bool {
        let first = colorAt(x: pixelsWide / 2, y: pixelsHigh / 2)
        for x in stride(from: 40, to: pixelsWide - 40, by: 11) {
            for y in stride(from: 40, to: pixelsHigh - 40, by: 11) where colorAt(x: x, y: y) != first { return false }
        }
        return true
    }
}

@MainActor func wait(_ seconds: Double, until done: () -> Bool) async throws {
    let end = Date.now.addingTimeInterval(seconds * patience)
    while !done() {
        try #require(Date.now < end, "timed out")
        try await Task.sleep(for: .milliseconds(50))
    }
}

private extension Item {
    var isSaved: Bool { if case .saved = state { true } else { false } }
    var hasFailed: Bool { if case .failed = state { true } else { false } }
}

@MainActor @Suite struct AppTests {
    private static let clips = "https://youtu.be/NxYEzbbpk-4 https://youtu.be/aqz-KE-bpKQ"

    @Test func theVersionAndTheNewOneAreAlwaysInSight() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), updater = try desk.updater("99.0")
        for number in 1...12 { store.addPlaylist("Playlist \(number)", with: []) }
        await updater.look()
        #expect(["Up to date", "Could not check"].contains(updater.says) && updater.ready == nil)
        try await desk.look(store, nil, "version", updater: updater)
        updater.coming = ("99.1", 0.43)
        try await desk.look(store, nil, "getting-version", size: NSSize(width: 860, height: 520), updater: updater)
        (updater.coming, updater.ready) = (nil, "99.1")
        for dark in [false, true] { try await desk.look(store, nil, "new-version", dark: dark, size: NSSize(width: 860, height: 520), updater: updater) }
    }

    @Test func theSettingsAndEveryLanguageLookRight() async throws {
        let desk = Desk()
        defer { Tongue.shared.choose("en"); try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store), updater = try desk.updater("99.0")
        #expect(Tongue.shared.names.count == 6)
        #expect(tr("Library") == "Library" && tr("“{}” is in the Trash", "A") == "“A” is in the Trash")
        for language in ["en", "de"] {
            Tongue.shared.choose(language)
            #expect((tr("Library") == "Library") == (language == "en"))
            try await desk.look(store, player, "library-\(language)", updater: updater)
            for dark in [true, false] { try await desk.look(SettingsView(player: player, updater: updater), "settings-\(language)", dark: dark, size: NSSize(width: 460, height: 330), wait: 1) }
        }
    }

    @Test func theTopFormatAppliesToEverythingNotYetStarted() async throws {
        let store = try Desk().open()
        store.add(Self.clips)
        store.choose(.audio)
        #expect(store.items.map(\.formatID) == ["audio-m4a", "audio-m4a"])
        store.choose(store.shared.format("video-720"), for: store.items[0].id)
        #expect(store.items.map(\.formatID) == ["video-720", "audio-m4a"])
    }

    @Test func theSameLinkIsNotAddedTwice() throws {
        let store = try Desk().open()
        store.add(Self.clips)
        store.add(Self.clips)
        #expect(store.items.count == 2)
    }

    @Test func oneVideoCanBeSavedAsPictureAndAsSound() throws {
        let store = try Desk().open()
        store.add("https://youtu.be/NxYEzbbpk-4")
        store.choose(store.shared.format("audio-m4a"), for: store.items[0].id)
        store.add("https://youtu.be/NxYEzbbpk-4")
        #expect(store.items.map(\.formatID) == ["video-1080", "audio-m4a"])
    }

    /// He ticked it in the page, then opened it and saved it from there.
    @Test func whatHeTickedCanAlsoBeSavedFromThePlayer() throws {
        let store = try Desk().open()
        let link = URL(string: "https://www.youtube.com/watch?v=NxYEzbbpk-4")!
        store.turn(link, title: "A")
        store.save(link, title: "A", channel: nil, as: store.format)
        #expect(store.ready.isEmpty && store.items.count == 1)
        store.remove(Set(store.items.map(\.id)))
    }

    /// The connection drops in the middle of the night. What waits goes on by itself once it is back.
    @Test func aLostConnectionIsNoFailure() async throws {
        let desk = Desk(), store = try desk.open()
        let sample = try await desk.media(["a.mp4"])[0]
        let port = Int.random(in: 20_000..<60_000), link = URL(string: "http://127.0.0.1:\(port)/a.mp4")!
        store.save(link, title: "A", channel: nil, as: store.format)
        try await wait(30) { store.isOffline }
        #expect(store.items.allSatisfy { $0.state == .waiting })
        let server = Process()
        server.executableURL = URL(filePath: "/usr/bin/python3")
        server.arguments = ["-m", "http.server", "\(port)", "--bind", "127.0.0.1", "--directory", sample.deletingLastPathComponent().path(percentEncoded: false)]
        server.standardError = FileHandle.nullDevice
        try server.run()
        defer { server.terminate() }
        try await wait(60) { store.items.allSatisfy(\.isSaved) }
        #expect(!store.isOffline)
    }

    /// A list that cannot be read is put aside, and the app opens.
    @Test func aBrokenListIsPutAside() throws {
        let file = FileManager.default.temporaryDirectory.appending(path: "otium-\(UUID().uuidString).json")
        try Data(#"[{"link":"https"#.utf8).write(to: file)
        #expect(try ListFile<Item>(file).load().isEmpty)
        #expect(FileManager.default.fileExists(atPath: file.appendingPathExtension("unreadable").path()))
        try FileManager.default.removeItem(at: file.appendingPathExtension("unreadable"))
    }

    @Test func aPasteWithoutLinksSaysSo() throws {
        let store = try Desk().open()
        store.add("hola")
        #expect(store.notice != nil && store.items.isEmpty)
    }

    @Test func theFormatIsRemembered() throws {
        let desk = Desk()
        let first = try desk.open()
        first.choose(.audio)
        first.choose(first.shared.format("audio-mp3"))
        #expect(try desk.open().format.id == "audio-mp3")
    }

    @Test(.enabled(if: live)) func aDaySavingAMixOfThings() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open()
        for dark in [false, true] { try await desk.look(store, nil, "1-empty", dark: dark) }

        store.add(Self.clips + " https://youtu.be/aaaaaaaaaaa")
        store.choose(store.shared.format("audio-mp3"), for: store.items[0].id)
        store.choose(store.shared.format("video-480"), for: store.items[1].id)
        try await wait(10) { store.items.prefix(2).allSatisfy { $0.title != nil } }
        for dark in [false, true] { try await desk.look(store, nil, "2-ready", dark: dark) }

        store.downloadReady()
        try await wait(30) { (store.progress[store.items[1].id] ?? 0) > 0.05 || store.items[1].isSaved }
        try await desk.look(store, nil, "3-saving", dark: true)
        try await wait(90) { store.items.allSatisfy { $0.isSaved || $0.hasFailed } }
        #expect(store.items.map(\.isSaved) == [true, true, false])
        #expect(store.files(Set(store.items.map(\.id))).map(\.pathExtension).sorted() == ["mp3", "mp4"])
        for dark in [false, true] { try await desk.look(store, nil, "4-saved", dark: dark) }
        #expect(try desk.open().items.map(\.isSaved) == [true, true, false])
    }

    /// The same list on every size of window, with twins, long names and things on their way.
    @Test func theListLooksRight() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let names = ["Around the World.m4a", "Holiday 2025, the whole trip from Lisbon to Porto and back again with everyone.mp4", "Lecture 4.mkv", "Rain.m4a", "Screen Recording.mov", "Old tape.avi"]
        let items = store.add(files: try await desk.media(names, seconds: 12))
        store.addPlaylist("Night", with: [items[0].id, items[3].id])
        store.addPlaylist("Lectures", with: [items[2].id])
        let followed = ["3Blue1Brown", "Kurzgesagt – In a Nutshell", "The Royal Institution, and then some more", "Computerphile"]
        desk.settings.set(try JSONEncoder().encode(followed.map { Channel(link: URL(string: "https://www.youtube.com/channel/\($0.count)")!, title: $0, picture: nil) }), forKey: "channels")
        for dark in [false, true] { try await desk.look(store, player, "library", dark: dark, wait: 2) }
        try await desk.look(store, player, "playlist", place: .playlist(store.playlists[0].id))
        player.play(items[1], among: store.items)
        try await wait(5) { player.isPlaying }
        try await desk.look(store, player, "playing-file")
        try await desk.look(store, player, "playing-file-tall", size: NSSize(width: 640, height: 900))
        player.pause()
        player.isOpen = false
        try await desk.look(store, player, "library-playing", wait: 2)
        player.play(items[2], among: store.items)
        try await desk.look(store, player, "playing-vlc", wait: 3)
        player.play(items[0], among: store.items)
        player.isOpen = true
        player.set(sleep: .at(.now.addingTimeInterval(1800)))
        player.pause()
        try await desk.look(store, player, "playing-song")
        player.stop()
    }

    /// Likes a video, puts it in a list, makes a list, and hears when YouTube refuses. YouTube's answers are made up, in the shape it gives them.
    @Test func aVideoGoesIntoHisPlaylists() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let answers = """
        (() => { const held = new Set(), names = [['WL', 'Watch later'], ['PLx', 'Music'], ['PLfull', 'Full']]; window.fetch = async (url, o) => {
          const path = url.match(/v1\\/([^?]+)/)[1], b = JSON.parse(o.body), ok = x => new Response(JSON.stringify(x));
          if (path === 'next') return ok({ a: { likeButtonRenderer: { target: { videoId: b.videoId }, likeStatus: held.has('LL') ? 'LIKE' : held.has('no') ? 'DISLIKE' : 'INDIFFERENT' }, subscribeButtonRenderer: { channelId: 'UCSMOQeBJ2RAnuFungnQOxLg', subscribed: held.has('sub') } } });
          if (path.startsWith('like/')) { held.delete('LL'); held.delete('no'); if (path === 'like/like') held.add('LL'); if (path === 'like/dislike') held.add('no'); return ok({}); }
          if (path.startsWith('subscription/')) { path === 'subscription/subscribe' ? held.add('sub') : held.delete('sub'); return ok({}); }
          if (path === 'playlist/create') { names.push(['PLnew', b.title]); held.add('PLnew'); return ok({ playlistId: 'PLnew' }); }
          if (path === 'browse/edit_playlist') { if (b.playlistId === 'PLfull') return ok({ status: 'STATUS_FAILED' }); b.actions[0].addedVideoId ? held.add(b.playlistId) : held.delete(b.playlistId); return ok({ status: 'STATUS_SUCCEEDED' }); }
          if (path === 'playlist/get_add_to_playlist') return ok({ p: names.map(([playlistId, simpleText]) => ({ playlistAddToOptionRenderer: { playlistId, title: { simpleText }, containsSelectedVideos: held.has(playlistId) ? 'ALL' : 'NONE' } })) });
          return ok({}); } })();
        """
        let script = try String(contentsOf: root.appending(path: "shared/youtube.js"), encoding: .utf8)
        let page = YouTube(script: answers + script, settings: desk.settings)
        page.page.loadHTMLString("<html><body></body></html>", baseURL: URL(string: "https://www.youtube.com/watch")!)
        try await until(40) { (try? await page.page.evaluateJavaScript("typeof otiumPage")) as? String == "object" }
        try await Task.sleep(for: .seconds(1))
        page.isSignedInForTests()
        _ = try await page.page.evaluateJavaScript("otiumPage.pass('good'); 0")
        func isIn(_ id: String) -> Bool? { page.marking?.lists?.first { $0.id == id }?.isOn }

        page.mark(URL(string: "https://www.youtube.com/watch?v=aqz-KE-bpKQ")!, title: "Big Buck Bunny")
        try await until(40) { page.marking?.lists != nil }
        #expect(page.marking?.lists?.map(\.title) == ["Liked videos", "Watch later", "Music", "Full"])
        for id in ["LL", "PLx"] { page.put(try #require(page.marking?.lists?.first { $0.id == id })); #expect(isIn(id) == true) }
        try await Task.sleep(for: .milliseconds(500))
        // Asked again, YouTube says the same.
        page.mark(URL(string: "https://www.youtube.com/watch?v=aqz-KE-bpKQ")!, title: nil)
        try await until(40) { page.marking?.lists != nil }
        #expect(isIn("LL") == true && isIn("PLx") == true && isIn("WL") == false)
        page.put(try #require(page.marking?.lists?.first { $0.id == "PLfull" }))
        try await until(40) { page.marking?.problem != nil && isIn("PLfull") == false }
        page.make(" Road trip ")
        try await until(40) { page.marking?.lists?.contains { $0.title == "Road trip" && $0.isOn } == true }
        #expect(page.marking?.problem == nil)

        // The row under the video: YouTube's word first, then his, then YouTube's again.
        page.look(at: URL(string: "https://www.youtube.com/watch?v=aqz-KE-bpKQ")!)
        try await until(40) { page.about?.like == "LIKE" && page.about?.maker?.isOn == false }
        page.rate("DISLIKE")
        page.follow()
        #expect(page.about?.like == "DISLIKE" && page.about?.maker?.isOn == true)
        try await Task.sleep(for: .milliseconds(500))
        page.look(at: nil)
        #expect(page.about == nil)
        page.look(at: URL(string: "https://www.youtube.com/watch?v=aqz-KE-bpKQ")!)
        try await until(40) { page.about?.like == "DISLIKE" && page.about?.maker?.isOn == true }
        page.rate("DISLIKE")
        #expect(page.about?.like == "INDIFFERENT")
        try await Task.sleep(for: .milliseconds(500))
        // A click before YouTube has answered counts, and the answer does not take it back.
        page.look(at: nil)
        page.look(at: URL(string: "https://www.youtube.com/watch?v=aqz-KE-bpKQ")!)
        page.rate("LIKE")
        #expect(page.like == "LIKE" && page.about?.like == nil)
        try await until(40) { page.about?.like == "LIKE" }
        page.look(at: nil)
        try await Task.sleep(for: .milliseconds(500))
        page.look(at: URL(string: "https://www.youtube.com/watch?v=aqz-KE-bpKQ")!)
        try await until(40) { page.about?.like == "LIKE" }
        // "Liked videos" in the sheet and the thumb are one thing.
        page.mark(URL(string: "https://www.youtube.com/watch?v=aqz-KE-bpKQ")!, title: nil)
        try await until(40) { isIn("LL") == true }
        page.put(try #require(page.marking?.lists?.first { $0.id == "LL" }))
        #expect(page.like == "INDIFFERENT")

        let store = try desk.open()
        for dark in [true, false] { try await desk.look(store, nil, "marks", dark: dark, place: .youTube, youTube: page) }
    }

    @Test func nothingPlaysInsideYouTubesPage() async throws {
        let desk = Desk(), page = desk.page()
        page.page.loadHTMLString("<video id=v></video>", baseURL: URL(string: "https://www.youtube.com/@someone"))
        try await wait(10) { !page.page.isLoading }
        let stopped = try await page.page.evaluateJavaScript("var v = document.getElementById('v'), n = 0; v.pause = () => n++; v.dispatchEvent(new Event('play')); n") as? Int
        #expect(stopped == 1)
    }

    /// He signed in once: the app still knows it after a restart, nobody else on the Mac can read it, and leaving takes it off the disk.
    @Test func aSignInOutlivesTheAppAndLeavesWithHim() async throws {
        let file = FileManager.default.temporaryDirectory.appending(path: "\(UUID().uuidString)/account.json")
        #expect(!Account(place: file).isIn)
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(#"{"client":"a","secret":"b","refresh":"","access":"still good","until":\#(Date.now.addingTimeInterval(7200).timeIntervalSinceReferenceDate)}"#.utf8).write(to: file)
        let account = Account(place: file)
        #expect(account.isIn)
        #expect(await account.access() == "still good")
        account.signOut()
        #expect(!account.isIn && !FileManager.default.fileExists(atPath: file.path))
    }

    /// Both shapes in which YouTube writes its page: plain for a computer, quoted for a phone.
    @Test func readsTheChannelsHeFollows() async throws {
        let desk = Desk()
        let one = #"{"contents":[{"channelRenderer":{"channelId":"UCYO_jab_esuFRV4b17AJtAw","title":{"simpleText":"3Blue1Brown"},"thumbnail":{"thumbnails":[{"url":"//yt3.ggpht.com/small"},{"url":"//yt3.ggpht.com/a"}]}}},{"compactLinkRenderer":{"title":"Not a channel"}}]}"#
        let two = #"'\x7b\x22contents\x22:\x5b\x7b\x22channelListItemRenderer\x22:\x7b\x22channelId\x22:\x22UCYO_jab_esuFRV4b17AJtAw\x22,\x22title\x22:\x7b\x22runs\x22:\x5b\x7b\x22text\x22:\x223Blue1Brown \\\x22live\\\x22\x22\x7d\x5d\x7d,\x22thumbnail\x22:\x7b\x22thumbnails\x22:\x5b\x7b\x22url\x22:\x22https:\/\/yt3.ggpht.com\/a\x22\x7d\x5d\x7d\x7d\x7d\x5d\x7d'"#
        for (data, title) in [(one, "3Blue1Brown"), (two, #"3Blue1Brown "live""#)] {
            let page = desk.page()
            page.page.loadHTMLString("<p>", baseURL: URL(string: "https://www.youtube.com/"))
            try await wait(10) { !page.page.isLoading }
            // Nobody is signed in here, so the page's arrival empties the list, on a busy Mac after the first answer.
            for _ in 0..<50 where page.channels.first?.title != title {
                _ = try await page.page.callAsyncJavaScript("window.fetch = async () => ({ text: async () => '<script>var ytInitialData = ' + data + ';</scr' + 'ipt>' }); await otiumPage.channels()", arguments: ["data": data], contentWorld: .page)
                try await Task.sleep(for: .milliseconds(100))
            }
            #expect(page.channels == [Channel(link: URL(string: "https://www.youtube.com/channel/UCYO_jab_esuFRV4b17AJtAw")!, title: title, picture: URL(string: "https://yt3.ggpht.com/a"))])
        }
        #expect(desk.page().channels.count == 1, "they are there before YouTube is")
    }

    /// Signing in is offered once. "Not now" is an answer that the app remembers.
    @Test func signingInIsOfferedOnce() async throws {
        let desk = Desk(), page = desk.page(), store = try desk.open()
        page.start()
        try await wait(10) { page.isWelcoming }
        try await desk.look(store, nil, "welcome", place: .youTube, youTube: page, wait: 1)
        try await desk.look(store, nil, "welcome", dark: false, place: .youTube, youTube: page, wait: 1)
        page.skipSignIn()
        #expect(!page.isWelcoming)
        let next = desk.page()
        next.start()
        try await Task.sleep(for: .seconds(1))
        #expect(!next.isWelcoming)
    }

    /// Except the one video the app could not get. What YouTube puts after it still goes to the app.
    @Test func theVideoTheAppCouldNotGetPlaysInThePage() async throws {
        let page = Desk().page()
        page.allowed = URL(string: "https://www.youtube.com/watch?v=aircAruvnKk")
        page.page.loadHTMLString("<video id=v></video>", baseURL: URL(string: "https://www.youtube.com/watch?v=aircAruvnKk#otium"))
        try await wait(10) { !page.page.isLoading }
        let count = "n = 0; v.dispatchEvent(new Event('play')); n"
        #expect(try await page.page.evaluateJavaScript("var v = document.getElementById('v'), n = 0; v.pause = () => n++; " + count) as? Int == 0)
        #expect(try await page.page.evaluateJavaScript("history.pushState({}, '', '/watch?v=IHZwWFHWa-w'); " + count) as? Int == 1)
    }

    @Test func aRefusedVideoOpensOnYouTubesPage() async throws {
        let desk = Desk(), store = try desk.open(), player = desk.player(store), link = URL(string: "https://www.youtube.com/watch?v=aircAruvnKk")!
        player.watch(link, title: "One")
        player.stopWaiting("YouTube is limiting this connection. Try again later.")
        #expect(player.failure != nil && !player.isWaiting)
        try await desk.look(store, player, "refused")
        try await desk.look(store, player, "refused-tall", size: NSSize(width: 640, height: 900))
        var opened: URL?
        var second = 0.0
        player.onPage = { (opened, second) = ($0, $1) }
        player.watchOnYouTube()
        #expect(opened == link && player.now == nil && !player.isOpen)

        // While he looks, YouTube's robot check goes there by itself, at his second. Anything else is said.
        opened = nil
        let reasons = store.shared.failures
        store.asked = Asked { _ in throw reasons.explain("ERROR: [youtube] x: Sign in to confirm you’re not a bot.") }
        player.watch(link, title: "One")
        player.seek(to: 30)
        try await until(5) { opened != nil }
        #expect(opened == link && second == 30 && player.now == nil)
        store.asked = Asked { _ in throw reasons.explain("ERROR: [youtube] x: Private video.") }
        player.watch(link, title: "One")
        try await until(5) { player.failure != nil }
        #expect(player.failure == "This video is private.")
    }

    /// The pages where YouTube sells places: first page, search, a channel with a trailer.
    @Test(.enabled(if: live)) func showsNoAds() async throws {
        let page = Desk().page()
        page.page.frame = NSRect(x: 0, y: 0, width: 1200, height: 2400)
        for address in ["https://www.youtube.com/", "https://www.youtube.com/results?search_query=buy+a+new+phone", "https://www.youtube.com/@BlenderOfficial",
                        "https://m.youtube.com/results?search_query=buy+a+new+phone", "https://m.youtube.com/@BlenderOfficial"] {
            page.page.customUserAgent = address.contains("//m.") ? "Mozilla/5.0 (iPhone; CPU iPhone OS 18_7 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.1 Mobile/15E148 Safari/604.1" : nil
            page.page.load(URLRequest(url: URL(string: address)!))
            try await Task.sleep(for: .seconds(8))
            let seen = try await page.page.evaluateJavaScript("""
            var all = [...document.querySelectorAll('ytd-ad-slot-renderer,ad-slot-renderer,ytd-in-feed-ad-layout-renderer,ytd-display-ad-renderer,ytd-promoted-video-renderer,#masthead-ad,[class*="ad-badge"],[class*="AdBadge"]')];
            var shown = all.filter(e => e.offsetHeight > 0).map(e => e.tagName + '.' + e.className);
            var words = [...document.querySelectorAll('span,div')].filter(e => !e.children.length && e.offsetHeight > 0 && /^(Sponsored|Ad)$/.test(e.textContent.trim())).length;
            var playing = [...document.querySelectorAll('video')].filter(v => !v.paused).length;
            JSON.stringify({ ads: all.length, shown, words, playing, links: document.querySelectorAll('a[href*="/watch"]').length })
            """) as? String ?? ""
            print("ads on \(address): \(seen)")
            #expect(seen.contains("\"shown\":[],\"words\":0,\"playing\":0"), "\(address) \(seen)")
        }
    }

    /// A real video with a real ad, marked by viewers at 0:35 to 2:18.
    @Test(.enabled(if: live)) func skipsARealAd() async throws {
        let desk = Desk(), store = try desk.open(), player = desk.player(store)
        player.watch(URL(string: "https://www.youtube.com/watch?v=OT3_DNm09-I")!, title: nil)
        try await wait(60) { player.time > 1 }
        player.seek(to: 32)
        try await wait(30) { player.time > 130 }
        #expect(player.time < 150)
        player.stop()
    }

    @Test(.enabled(if: live)) func youTubeCanBeBrowsed() async throws {
        let desk = Desk(), store = try desk.open(), player = desk.player(store), page = desk.page()
        page.onVideo = { player.watch($0, title: $1, after: $2) }
        page.page.load(URLRequest(url: URL(string: "https://www.youtube.com/results?search_query=blender+open+movie")!))
        try await desk.look(store, player, "youtube", place: .youTube, youTube: page, wait: 9)
    }

    @Test(.enabled(if: live)) func quittingMidwayPicksUpAgain() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let first = try desk.open()
        first.choose(.audio)
        first.add("https://youtu.be/aqz-KE-bpKQ")
        first.downloadReady()
        try await wait(30) { first.progress[first.items[0].id] != nil || first.items[0].isSaved }
        first.quit()
        try await Task.sleep(for: .seconds(1))
        let second = try desk.open()
        try await wait(60) { second.items[0].isSaved }
    }

    @Test(.enabled(if: live)) func stoppingPutsItBackAndLeavesNothingRunning() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open()
        store.choose(store.shared.format("video-2160"))
        store.add("https://youtu.be/aqz-KE-bpKQ")
        store.downloadReady()
        try await wait(30) { store.progress[store.items[0].id] != nil }
        store.stop(store.items[0].id)
        #expect(store.items.isEmpty)
        try await Task.sleep(for: .seconds(2))
        let left = try await Engine.run(URL(filePath: "/usr/bin/pgrep"), ["-f", desk.folder.lastPathComponent]) { _ in }
        #expect(left.output.isEmpty)
    }

    /// What comes of a playlist is said in the sheet he is looking at, and its button in the page turns until then.
    @Test func aPlaylistSaysWhatBecameOfIt() async throws {
        let desk = Desk(), engine = SlowLists(), real = try desk.open()
        let store = try Store(shared: real.shared, engine: engine, support: desk.folder.appending(path: "Support2"), shelf: desk.shelf, settings: desk.settings)
        let list = URL(string: "https://www.youtube.com/playlist?list=PLzH6n4zXuckpfMu_4Ff8E7Z1behQks5ba")!
        func ends() async throws { try await wait(5) { !store.readings.contains(where: \.isRunning) } }

        store.add(list.absoluteString, title: "Lectures")
        store.add(list.absoluteString, title: "Lectures")
        #expect(store.readings == [Reading(link: list, title: "Lectures")])
        let page = desk.page()
        page.page.loadHTMLString("<a href='https://www.youtube.com/playlist?list=PLzH6n4zXuckpfMu_4Ff8E7Z1behQks5ba' style='display:block;width:200px;height:100px'><img></a>", baseURL: URL(string: "https://www.youtube.com/"))
        func turns() async -> Bool? { try? await page.page.evaluateJavaScript("document.querySelector('.otium-save')?.classList.contains('busy')") as? Bool }
        try await until(10) { await turns() == false }
        page.beingRead = store.readings.map(\.link)
        try await until(5) { await turns() == true }
        page.beingRead = []
        try await until(5) { await turns() == false }

        await engine.answer(.failure(DownloadFailure(message: "YouTube asked to wait.", engineMayBeOld: false, log: "")))
        try await ends()
        #expect(store.readings.first?.result == .failed("YouTube asked to wait."))
        try await desk.look(store, nil, "playlist-failed")
        store.read(list)
        #expect(store.readings.first?.title == "Lectures" && store.readings.first?.isRunning == true)
        let videos = ["aqz-KE-bpKQ", "aircAruvnKk"].map { ListEntry(link: URL(string: "https://www.youtube.com/watch?v=\($0)")!, title: $0) }
        await engine.answer(.success(VideoList(title: nil, entries: videos)))
        try await ends()
        #expect(store.readings.first?.result == .found(2) && store.ready.count == 2)
        // Only what he ticks himself is chosen. A playlist he looks at and closes leaves nothing behind.
        #expect(store.picked.isEmpty)
        store.turn(URL(string: "https://www.youtube.com/watch?v=NxYEzbbpk-4")!, title: "His")
        #expect(store.picked.map(\.title) == ["His"])
        store.endChoosing()
        #expect(store.readings.isEmpty && store.ready.map(\.title) == ["His"])
        // Closed while it was still being read.
        store.read(list)
        store.endChoosing()
        await engine.answer(.success(VideoList(title: nil, entries: videos)))
        try await Task.sleep(for: .milliseconds(300))
        #expect(store.ready.map(\.title) == ["His"])
    }

    @Test(.enabled(if: live)) func aPlaylistBecomesItsVideos() async throws {
        let desk = Desk()
        let store = try desk.open()
        store.add("https://www.youtube.com/playlist?list=PLzH6n4zXuckpfMu_4Ff8E7Z1behQks5ba")
        try await wait(30) { !store.readings.contains(where: \.isRunning) }
        #expect(store.items.count == 11)
        try await desk.look(store, nil, "5-playlist", dark: true)
    }

    /// The buttons laid over YouTube's own pages: a video goes in and out of the basket, a playlist comes whole.
    @Test(.enabled(if: live)) func savingFromYouTubesOwnPages() async throws {
        let desk = Desk(), store = try desk.open(), player = desk.player(store), page = desk.page()
        func press(_ which: String) async throws { _ = try await page.page.evaluateJavaScript("void [...document.querySelectorAll('.otium-save')].find(b => b.offsetWidth && b.title === '\(which)').click()") }
        page.page.load(URLRequest(url: URL(string: "https://www.youtube.com/@3blue1brown/videos")!))
        try await desk.look(store, player, "youtube-buttons", place: .youTube, youTube: page, wait: 8)
        page.onKeep = { store.turn($0, title: $1) }
        try await press("Save")
        try await wait(5) { store.ready.count == 1 }
        #expect(store.ready[0].title?.isEmpty == false)
        page.kept = store.ready.compactMap(\.link).compactMap(Links.videoID)
        try await Task.sleep(for: .seconds(1))
        try await press("Leave out")
        try await wait(5) { store.ready.isEmpty }
        var list: URL?
        page.onList = { found, _ in list = found }
        page.page.load(URLRequest(url: URL(string: "https://www.youtube.com/@3blue1brown/playlists")!))
        try await Task.sleep(for: .seconds(6))
        try await press("Save this playlist")
        try await wait(5) { list != nil }
        store.add(try #require(list).absoluteString)
        try await wait(30) { !store.readings.contains(where: \.isRunning) }
        #expect(store.ready.count > 1)
        store.choose(store.shared.format("audio-m4a"), for: store.ready[0].id)
        try await desk.look(store, player, "youtube-basket", place: .youTube, youTube: page, wait: 3)
    }

    @Test(.enabled(if: live)) func qualityAndCaptionsWhileWatching() async throws {
        let desk = Desk(), store = try desk.open(), player = desk.player(store)
        player.watch(URL(string: "https://www.youtube.com/watch?v=aircAruvnKk")!, title: nil)
        try await wait(40) { player.time > 2 && player.choices.contains { $0.kind == .words } }
        #expect(player.qualities.contains(1080) && player.qualities.contains(360))
        let first = try #require(player.choices.first { $0.kind == .words })
        #expect(first.name.hasPrefix("English") || first.id.hasPrefix("youtube en"))
        player.choose(first.id, .words)
        player.set(quality: 360)
        try await wait(30) { player.said != nil && player.time > 6 }
        #expect(player.height ?? 0 <= 360)
        player.isOpen = true
        try await desk.look(store, player, "captions", wait: 3)
        player.set(quality: 1080)
        try await wait(40) { player.height == 1080 }
        // The next one starts with captions by itself.
        player.watch(URL(string: "https://www.youtube.com/watch?v=fNk_zzaMoSs")!, title: nil)
        try await wait(40) { player.said != nil }
        player.set(quality: nil)
        player.stop()
    }
}
