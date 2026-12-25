import AVFoundation
import Foundation
import OtiumCore
import Testing
@testable import OtiumUI

/// What the iPhone does without ffmpeg, checked on the Mac with ffmpeg.
@MainActor @Suite(.serialized) struct JoinTests {
    private let desk = Desk()
    private var tags: Tags { Tags(title: "Título, 夜 & day", artist: "Someone", link: "https://youtu.be/x", cover: try? Data(contentsOf: cover)) }
    private var cover: URL { desk.folder.appending(path: "cover.jpg") }

    private func make(_ name: String, _ arguments: [String]) async throws -> URL {
        try FileManager.default.createDirectory(at: desk.folder, withIntermediateDirectories: true)
        let file = desk.folder.appending(path: name)
        let run = try await Engine.run(root.appending(path: "vendor/ffmpeg"), ["-loglevel", "error", "-y"] + arguments + [file.path(percentEncoded: false)]) { _ in }
        try #require(run.status == 0, "\(run.errors)")
        return file
    }

    private func parts() async throws -> (picture: URL, sound: URL) {
        _ = try await make("cover.jpg", ["-f", "lavfi", "-i", "testsrc2=size=320x180", "-frames:v", "1"])
        // As YouTube sends them: in fragments.
        let fragments = ["-movflags", "frag_keyframe+empty_moov+default_base_moof"]
        return (try await make("p.mp4", ["-f", "lavfi", "-i", "testsrc2=size=640x360:rate=24", "-t", "20", "-c:v", "h264_videotoolbox"] + fragments),
                try await make("s.m4a", ["-f", "lavfi", "-i", "sine=440:r=44100", "-ac", "2", "-t", "20", "-c:a", "aac"] + fragments))
    }

    private func decodes(_ file: URL) async throws {
        let run = try await Engine.run(root.appending(path: "vendor/ffmpeg"), ["-v", "error", "-i", file.path(percentEncoded: false), "-f", "null", "-"]) { _ in }
        #expect(run.status == 0 && run.errors.isEmpty)
    }

    private func says(_ file: URL, _ seconds: Double) async throws {
        let asset = AVURLAsset(url: file)
        #expect(abs(try await asset.load(.duration).seconds - seconds) < 0.2)
        let words = try await asset.load(.commonMetadata) + asset.load(.metadata)
        #expect(try await AVMetadataItem.metadataItems(from: words, filteredByIdentifier: .commonIdentifierTitle).first?.load(.stringValue) == tags.title)
        var lines: [String?] = []
        for word in words { lines.append(try? await word.load(.stringValue)) }
        #expect(lines.contains("Someone"))
        #expect(try await AVMetadataItem.metadataItems(from: words, filteredByIdentifier: .commonIdentifierArtwork).first?.load(.dataValue) == tags.cover)
    }

    @Test func pictureAndSoundBecomeOneVideo() async throws {
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let (picture, sound) = try await parts(), file = desk.folder.appending(path: "whole.mp4")
        try await Join.copy([picture, sound], to: file, as: .mp4, tags: tags)
        try await decodes(file)
        try await says(file, 20)
        #expect(try await AVURLAsset(url: file).load(.tracks).count == 2)
    }

    @Test func soundBecomesASong() async throws {
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let (_, sound) = try await parts()
        let song = desk.folder.appending(path: "song.m4a"), mp3 = desk.folder.appending(path: "song.mp3")
        try await Join.copy([sound], to: song, as: .m4a, tags: tags)
        try await decodes(song)
        try await says(song, 20)
        try await Join.mp3(sound, to: mp3, tags: tags)
        try await decodes(mp3)
        try await says(mp3, 20)
    }
}
