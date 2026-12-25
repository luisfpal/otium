#if os(macOS)
import AppKit
import OtiumCore

/// Looks for a new version when the app starts and every six hours, fetches it quietly and puts it in place when he quits.
@MainActor @Observable
public final class Updater {
    /// The version that waits for a restart.
    private(set) var ready: String?
    /// The version that is running.
    let version: String
    private enum Looked: String { case looking = "Looking for a newer version…", newest = "This is the newest version", failed = "Could not look for a newer version" }
    private var looked = Looked.looking
    var says: String { ready.map { "Version \($0) is here. Click to restart" } ?? looked.rawValue }
    private var fresh: URL?
    private let update: AppUpdate
    private let app: URL

    public init?(app: URL, support: URL = .applicationSupportDirectory.appending(path: "Otium")) {
        guard let info = NSDictionary(contentsOf: app.appending(path: "Contents/Info.plist")), let version = info["CFBundleShortVersionString"] as? String,
              let update = try? AppUpdate(shared: app.appending(path: "Contents/Resources/shared"), installed: version, app: app, folder: support.appending(path: "update")) else { return nil }
        self.app = app
        self.version = version
        self.update = update
    }

    public func start() {
        Task {
            while true {
                await look()
                try? await Task.sleep(for: .seconds(6 * 3600))
            }
        }
    }

    /// Offline, or nothing published yet: the version in place stays, and the next look comes.
    func look() async {
        looked = .looking
        do {
            if let found = try await update.fetch() { (ready, fresh) = (found.version, found.app) }
            looked = .newest
        } catch { looked = .failed }
    }

    /// Called as the app ends.
    public func finish() {
        guard let fresh else { return }
        self.fresh = nil
        do { try AppUpdate.place(fresh, over: app) } catch { NSLog("Otium could not put its new version in place: %@", "\(error)") }
    }

    func restart() {
        // Opens the app again as soon as this one is gone.
        let opener = Process()
        opener.executableURL = URL(filePath: "/bin/sh")
        opener.arguments = ["-c", "while kill -0 \"$1\" 2>/dev/null; do sleep 0.1; done; exec open \"$2\"", "sh", "\(ProcessInfo.processInfo.processIdentifier)", app.path(percentEncoded: false)]
        try? opener.run()
        NSApp.terminate(nil)
    }
}
#endif
