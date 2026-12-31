import Foundation

/// The name of a video in a fraction of a second, from YouTube's public oEmbed address.
public enum Titles {
    public struct Title: Decodable, Sendable, Equatable {
        public let title: String
        public let author_name: String
        public let author_url: URL?
    }

    public static func fetch(_ link: URL) async -> Title? {
        var address = URLComponents(string: "https://www.youtube.com/oembed")!
        address.queryItems = [URLQueryItem(name: "url", value: link.absoluteString), URLQueryItem(name: "format", value: "json")]
        guard let url = address.url, let (data, _) = try? await URLSession.shared.data(from: url) else { return nil }
        return try? JSONDecoder().decode(Title.self, from: data)
    }
}
