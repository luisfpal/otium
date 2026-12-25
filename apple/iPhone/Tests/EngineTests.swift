import AVFoundation
import OtiumCore
import XCTest
@testable import Otium

/// Real downloads inside the app, without the interface.
final class EngineTests: XCTestCase {
    override func setUpWithError() throws {
        try XCTSkipUnless(ProcessInfo.processInfo.environment["OTIUM_LIVE"] == "1", "asks YouTube for real videos")
    }

    private let short = URL(string: "https://www.youtube.com/watch?v=jNQXAC9IVRw")!

    private static func engine() throws -> PhoneEngine {
        let bundle = Bundle.main.resourceURL!
        let version = try String(contentsOf: bundle.appending(path: "yt-dlp.version"), encoding: .utf8).trimmingCharacters(in: .whitespacesAndNewlines)
        let update = EngineUpdate(bundled: bundle.appending(path: "yt-dlp.zip"), bundledVersion: version, folder: .temporaryDirectory.appending(path: "engine"))
        return PhoneEngine(shared: try Shared(folder: bundle.appending(path: "shared")), update: update)
    }

    func testSavesEveryFormat() async throws {
        let engine = try Self.engine()
        for format in engine.shared.formats where format.id != "video-2160" {
            let staging = URL.temporaryDirectory.appending(path: "test-\(format.id)"), began = Date.now
            defer { try? FileManager.default.removeItem(at: staging) }
            let file = try await engine.download(short, as: format, staging: staging) { _ in }
            let asset = AVURLAsset(url: file)
            let length = try await asset.load(.duration).seconds, tracks = try await asset.load(.tracks).count
            print("LAP \(format.id) \(String(format: "%.1f", Date.now.timeIntervalSince(began))) s, \(file.lastPathComponent), \(length), tracks \(tracks)")
            XCTAssertEqual(file.pathExtension, format.extension)
            XCTAssertEqual(length, 19, accuracy: 0.6)
            XCTAssertEqual(tracks, format.kind == .video ? 2 : 1)
        }
    }

    func testReadsAPlaylistAndExplainsWhatIsGone() async throws {
        let engine = try Self.engine()
        let list = try await engine.entries(of: URL(string: "https://www.youtube.com/playlist?list=PLzH6n4zXuckpfMu_4Ff8E7Z1behQks5ba")!)
        XCTAssertGreaterThan(list.entries.count, 3)
        do {
            _ = try await engine.stream(URL(string: "https://www.youtube.com/watch?v=aaaaaaaaaaa")!)
            XCTFail("there is no such video")
        } catch let failure as DownloadFailure {
            print("LAP", failure.message)
            XCTAssertFalse(failure.message.isEmpty)
        }
    }

    func testStopsWhenAsked() async throws {
        let engine = try Self.engine()
        let staging = URL.temporaryDirectory.appending(path: "test-stop")
        let task = Task { try await engine.download(URL(string: "https://www.youtube.com/watch?v=aqz-KE-bpKQ")!, as: engine.shared.format("video-1080"), staging: staging) { _ in } }
        try await Task.sleep(for: .seconds(6))
        let began = Date.now
        task.cancel()
        do { _ = try await task.value; XCTFail("it went on") } catch is CancellationError {}
        XCTAssertLessThan(Date.now.timeIntervalSince(began), 3)
        try? FileManager.default.removeItem(at: staging)
    }
}
