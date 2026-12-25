import Foundation
import OtiumCore
import OtiumUI

/// yt-dlp inside the app, and Apple's framework where the Mac uses ffmpeg.
struct PhoneEngine: MediaEngine {
    let shared: Shared
    let update: EngineUpdate
    private let bundle = Bundle.main.resourceURL!

    private func python() async throws -> PythonEngine {
        let tool = await update.current().tool
        _ = try await Task.detached { [bundle] in
            try PythonEngine.shared.start(home: bundle.appending(path: "python"), code: bundle, ytdlp: tool)
        }.value
        return .shared
    }

    private func ask(_ function: String, _ request: [String: Any], onLine: @escaping @Sendable (String) -> Void = { _ in }) async throws -> Data {
        do { return Data(try await python().ask(function, request, onLine: onLine).utf8) } catch let failure as DownloadFailure where failure.message.isEmpty {
            throw shared.failures.explain(failure.log)
        }
    }

    private struct Saved: Decodable {
        struct Part: Decodable { let file: String }
        let parts: [Part]
        let title: String
        let name: String
        let channel: String?
        let artist: String?
        let link: String?
        let cover: URL?
    }

    func download(_ link: URL, as format: Format, staging: URL, onLine: @escaping @Sendable (OutputLine) -> Void) async throws -> URL {
        try FileManager.default.createDirectory(at: staging, withIntermediateDirectories: true)
        let request: [String: Any] = ["link": link.absoluteString, "staging": staging.path(percentEncoded: false), "arguments": shared.iphoneArguments(format)]
        let answer = try await ask("download", request) { line in if let parsed = OutputLine(line) { onLine(parsed) } }
        let saved = try JSONDecoder().decode(Saved.self, from: answer)
        let parts = saved.parts.map { URL(filePath: $0.file) }
        let file = staging.appending(path: (saved.name as NSString).deletingPathExtension + "." + format.extension)
        let tags = Tags(title: saved.title, artist: saved.artist ?? saved.channel, link: saved.link, cover: await cover(saved.cover))
        do {
            switch format.id {
            case "audio-mp3": try await Join.mp3(parts[0], to: file, tags: tags)
            case "audio-m4a": try await Join.copy(parts, to: file, as: .m4a, tags: tags)
            default: try await Join.copy(parts, to: file, as: .mp4, tags: tags)
            }
        } catch is CancellationError { throw CancellationError() } catch {
            throw DownloadFailure(message: shared.failures.nothingSaved, engineMayBeOld: false, log: "\(error)")
        }
        return file
    }

    private func cover(_ address: URL?) async -> Data? {
        guard let address, let (data, response) = try? await URLSession.shared.data(from: address), (response as? HTTPURLResponse)?.statusCode == 200 else { return nil }
        return data.starts(with: [0xFF, 0xD8]) ? data : nil
    }

    func entries(of list: URL) async throws -> VideoList {
        try EngineAnswer.entries(await ask("entries", ["link": list.absoluteString, "arguments": shared.list]))
    }

    func stream(_ link: URL) async throws -> OtiumCore.Stream {
        var last: any Error = shared.failures.explain("")
        for arguments in shared.stream {
            do {
                if let stream = try EngineAnswer.stream(await ask("stream", ["link": link.absoluteString, "arguments": arguments])) { return stream }
            } catch is CancellationError { throw CancellationError() } catch { last = error }
        }
        throw last
    }

    func update() async throws -> Bool {
        guard try await update.run() else { return false }
        try await python().load(await update.current().tool)
        return true
    }
}
