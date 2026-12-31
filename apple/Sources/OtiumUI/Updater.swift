#if os(macOS)
import AppKit
import OtiumCore

/// Looks for a new version when the app starts and every six hours, fetches it quietly and puts it in place when he quits.
@MainActor @Observable
public final class Updater {
    /// The version that waits for a restart.
    var ready: String?
    /// The newer version on its way, and how much of it is here.
    var coming: (version: String, part: Double)?
    /// The version that is running.
    let version: String
    /// Whether that is the newest.
    var says: String { ready.map { tr("{} is here", $0) } ?? tr(state) }
    private var state = Updater.checking
    private static let checking = "Checking…"
    private var isLooking = false
    private var lookedAt = Date.distantPast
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
    public func look() async {
        guard !isLooking else { return }
        (isLooking, lookedAt, state) = (true, .now, Self.checking)
        defer { (isLooking, coming) = (false, nil) }
        do {
            if let found = try await update.fetch(coming: { version, part in Task { @MainActor in if self.isLooking { self.coming = (version, part) } } }) { (ready, fresh) = (found.version, found.app) }
            state = "Up to date"
        } catch { state = "Could not check" }
    }

    /// He may come back after days to an app that never closed.
    public func came() {
        if lookedAt.timeIntervalSinceNow < -30 * 60 { Task { await look() } }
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
