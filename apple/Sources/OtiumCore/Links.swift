import Foundation

public enum Links {
    /// Every YouTube link in a text, cleaned, in order, once each.
    public static func find(in text: String) -> [URL] {
        var seen = Set<URL>()
        return text
            .split { $0.isWhitespace || "<>\"'()[],".contains($0) }
            .compactMap { clean(String($0)) }
            .filter { seen.insert($0).inserted }
    }

    public static func isList(_ url: URL) -> Bool {
        url.path() != "/watch"
    }

    public static func videoID(_ link: URL) -> String? {
        URLComponents(url: link, resolvingAgainstBaseURL: false)?.queryItems?.first { $0.name == "v" }?.value
    }

    static func clean(_ word: String) -> URL? {
        let trimmed = word.trimmingCharacters(in: CharacterSet(charactersIn: ".;:!"))
        let full = trimmed.contains("://") ? trimmed : "https://" + trimmed
        guard let parts = URLComponents(string: full), let host = parts.host?.lowercased() else { return nil }
        let path = parts.path.split(separator: "/").map(String.init)

        if host == "youtu.be" { return path.first.flatMap(watch) }
        guard host == "youtube.com" || host.hasSuffix(".youtube.com"), let first = path.first else { return nil }

        func query(_ name: String) -> String? {
            parts.queryItems?.first { $0.name == name }?.value
        }
        switch first {
        case "watch": return query("v").flatMap(watch)
        case "shorts", "live", "embed": return path.count > 1 ? watch(path[1]) : nil
        case "playlist": return query("list").flatMap { URL(string: "https://www.youtube.com/playlist?list=\($0)") }
        case "channel", "c", "user": return path.count > 1 ? URL(string: "https://www.youtube.com/" + path.joined(separator: "/")) : nil
        default: return first.hasPrefix("@") ? URL(string: "https://www.youtube.com/" + path.joined(separator: "/")) : nil
        }
    }

    private static func watch(_ id: String) -> URL? {
        guard id.count == 11, id.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-" || $0 == "_") }) else { return nil }
        return URL(string: "https://www.youtube.com/watch?v=\(id)")
    }
}
