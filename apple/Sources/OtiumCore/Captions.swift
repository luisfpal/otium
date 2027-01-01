import Foundation

/// One set of YouTube's captions.
public struct Caption: Codable, Sendable, Equatable, Identifiable {
    public let language: String
    public let name: String?
    public let address: URL
    /// Heard by YouTube, not written by a person.
    public let isAutomatic: Bool

    public var id: String { "youtube " + language + (isAutomatic ? " automatic" : "") }
    /// "en-US" and "en" are one language to a reader.
    var root: String { Self.root(language) }
    public var label: String {
        let plain = Locale.current.localizedString(forIdentifier: language) ?? name ?? language
        return isAutomatic ? plain + ", automatic" : plain
    }

    static func root(_ language: String) -> String { language.split(separator: "-").first.map(String.init) ?? language }

    /// The language that is spoken first, a person's words before the automatic ones, the rest by name.
    /// YouTube dubs some videos into many languages and hears words in each dub: only those of the real voice count.
    static func sort(_ written: [Caption], heard: [Caption], spoken: String?) -> [Caption] {
        let root = spoken.map(Self.root)
        let own = written.filter { $0.root == root }.sorted { ($0.language != spoken ? 1 : 0, $0.language) < ($1.language != spoken ? 1 : 0, $1.language) }
        let real = heard.filter { $0.root == root }
        return own + (real.isEmpty ? heard : real) + written.filter { $0.root != root }.sorted { $0.label.localizedStandardCompare($1.label) == .orderedAscending }
    }

    /// The words and when they are said, or nothing without a connection.
    public func cues() async -> [Cue] {
        guard let (data, response) = try? await URLSession.shared.data(from: address), (response as? HTTPURLResponse)?.statusCode == 200 else { return [] }
        return (try? Cue.read(data)) ?? []
    }
}

public struct Cue: Codable, Sendable, Equatable {
    public let start: Double
    public let end: Double
    public let text: String

    /// YouTube's json3. Automatic captions overlap because its player rolls two lines; here each line ends when the next begins.
    static func read(_ json: Data) throws -> [Cue] {
        struct File: Decodable { let events: [Event]? }
        struct Event: Decodable { let tStartMs: Double?; let dDurationMs: Double?; let segs: [Part]? }
        struct Part: Decodable { let utf8: String? }
        let lines = (try JSONDecoder().decode(File.self, from: json).events ?? []).compactMap { event -> Cue? in
            let text = (event.segs ?? []).compactMap(\.utf8).joined().replacingOccurrences(of: "\u{200B}", with: "").trimmingCharacters(in: .whitespacesAndNewlines)
            guard !text.isEmpty, let start = event.tStartMs else { return nil }
            return Cue(start: start / 1000, end: (start + (event.dDurationMs ?? 3000)) / 1000, text: text)
        }.sorted { $0.start < $1.start }
        return lines.enumerated().map { at, line in
            // Two people speaking at the same moment stay together.
            let next = lines[(at + 1)...].first { $0.start > line.start }?.start ?? .infinity
            return Cue(start: line.start, end: min(line.end, next), text: line.text)
        }
    }
}

/// One set of captions with everything that is said.
public struct Words: Codable, Sendable, Equatable {
    public let caption: Caption
    public let cues: [Cue]
    /// Kept since the app tells the real voice from a dub. Older automatic ones can be in any language.
    public var isReal: Bool?
    public init(caption: Caption, cues: [Cue], isReal: Bool? = nil) { (self.caption, self.cues, self.isReal) = (caption, cues, isReal) }
}

public extension [Cue] {
    func said(at time: Double) -> String? {
        let now = filter { $0.start <= time && time < $0.end }.map(\.text)
        return now.isEmpty ? nil : now.joined(separator: "\n")
    }
}
