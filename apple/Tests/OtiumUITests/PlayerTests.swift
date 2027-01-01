import Foundation
import OtiumCore
import Testing
@testable import OtiumUI

private let live = ProcessInfo.processInfo.environment["OTIUM_LIVE"] == "1"

@MainActor @Suite(.serialized) struct PlayerTests {
    @Test(arguments: ["a.mp4", "a.mov", "a.m4a", "a.mp3", "a.wav", "a.flac", "a.mkv", "a.webm", "a.avi", "a.ogg", "a.wma"])
    func playsEveryKindOfFileToItsEnd(_ name: String) async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let items = store.add(files: try await desk.media([name, "z.m4a"], seconds: 4))
        #expect(items.count == 2)
        player.play(items[0], among: items)
        try await wait(8) { player.time > 0.5 && player.isPlaying && player.length > 0 }
        #expect(player.failure == nil && abs(player.length - 4) < 0.3)
        try await wait(8) { player.now?.id == items[1].id }
        player.stop()
    }

    @Test func pausesSeeksChangesSpeedAndSkips() async throws {
        for name in ["a.mp4", "a.mkv"] {
            let desk = Desk()
            defer { try? FileManager.default.removeItem(at: desk.folder) }
            let store = try desk.open(), player = desk.player(store)
            let items = store.add(files: try await desk.media([name], seconds: 60))
            player.play(items[0], among: items)
            try await wait(8) { player.time > 0.3 }
            player.pause()
            try await wait(3) { !player.isPlaying }
            let place = player.time
            try await Task.sleep(for: .milliseconds(600))
            #expect(abs(player.time - place) < 0.3, "\(name)")
            player.seek(to: 30)
            player.play()
            try await wait(5) { player.time > 30.3 && player.time < 33 }
            player.set(speed: 2)
            let from = player.time, began = Date.now
            try await Task.sleep(for: .seconds(2))
            let ratio = (player.time - from) / Date.now.timeIntervalSince(began)
            #expect(ratio > 1.3 && ratio < 2.5, "\(name) ran at \(ratio)")
            player.set(speed: 1)
            player.stop()
        }
    }

    @Test func repeatsOneForAsLongAsHeSleeps() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let items = store.add(files: try await desk.media(["a.m4a", "b.ogg"], seconds: 4))
        for item in items {
            player.play(item, among: items)
            while player.queue.repeat != .one { player.turnRepeat() }
            var turns = 0, last = 0.0
            try await wait(20) {
                if player.time < last - 0.3 { turns += 1 }
                last = player.time
                return turns >= 2
            }
            #expect(player.now?.id == item.id)
        }
        player.stop()
    }

    @Test func theNextVideoPlaysByItselfUntilNobodyIsThere() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let items = store.add(files: try await desk.media(["a.mp4", "b.mp4", "c.mp4", "d.mp4"], seconds: 2))
        // Saved ones, so that YouTube is not asked.
        let films = items.enumerated().map { Film(link: URL(string: "https://www.youtube.com/watch?v=aaaaaaaaaa\($0)")!, title: "\($0)") }
        for (item, film) in zip(items, films) { store.change(item.id) { $0.link = film.link } }
        player.quiet = { 0 }
        player.watch(films[0].link, title: "0", after: [films[1], films[2]])
        player.isOpen = false
        try await wait(8) { player.now?.id == items[1].id }
        #expect(!player.isOpen && player.hasNext && player.hasPrevious)
        // Nobody touched anything for hours: it asks, between two videos, and goes on where it was.
        player.quiet = { 5 * 3600 }
        try await wait(8) { player.asks }
        #expect(!player.isPlaying && player.now?.id == items[1].id)
        player.play()
        try await wait(5) { player.now?.id == items[2].id && !player.asks }
        // After the last one comes what YouTube would play, and nothing when he turned that off.
        player.suggest = { _ in films[3].link }
        player.goOn(false)
        try await wait(8) { !player.isPlaying && player.time < 0.5 }
        #expect(player.now?.id == items[2].id)
        player.goOn(true)
        player.next()
        try await wait(5) { player.now?.id == items[3].id }
        #expect(player.films.count == 4 && player.at == 3)
        player.play(items[0], among: items)
        #expect(player.films.isEmpty)
        player.stop()
    }

    @Test func aSongOnRepeatLeavesYouTubeAlone() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let items = store.add(files: try await desk.media(["song.m4a", "a.mp4", "b.mp4"], seconds: 2))
        let films = [1, 2].map { Film(link: URL(string: "https://www.youtube.com/watch?v=aaaaaaaaaa\($0)")!, title: "\($0)") }
        for (item, film) in zip(items.dropFirst(), films) { store.change(item.id) { $0.link = film.link } }
        player.play(items[0], among: items)
        while player.queue.repeat != .one { player.turnRepeat() }
        player.set(speed: 1.5)
        player.quiet = { 0 }
        player.watch(films[0].link, title: "1", after: [films[1]])
        #expect(player.queue.repeat == .off && player.speed == 1)
        // On repeat it goes round too, though another waits behind it and may play by itself.
        player.turnRepeat()
        for _ in 0..<2 {
            try await wait(8) { player.time > 1 }
            try await wait(8) { player.time < 0.9 }
            #expect(player.now?.id == items[1].id && player.queue.repeat == .one && player.at == 0)
        }
        player.turnRepeat()
        try await wait(8) { player.now?.id == items[2].id }
        // The other way round: YouTube repeats, his library does not.
        player.turnRepeat()
        player.play(items[0], among: items)
        #expect(player.queue.repeat == .one)
        player.turnRepeat()
        player.watch(films[0].link, title: "1", after: [films[1]])
        #expect(player.queue.repeat == .one)
        player.turnRepeat()
        player.play(items[0], among: items)
        #expect(player.queue.repeat == .off)
        while player.queue.repeat != .one { player.turnRepeat() }
        player.play(items[0], among: items)
        #expect(player.queue.repeat == .one && player.speed == 1.5)
        player.stop()
    }

    @Test func eachOneIsWhereHeLeftIt() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let items = store.add(files: try await desk.media(["a.m4a", "b.m4a"], seconds: 120))
        player.play(items[0], among: items)
        try await wait(5) { player.length > 100 && player.time > 0.1 }
        player.seek(to: 60)
        try await wait(5) { player.time > 60.2 }
        player.next()
        #expect(player.now?.id == items[1].id)
        try await wait(5) { player.length > 100 && player.time > 0.1 }
        #expect(player.time < 10)
        player.seek(to: 40)
        try await wait(5) { player.time > 40.2 }
        player.play(items[0], among: items)
        try await wait(5) { player.time > 60 && player.time < 70 }
        player.play(items[1], among: items)
        try await wait(5) { player.time > 40 && player.time < 50 }
        player.seek(to: 1)
        player.previous()
        #expect(player.now?.id == items[0].id)
        try await wait(5) { player.time > 60 && player.time < 75 }
        player.stop()
    }

    @Test func theSleepTimerStopsIt() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let items = store.add(files: try await desk.media(["a.m4a", "b.m4a"], seconds: 2))
        player.play(items[0], among: items)
        player.set(sleep: .endOfThis)
        try await wait(5) { player.isPlaying }
        try await wait(6) { !player.isPlaying && player.sleep == nil }
        #expect(player.now?.id == items[0].id)

        while player.queue.repeat != .one { player.turnRepeat() }
        player.play()
        player.set(sleep: .at(.now.addingTimeInterval(3)))
        try await wait(3) { player.isPlaying }
        // Between two rounds of a repeated song nothing plays either, so the timer itself is asked.
        try await wait(6) { player.sleep == nil }
        // The engine reports the pause a moment later; it must stay so.
        try await wait(3) { !player.isPlaying }
        try await Task.sleep(for: .milliseconds(600))
        #expect(!player.isPlaying)
        player.stop()
    }

    @Test func aLongVideoReopensWhereHeLeftIt() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let items = store.add(files: try await desk.media(["long.m4a"], seconds: 1200))
        player.play(items[0], among: items)
        try await wait(5) { player.length > 1000 }
        player.seek(to: 700)
        try await wait(5) { player.time > 700.3 }
        player.stop()

        let again = try desk.open(), second = desk.player(again)
        second.play(again.items[0], among: again.items)
        try await wait(5) { second.time > 699 && second.time < 706 }
        second.stop()
    }

    /// He closes Otium in the middle of a song, and opens it again.
    @Test func whatPlayedIsThereAgainAtTheSameSecond() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let items = store.add(files: try await desk.media(["a.m4a", "b.m4a"], seconds: 60))
        player.play(items[0], among: items)
        try await wait(5) { player.length > 50 }
        player.seek(to: 30)
        try await wait(5) { player.time > 30.3 }
        player.pause()
        player.keepPlace()

        let later = try desk.open(), second = desk.player(later)
        #expect(second.now?.title == items[0].title && !second.isPlaying && abs(second.time - player.time) < 0.5 && second.hasNext)
        second.show()
        try await wait(5) { second.isPlaying && second.time > 30.3 && second.time < 35 }
        // Skipped, it keeps his place, and the next one starts at its start.
        second.next()
        try await wait(5) { second.now?.id == items[1].id && second.isPlaying && second.time < 5 }
        #expect((later.item(items[0].id)?.position ?? 0) > 29)
        // Closed by himself, it does not come back.
        second.stop()
        #expect(desk.player(try desk.open()).now == nil)
    }

    @Test func aVideoFromYouTubeIsThereAgain() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let link = "https://www.youtube.com/watch?v=aqz-KE-bpKQ"
        desk.settings.set(Data(#"{"now":{"link":"\#(link)","title":"Bunny","kind":"video"},"queue":{"repeat":"off","isShuffled":false,"seen":[],"order":[]},"time":200,"length":635}"#.utf8), forKey: "last")
        let player = desk.player(try desk.open())
        #expect(player.now?.title == "Bunny" && player.time == 200 && !player.isOpen)
        player.seek(to: 300)
        player.play()
        #expect(player.isOpen && player.isWaiting && (desk.settings.dictionary(forKey: "places") as? [String: Double])?["aqz-KE-bpKQ"] == 300)
        player.stop()
    }

    @Test func renamingAndDeletingWhatPlaysNeverStopsTheRest() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let items = store.add(files: try await desk.media(["a.m4a", "b.m4a", "c.m4a"], seconds: 2))
        player.play(items[0], among: items)
        try await wait(5) { player.isPlaying }
        store.rename(items[0].id, to: "Mine / now")
        #expect(player.now?.title == "Mine / now")
        store.remove([items[1].id])
        try await wait(8) { player.now?.id == items[2].id }
        store.remove([items[2].id])
        #expect(player.now == nil)
    }

    @Test func deletingCanBeTakenBackAndRemovingHolds() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open()
        _ = try desk.shelf.add(try await desk.media(["a.m4a"], seconds: 1)[0], title: "Mine", kind: .audio)
        store.look()
        let mine = store.items[0], file = mine.file!
        let others = store.add(files: try await desk.media(["b.m4a", "c.m4a"], seconds: 1))
        let list = store.addPlaylist("Night", with: [mine.id] + others.map(\.id)), order = store.items.map(\.id)
        func isThere() -> Bool { FileManager.default.fileExists(atPath: file.path(percentEncoded: false)) }
        store.discard([mine.id], withFiles: true)
        #expect(store.items.count == 2 && store.playlists[0].items.count == 2 && !isThere())
        store.undo?()
        #expect(store.items.map(\.id) == order && store.playlists[0].items == list.items && isThere() && store.notice == nil)
        store.remove(playlist: list.id)
        store.undo?()
        #expect(store.playlists.map(\.name) == ["Night"])
        store.discard([mine.id], withFiles: false)
        let again = try desk.open()
        #expect(isThere() && !again.items.contains { $0.title == "Mine" })
    }

    @Test func playlistsHoldSongsAndVideosTogether() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open()
        let items = store.add(files: try await desk.media(["a.mp4", "b.m4a", "c.mkv"], seconds: 1))
        #expect(items.map(\.kind) == [.video, .audio, .video])
        let list = store.addPlaylist("Night", with: [items[1].id, items[0].id])
        #expect(store.addPlaylist("Night").name == "Night 2")
        store.put([items[2].id, items[0].id], in: list.id)
        store.move(in: list.id, from: [2], to: 0)
        store.remove([items[1].id])
        let again = try desk.open()
        #expect(again.items(in: again.playlists[0]).map(\.title) == ["c", "a"])
        #expect(FileManager.default.fileExists(atPath: items[1].file!.path(percentEncoded: false)))
    }

    @Test func filesOfEveryKindShowTheirLengthAndAPicture() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open()
        let items = store.add(files: try await desk.media(["a.mkv", "b.avi", "c.mp4", "d.ogg"], seconds: 4))
        try? await wait(5) { store.items.allSatisfy { $0.seconds == 4 } }
        #expect(store.items.map { "\($0.title ?? "") \($0.seconds ?? 0)" } == ["a 4", "b 4", "c 4", "d 4"])
        for item in items.prefix(3) { #expect(await store.covers.cover(of: item) != nil, "\(item.title ?? "")") }
    }

    @Test func subtitlesBesideAVideoAreRead() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let files = try await desk.media(["film.mp4"], seconds: 10)
        try "1\n00:00:00,000 --> 00:00:09,000\nGood evening\n".write(to: files[0].deletingPathExtension().appendingPathExtension("srt"), atomically: true, encoding: .utf8)
        let items = store.add(files: files)
        player.play(items[0], among: items)
        async let _ = try desk.look(store, player, "subtitles", wait: 3)
        try await wait(6) { player.choices.contains { $0.kind == .words } }
        try await Task.sleep(for: .seconds(3))
        player.stop()
    }

    @Test func theSameFileIsNotAddedTwice() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open()
        let files = try await desk.media(["a.m4a"], seconds: 1)
        store.add(files: files)
        store.add(files: [files[0].deletingLastPathComponent()])
        #expect(store.items.count == 1)
    }

    @Test(.enabled(if: live)) func watchesYouTubeWithoutSavingIt() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let began = Date.now
        player.watch(URL(string: "https://www.youtube.com/watch?v=aqz-KE-bpKQ")!, title: nil)
        try await wait(20) { player.time > 0.2 }
        print("LAP from tap to picture: \(Date.now.timeIntervalSince(began))")
        #expect(player.now?.channel == "Blender" && player.length > 600)
        player.seek(to: 60)
        try await wait(10) { player.time > 60.5 }
        try await desk.look(store, player, "youtube-playing")
        try await desk.look(store, player, "youtube-playing-tall", size: NSSize(width: 640, height: 900))
        player.pause()
        store.save(player.now!.link!, title: player.now?.title, channel: player.now?.channel, as: store.shared.format("audio-m4a"))
        try await wait(60) { store.items[0].file != nil }
        player.stop()
    }

    /// Straight from YouTube, to its real end: round again on repeat, and on to the next one without.
    @Test(.enabled(if: live)) func aVideoOnYouTubeRepeats() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let player = desk.player(try desk.open())
        let links = ["jNQXAC9IVRw", "aqz-KE-bpKQ"].map { URL(string: "https://www.youtube.com/watch?v=\($0)")! }
        player.quiet = { 0 }
        player.watch(links[0], title: "First", after: [Film(link: links[1], title: "Second")])
        player.turnRepeat()
        for _ in 0..<2 {
            try await wait(25) { player.time > 1 && player.length > 15 }
            player.seek(to: player.length - 2)
            try await wait(10) { player.time > 16 }
            try await wait(15) { player.time > 0.3 && player.time < 5 && player.isPlaying }
            #expect(player.now?.link == links[0] && player.at == 0)
        }
        player.turnRepeat()
        player.seek(to: player.length - 2)
        try await wait(25) { player.now?.link == links[1] && player.time > 0.3 }
        player.stop()
    }

    @Test(.enabled(if: live)) func aVideoThatDoesNotExistSaysSo() async throws {
        let store = try Desk().open(), player = Desk().player(store)
        player.watch(URL(string: "https://www.youtube.com/watch?v=aaaaaaaaaaa")!, title: "Gone")
        try await wait(25) { player.failure != nil }
        #expect(!player.isWaiting && player.isOpen)
        player.stop()
    }
}
