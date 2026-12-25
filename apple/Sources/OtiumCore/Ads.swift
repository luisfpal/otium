import CryptoKit
import Foundation

/// An ad the maker of a video put inside it, in seconds.
public struct Ad: Codable, Equatable, Sendable {
    public let start: Double
    public let end: Double
    /// The length of the video it was measured on, or 0 when nobody wrote it down.
    public let of: Double
}

/// Finds them in SponsorBlock, a public list kept by viewers (sponsor.ajay.app, CC BY-NC-SA 4.0).
public struct Ads: Sendable {
    private let categories: [String]

    public init(folder: URL) throws {
        struct File: Decodable { let categories: [String] }
        categories = try JSONDecoder().decode(File.self, from: Data(contentsOf: folder.appending(path: "ads.json"))).categories
    }

    /// Nothing when there is no answer, an empty list when nobody marked an ad.
    public func find(_ link: URL) async -> [Ad]? {
        guard let video = Links.videoID(link) else { return nil }
        var address = URLComponents(string: "https://sponsor.ajay.app/api/skipSegments/" + Self.hash(video))!
        func list(_ words: [String]) -> String { "[" + words.map { "\"\($0)\"" }.joined(separator: ",") + "]" }
        address.queryItems = [URLQueryItem(name: "categories", value: list(categories)), URLQueryItem(name: "actionTypes", value: list(["skip"]))]
        guard let (data, answer) = try? await URLSession.shared.data(for: URLRequest(url: address.url!, timeoutInterval: 10)) else { return nil }
        switch (answer as? HTTPURLResponse)?.statusCode {
        case 200: return Self.read(data, video)
        case 404: return []
        default: return nil
        }
    }

    /// The list is asked for a group of videos, so it never learns which one is watched.
    static func hash(_ video: String) -> String {
        String(SHA256.hash(data: Data(video.utf8)).map { String(format: "%02x", $0) }.joined().prefix(5))
    }

    static func read(_ data: Data, _ video: String) -> [Ad]? {
        struct Group: Decodable { let videoID: String; let segments: [Segment] }
        struct Segment: Decodable { let segment: [Double]; let videoDuration: Double? }
        return try? JSONDecoder().decode([Group].self, from: data).filter { $0.videoID == video }.flatMap(\.segments)
            .filter { $0.segment.count == 2 && $0.segment[1] > $0.segment[0] }
            .map { Ad(start: $0.segment[0], end: $0.segment[1], of: $0.videoDuration ?? 0) }
    }
}

extension [Ad] {
    /// Where to land when playing went from one moment to the next and met an ad. Jumping into one on purpose plays it.
    public func landing(from last: Double, to now: Double, length: Double) -> Double? {
        guard now >= last, now - last < 3 else { return nil }
        return first { last <= $0.start && now >= $0.start && now < $0.end && ($0.of == 0 || length == 0 || abs($0.of - length) < 2) }?.end
    }
}
