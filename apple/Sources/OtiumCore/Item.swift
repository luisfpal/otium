import Foundation

/// One thing in the list: a file he has, or one on its way.
public struct Item: Codable, Identifiable, Equatable, Sendable {
    public enum State: Codable, Equatable, Sendable {
        case ready
        case waiting
        case saving
        case saved(file: URL, bytes: Int64)
        case failed(message: String)
    }

    public let id: UUID
    /// The YouTube address. A file he added himself has none.
    public var link: URL?
    public var title: String?
    public var channel: String?
    public var seconds: Int?
    /// Empty for a file he added himself.
    public var formatID: String
    public var kind: Format.Kind
    public var state: State
    /// Where he left it, in seconds.
    public var position: Double
    /// He chose the title himself, so YouTube's never replaces it.
    public var isRenamed = false
    /// The ads inside it, kept so they are skipped without a connection too.
    public var ads: [Ad]?
    /// He chose this video himself. One that came with a whole playlist waits only while the save sheet is open.
    public var isPicked = false

    public init(link: URL, title: String? = nil, channel: String? = nil, seconds: Int? = nil, format: Format) {
        id = UUID()
        self.link = link
        self.title = title
        self.channel = channel
        self.seconds = seconds
        formatID = format.id
        kind = format.kind
        state = .ready
        position = 0
    }

    public init(file: URL, bytes: Int64, kind: Format.Kind) {
        id = UUID()
        link = nil
        title = file.deletingPathExtension().lastPathComponent
        formatID = ""
        self.kind = kind
        state = .saved(file: file, bytes: bytes)
        position = 0
    }

    /// Reads lists written before the app could play, which had neither kind nor position.
    public init(from decoder: any Decoder) throws {
        let box = try decoder.container(keyedBy: CodingKeys.self)
        id = try box.decode(UUID.self, forKey: .id)
        link = try box.decodeIfPresent(URL.self, forKey: .link)
        title = try box.decodeIfPresent(String.self, forKey: .title)
        channel = try box.decodeIfPresent(String.self, forKey: .channel)
        seconds = try box.decodeIfPresent(Int.self, forKey: .seconds)
        formatID = try box.decode(String.self, forKey: .formatID)
        kind = try box.decodeIfPresent(Format.Kind.self, forKey: .kind) ?? (formatID.hasPrefix("audio") ? .audio : .video)
        state = try box.decode(State.self, forKey: .state)
        position = try box.decodeIfPresent(Double.self, forKey: .position) ?? 0
        isRenamed = try box.decodeIfPresent(Bool.self, forKey: .isRenamed) ?? false
        ads = try box.decodeIfPresent([Ad].self, forKey: .ads)
        isPicked = try box.decodeIfPresent(Bool.self, forKey: .isPicked) ?? false
    }

    public var thumbnail: URL? { link.flatMap(Links.videoID).flatMap { URL(string: "https://i.ytimg.com/vi/\($0)/mqdefault.jpg") } }

    public var file: URL? { if case .saved(let file, _) = state { file } else { nil } }
    public var isUnfinished: Bool { state == .waiting || state == .saving }
}

public struct Playlist: Codable, Identifiable, Equatable, Sendable {
    public let id: UUID
    public var name: String
    public var items: [Item.ID]

    public init(name: String, items: [Item.ID] = []) {
        id = UUID()
        self.name = name
        self.items = items
    }
}

/// A list kept in one JSON file, so it survives quitting at any moment.
public struct ListFile<Element: Codable & Sendable>: Sendable {
    let url: URL

    public init(_ url: URL) { self.url = url }

    public func load() throws -> [Element] {
        guard FileManager.default.fileExists(atPath: url.path(percentEncoded: false)) else { return [] }
        let data = try Data(contentsOf: url)
        do { return try JSONDecoder().decode([Element].self, from: data) } catch is DecodingError {
            // What cannot be read is put aside, never written over.
            let aside = url.appendingPathExtension("unreadable")
            try? FileManager.default.removeItem(at: aside)
            try FileManager.default.moveItem(at: url, to: aside)
            return []
        }
    }

    public func save(_ list: [Element]) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONEncoder().encode(list).write(to: url, options: .atomic)
    }
}
