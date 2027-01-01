import Foundation

public struct ListEntry: Sendable, Equatable {
    public let link: URL
    public let title: String?
    public let channel: String?
    public let seconds: Int?
    public init(link: URL, title: String?, channel: String? = nil, seconds: Int? = nil) {
        self.link = link; self.title = title; self.channel = channel; self.seconds = seconds
    }
}

/// A video as it can be watched now, without saving it.
public struct Stream: Sendable, Equatable {
    public let address: URL
    public let title: String
    public let channel: String?
    public let seconds: Int?
    public let isLive: Bool
    /// Heights of the picture he can choose from, the largest first.
    public var qualities: [Int] = []
    /// The language that is spoken comes first.
    public var captions: [Caption] = []
}

/// A playlist or channel with its videos.
public struct VideoList: Sendable, Equatable {
    public let title: String?
    public let entries: [ListEntry]
    public init(title: String?, entries: [ListEntry]) { self.title = title; self.entries = entries }
}

/// What the interface asks of yt-dlp. The Mac runs it as a program, the iPhone inside the app.
public protocol MediaEngine: Sendable {
    /// Saves into `staging`, which may hold a partial file from before, and returns the finished file.
    func download(_ link: URL, as format: Format, staging: URL, onLine: @escaping @Sendable (OutputLine) -> Void) async throws -> URL
    /// The videos of a playlist or channel, without downloading them.
    func entries(of list: URL) async throws -> VideoList
    func stream(_ link: URL) async throws -> Stream
    /// Returns true when a newer yt-dlp was installed.
    func update() async throws -> Bool
}

/// The parts of yt-dlp's JSON the app reads.
public enum EngineAnswer {
    public static func entries(_ json: Data) throws -> VideoList {
        func flatten(_ node: Node) -> [ListEntry] {
            if let children = node.entries { return children.flatMap(flatten) }
            guard let link = node.url.flatMap({ Links.find(in: $0).first }), !Links.isList(link) else { return [] }
            return [ListEntry(link: link, title: node.title, channel: node.channel, seconds: node.duration.map { Int($0) })]
        }
        let node = try JSONDecoder().decode(Node.self, from: json)
        return VideoList(title: node.title, entries: flatten(node))
    }

    /// The address that carries every quality at once, so the player follows the connection.
    public static func stream(_ json: Data) throws -> Stream? {
        let node = try JSONDecoder().decode(Node.self, from: json)
        let whole = node.formats?.filter { $0.manifest_url?.path().contains("hls") == true } ?? []
        guard let address = whole.first?.manifest_url
                ?? node.formats?.last(where: { $0.vcodec != "none" && $0.acodec != "none" })?.url else { return nil }
        let pictures = whole.isEmpty ? [] : node.formats?.filter { $0.vcodec != "none" } ?? []
        return Stream(address: address, title: node.title ?? "YouTube", channel: node.channel, seconds: node.duration.map { Int($0) }, isLive: node.is_live ?? false,
            qualities: Set(pictures.compactMap(\.height)).sorted(by: >), captions: captions(node))
    }

    /// What people wrote, and what YouTube heard in the language that is spoken. Its translations of that are left out.
    private static func captions(_ node: Node) -> [Caption] {
        func read(_ tracks: [String: [Track]]?, _ isAutomatic: Bool) -> [Caption] {
            (tracks ?? [:]).compactMap { code, forms in
                guard code != "live_chat", let form = forms.first(where: { $0.ext == "json3" }) else { return nil }
                return Caption(language: isAutomatic ? String(code.dropLast(5)) : code, name: form.name, address: form.url, isAutomatic: isAutomatic)
            }
        }
        let heard = read(node.automatic_captions?.filter { $0.key.hasSuffix("-orig") }, true)
        let spoken = node.language ?? (heard.count == 1 ? heard[0].language : nil)
        return Caption.sort(read(node.subtitles, false), heard: heard, spoken: spoken)
    }

    private struct Track: Decodable {
        let ext: String
        let url: URL
        let name: String?
    }

    private struct Node: Decodable {
        let language: String?
        let subtitles: [String: [Track]]?
        let automatic_captions: [String: [Track]]?
        let url: String?
        let title: String?
        let channel: String?
        let duration: Double?
        let is_live: Bool?
        let entries: [Node]?
        let formats: [Part]?
    }

    private struct Part: Decodable {
        let url: URL?
        let manifest_url: URL?
        let vcodec: String?
        let acodec: String?
        let height: Int?
    }
}
