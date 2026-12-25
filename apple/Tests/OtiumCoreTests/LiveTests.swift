import Foundation
import Testing
@testable import OtiumCore

let live = ProcessInfo.processInfo.environment["OTIUM_LIVE"] == "1"
let vendor = root.appending(path: "vendor")
let engine = Engine(
    tools: .init(quickjs: vendor.appending(path: "qjs"), ffmpeg: vendor.appending(path: "ffmpeg")),
    shared: shared,
    update: EngineUpdate(bundled: vendor.appending(path: "yt-dlp/yt-dlp_macos"), bundledVersion: "9999", folder: vendor.appending(path: "none"))
)
/// A 53 second Computerphile clip: short, public, with picture and sound.
let clip = URL(string: "https://www.youtube.com/watch?v=NxYEzbbpk-4")!

@Suite(.enabled(if: live)) struct LiveDownloads {
    @Test(arguments: shared.formats)
    func savesAPlayableFile(_ format: Format) async throws {
        let staging = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: staging) }
        let file = try await engine.download(clip, as: format, staging: staging) { _ in }
        #expect(file.pathExtension == format.extension)

        let probe = try await Engine.run(vendor.appending(path: "ffmpeg"), ["-hide_banner", "-i", file.path(percentEncoded: false)]) { _ in }
        #expect(probe.errors.contains("Audio: \(format.id == "audio-mp3" ? "mp3" : "aac")"))
        #expect(probe.errors.contains("stereo") || probe.errors.contains("mono"))
        #expect(probe.errors.contains("attached pic"))
        #expect(probe.errors.contains("Video: h264") || probe.errors.contains("Video: av1") || format.kind == .audio)
    }

    @Test func aVideoCanBeWatchedWithoutSavingIt() async throws {
        let stream = try await engine.stream(clip)
        #expect(stream.channel == "Computerphile" && stream.seconds == 53 && stream.address.path().contains("hls"))
    }

    @Test func listsAPlaylist() async throws {
        let list = URL(string: "https://www.youtube.com/playlist?list=PLzH6n4zXuckpfMu_4Ff8E7Z1behQks5ba")!
        #expect(try await engine.entries(of: list).entries.count == 11)
    }

    @Test func anOldEngineReplacesItselfAndTheNewOneStarts() async throws {
        let folder = try temporaryFolder()
        defer { try? FileManager.default.removeItem(at: folder) }
        let update = EngineUpdate(bundled: vendor, bundledVersion: "2000.01.01", folder: folder)
        #expect(try await update.run())
        let fresh = await update.current()
        #expect(try await Engine.run(fresh.tool, ["--version"]) { _ in }.output == [fresh.version])
        #expect(try await update.run() == false)
    }

    @Test func explainsAMissingVideo() async throws {
        let missing = URL(string: "https://www.youtube.com/watch?v=aaaaaaaaaaa")!
        await #expect(throws: DownloadFailure.self) {
            try await engine.download(missing, as: shared.formats[0], staging: try temporaryFolder()) { _ in }
        }
    }

    @Test func namesAVideoAtOnce() async {
        #expect(await Titles.fetch(clip)?.author_name == "Computerphile")
    }
}
