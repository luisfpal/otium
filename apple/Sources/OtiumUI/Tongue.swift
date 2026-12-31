import SwiftUI

/// The app's words in his language, from `shared/words.json`. The English ones are the keys.
@MainActor @Observable public final class Tongue {
    public static let shared = Tongue()
    private struct File: Decodable { let names: [String: String], words: [String: [String: String]] }
    private var file = File(names: [:], words: [:])
    @ObservationIgnored private var settings = UserDefaults.standard

    /// What each language calls itself.
    var names: [(id: String, name: String)] { file.names.map { ($0.key, $0.value) }.sorted { $0.name < $1.name } }
    /// The one he chose, or nothing to follow the Mac.
    private(set) var chosen: String?
    var language: String {
        chosen ?? Locale.preferredLanguages.first.map { String($0.prefix(2)) }.flatMap { file.names[$0] == nil ? nil : $0 } ?? "en"
    }
    /// For YouTube's page, which speaks it too.
    var words: [String: String] { file.words[language] ?? [:] }

    public func open(_ words: URL, settings: UserDefaults) {
        if let data = try? Data(contentsOf: words), let read = try? JSONDecoder().decode(File.self, from: data) { file = read }
        self.settings = settings
        chosen = settings.string(forKey: "language")
    }

    func choose(_ language: String?) {
        chosen = language
        settings.set(language, forKey: "language")
        // The menus that the system names follow at the next start.
        settings.set(language.map { [$0] }, forKey: "AppleLanguages")
    }
}

/// This text in his language. Each {} takes one part, in order.
@MainActor func tr(_ text: String, _ parts: Any...) -> String {
    let said = (Tongue.shared.words[text.lowercased()] ?? text).components(separatedBy: "{}")
    return said.enumerated().map { at, piece in at == 0 ? piece : (at <= parts.count ? "\(parts[at - 1])" : "{}") + piece }.joined()
}
