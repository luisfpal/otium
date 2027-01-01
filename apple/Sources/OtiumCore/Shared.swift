import Foundation

/// The files in `shared/`, which the Android app reads too.
public struct Shared: Sendable {
    public let common: [String]
    public let list: [String]
    /// Ways to ask for a video to watch now, the fastest first.
    public let stream: [[String]]
    public let formats: [Format]
    /// What Apple's own framework can join, which is less than ffmpeg can.
    private let iphone: [String: [String]]
    public let failures: Failures
    public let ads: Ads

    public init(folder: URL) throws {
        let decoder = JSONDecoder()
        let file = try decoder.decode(FormatsFile.self, from: Data(contentsOf: folder.appending(path: "formats.json")))
        common = file.common
        list = file.list
        let plugins = folder.appending(path: "plugins").path(percentEncoded: false)
        stream = file.stream.map { $0.map { $0.replacing("{plugins}", with: plugins) } }
        formats = file.formats
        iphone = file.iphone
        ads = try Ads(folder: folder)
        failures = try decoder.decode(Failures.self, from: Data(contentsOf: folder.appending(path: "failures.json")))
    }

    public func format(_ id: String) -> Format {
        formats.first { $0.id == id } ?? formats[0]
    }

    public func iphoneArguments(_ format: Format) -> [String] { common + format.args + (iphone[format.kind.rawValue] ?? []) }

    public func formats(of kind: Format.Kind) -> [Format] {
        formats.filter { $0.kind == kind }
    }

    private struct FormatsFile: Decodable {
        let common: [String]
        let list: [String]
        let stream: [[String]]
        let formats: [Format]
        let iphone: [String: [String]]
    }
}

public struct Format: Decodable, Identifiable, Hashable, Sendable {
    public enum Kind: String, Codable, Sendable, CaseIterable { case video, audio }
    public let id: String
    public let kind: Kind
    public let label: String
    public let `extension`: String
    public let args: [String]
}

public struct Failures: Decodable, Sendable {
    struct Known: Decodable, Sendable {
        let match: [String]
        let say: String
        let onPage: Bool?
    }
    public let nothingSaved: String
    let unknown: String
    let known: [Known]

    public func explain(_ log: String) -> DownloadFailure {
        let text = log.lowercased()
        if let hit = known.first(where: { $0.match.contains { text.contains($0) } }) {
            return DownloadFailure(message: hit.say, engineMayBeOld: false, log: log, isForPage: hit.onPage ?? false)
        }
        return DownloadFailure(message: unknown, engineMayBeOld: true, log: log)
    }
}

public struct DownloadFailure: Error, Equatable, Sendable {
    public let message: String
    public let engineMayBeOld: Bool
    public let log: String
    /// YouTube refuses the app, and its own page still plays the video.
    public let isForPage: Bool

    public init(message: String, engineMayBeOld: Bool, log: String, isForPage: Bool = false) {
        self.message = message
        self.engineMayBeOld = engineMayBeOld
        self.log = log
        self.isForPage = isForPage
    }
}
