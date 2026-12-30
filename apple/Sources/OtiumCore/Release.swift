import CryptoKit
import Foundation
import Synchronization

/// A new version of the app, as the signed list beside every release describes it.
public struct Release: Decodable, Equatable, Sendable {
    public struct File: Decodable, Equatable, Sendable {
        public let name: String
        public let sha256: String
    }
    public let version: String
    public let news: String
    public let files: [String: File]

    private struct Signed: Decodable { let list: Data, signature: Data }

    /// Believes the list only when the key that the app was built with signed it.
    public init(signed: Data, key: Data) throws {
        let envelope = try JSONDecoder().decode(Signed.self, from: signed)
        let signature = try P256.Signing.ECDSASignature(derRepresentation: envelope.signature)
        guard try P256.Signing.PublicKey(derRepresentation: key).isValidSignature(signature, for: envelope.list) else { throw UpdateFailure.wrongSignature }
        self = try JSONDecoder().decode(Release.self, from: envelope.list)
    }

    /// 2.10 comes after 2.9.
    public func isNewer(than installed: String) -> Bool {
        let (mine, theirs) = (Self.numbers(version), Self.numbers(installed))
        return theirs.lexicographicallyPrecedes(mine)
    }

    private static func numbers(_ version: String) -> [Int] {
        var parts = version.split(separator: ".").map { Int($0) ?? 0 }
        while parts.last == 0 { parts.removeLast() }
        return parts
    }
}

#if os(macOS)
/// Tells every percent of one download.
private final class Watch: NSObject, URLSessionTaskDelegate, @unchecked Sendable {
    private let tell: @Sendable (Double) -> Void
    private var watching: NSKeyValueObservation?
    init(tell: @escaping @Sendable (Double) -> Void) { self.tell = tell }

    func urlSession(_ session: URLSession, didCreateTask task: URLSessionTask) {
        let told = Mutex(0)
        watching = task.progress.observe(\.fractionCompleted) { [tell] progress, _ in
            let part = progress.fractionCompleted, percent = Int(part * 100)
            if told.withLock({ old in defer { old = max(old, percent) }; return percent > old }) { tell(part) }
        }
    }
}

/// Fetches a new version of the Mac app and puts it in the place of this one.
public actor AppUpdate {
    private struct Source: Decodable { let latest: URL, files: String, key: Data }
    private let source: Source
    private let installed: String
    private let app: URL
    private let folder: URL

    public init(shared: URL, installed: String, app: URL, folder: URL) throws {
        source = try JSONDecoder().decode(Source.self, from: Data(contentsOf: shared.appending(path: "updates.json")))
        self.installed = installed
        self.app = app
        self.folder = folder
    }

    /// The new app, unpacked and ready to take this one's place, or nil when this one is the newest. Says which one it is while it downloads, and how much of it is here.
    public func fetch(coming: @escaping @Sendable (String, Double) -> Void = { _, _ in }) async throws -> (version: String, app: URL)? {
        var request = URLRequest(url: source.latest, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 30)
        request.httpMethod = "GET"
        let release = try Release(signed: try await Self.whole(URLSession.shared.data(for: request)), key: source.key)
        guard release.isNewer(than: installed), let file = release.files["mac"] else {
            try? FileManager.default.removeItem(at: folder)
            return nil
        }
        let ready = folder.appending(path: release.version), fresh = ready.appending(path: "Otium.app")
        if FileManager.default.fileExists(atPath: fresh.path(percentEncoded: false)) { return (release.version, fresh) }

        coming(release.version, 0)
        let address = URL(string: source.files.replacing("{version}", with: release.version))!.appending(path: file.name)
        let (archive, response) = try await URLSession.shared.download(from: address, delegate: Watch { coming(release.version, $0) })
        defer { try? FileManager.default.removeItem(at: archive) }
        if let answer = response as? HTTPURLResponse, answer.statusCode != 200 { throw UpdateFailure.unreadableRelease }
        guard EngineUpdate.sha256(try Data(contentsOf: archive, options: .mappedIfSafe)) == file.sha256 else { throw UpdateFailure.wrongChecksum }
        // An older one that was never used goes, and this one gets its name only when it is whole.
        try? FileManager.default.removeItem(at: folder)
        let unpacking = folder.appending(path: "unpacking")
        try FileManager.default.createDirectory(at: unpacking, withIntermediateDirectories: true)
        let unpacked = try await Engine.run(URL(filePath: "/usr/bin/ditto"), ["-xk", archive.path(percentEncoded: false), unpacking.path(percentEncoded: false)]) { _ in }
        guard unpacked.status == 0 else { throw UpdateFailure.doesNotStart }
        try FileManager.default.moveItem(at: unpacking, to: ready)
        return (release.version, fresh)
    }

    private static func whole(_ answer: (Data, URLResponse)) throws -> Data {
        if let http = answer.1 as? HTTPURLResponse, http.statusCode != 200 { throw UpdateFailure.unreadableRelease }
        return answer.0
    }

    /// Puts the new app where the old one is. The old one may still be running: its files stay until it ends.
    public static func place(_ fresh: URL, over app: URL) throws {
        _ = try FileManager.default.replaceItemAt(app, withItemAt: fresh)
    }
}
#endif
