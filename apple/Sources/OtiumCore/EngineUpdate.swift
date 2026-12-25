import CryptoKit
import Foundation

/// Keeps yt-dlp current, because YouTube changes and an old engine stops working.
public actor EngineUpdate {
    private let bundled: URL
    private let bundledVersion: String
    private let folder: URL
    #if os(macOS)
    private static let asset = "yt-dlp_macos.zip", program = "yt-dlp_macos"
    #else
    private static let asset = "yt-dlp", program = "yt-dlp.zip"
    #endif
    private static let release = URL(string: "https://github.com/yt-dlp/yt-dlp/releases/latest")!

    public init(bundled: URL, bundledVersion: String, folder: URL) {
        self.bundled = bundled
        self.bundledVersion = bundledVersion
        self.folder = folder
    }

    /// The newest engine on this Mac. Versions are dates, so text order is time order.
    public func current() -> (version: String, tool: URL) {
        let names = (try? FileManager.default.contentsOfDirectory(atPath: folder.path(percentEncoded: false))) ?? []
        let newest = names.filter { $0.first?.isNumber == true }.max()
        guard let newest, newest > bundledVersion else { return (bundledVersion, bundled) }
        return (newest, folder.appending(path: newest).appending(path: Self.program))
    }

    /// Deletes engines older than the current one. Only safe while nothing is downloading.
    public func removeOld() {
        let keep = current().version
        let names = (try? FileManager.default.contentsOfDirectory(atPath: folder.path(percentEncoded: false))) ?? []
        for name in names where name != keep { try? FileManager.default.removeItem(at: folder.appending(path: name)) }
    }

    /// Returns true when a newer engine was installed.
    public func run() async throws -> Bool {
        let (_, response) = try await URLSession.shared.data(for: headRequest(Self.release))
        guard let latest = response.url?.lastPathComponent, latest.first?.isNumber == true else {
            throw UpdateFailure.unreadableRelease
        }
        let old = current().version
        guard latest > old else { return false }

        let base = URL(string: "https://github.com/yt-dlp/yt-dlp/releases/download/\(latest)/")!
        let (sums, _) = try await URLSession.shared.data(from: base.appending(path: "SHA2-256SUMS"))
        let (archive, _) = try await URLSession.shared.download(from: base.appending(path: Self.asset))
        defer { try? FileManager.default.removeItem(at: archive) }
        guard Self.checksum(of: Self.asset, in: String(decoding: sums, as: UTF8.self)) == Self.sha256(try Data(contentsOf: archive, options: .mappedIfSafe)) else {
            throw UpdateFailure.wrongChecksum
        }

        let fresh = folder.appending(path: "unpacking")
        try? FileManager.default.removeItem(at: fresh)
        try FileManager.default.createDirectory(at: fresh, withIntermediateDirectories: true)
        #if os(macOS)
        let unpacked = try await Engine.run(URL(filePath: "/usr/bin/ditto"), ["-xk", archive.path(percentEncoded: false), fresh.path(percentEncoded: false)]) { _ in }
        let starts = try await Engine.run(fresh.appending(path: "yt-dlp_macos"), ["--version"]) { _ in }
        guard unpacked.status == 0, starts.output.first == latest else { throw UpdateFailure.doesNotStart }
        #else
        try FileManager.default.moveItem(at: archive, to: fresh.appending(path: Self.program))
        #endif

        try FileManager.default.moveItem(at: fresh, to: folder.appending(path: latest))
        return true
    }

    private func headRequest(_ url: URL) -> URLRequest {
        var request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 15)
        request.httpMethod = "HEAD"
        return request
    }

    static func checksum(of name: String, in sums: String) -> String? {
        sums.split(separator: "\n").map { $0.split(separator: " ") }.first { $0.last == name[...] }?.first.map(String.init)
    }

    static func sha256(_ data: Data) -> String {
        SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
    }
}

public enum UpdateFailure: Error {
    case unreadableRelease, wrongChecksum, wrongSignature, doesNotStart
}
