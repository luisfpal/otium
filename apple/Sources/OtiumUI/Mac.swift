#if os(macOS)
import OtiumCore
import SwiftUI

public extension Store {
    /// The Mac's store, with the engines inside the built app.
    static func mac(resources: URL, support: URL = .applicationSupportDirectory.appending(path: "Otium"), shelf: Shelf = .standard, settings: UserDefaults = .standard) throws -> Store {
        let tools = resources.appending(path: "engine")
        let shared = try Shared(folder: resources.appending(path: "shared"))
        let version = try String(contentsOf: tools.appending(path: "yt-dlp/VERSION"), encoding: .utf8).trimmingCharacters(in: .whitespacesAndNewlines)
        let update = EngineUpdate(bundled: tools.appending(path: "yt-dlp/yt-dlp_macos"), bundledVersion: version, folder: support.appending(path: "engine"))
        let engine = Engine(tools: .init(quickjs: tools.appending(path: "qjs"), ffmpeg: tools.appending(path: "ffmpeg")), shared: shared, update: update)
        Task { await update.removeOld() }
        return try Store(shared: shared, engine: engine, support: support, shelf: shelf, settings: settings)
    }
}

public struct PlaybackCommands: Commands {
    let player: Player, store: Store, updater: Updater?
    public init(player: Player, store: Store, updater: Updater?) { (self.player, self.store, self.updater) = (player, store, updater) }

    public var body: some Commands {
        CommandGroup(replacing: .newItem) {}
        if let updater {
            CommandGroup(after: .appInfo) {
                if updater.ready != nil { Button("Restart to Update") { updater.restart() } }
                else { Button("Check for Updates…") { Task { await updater.look(); store.say("Otium \(updater.version) · \(updater.says)") } } }
            }
        }
        CommandMenu("Playback") {
            Button(player.isPlaying ? "Pause" : "Play") { player.toggle() }.keyboardShortcut("p")
            Button("Next") { player.next() }.keyboardShortcut(.rightArrow).disabled(!player.hasNext)
            Button("Previous") { player.previous() }.keyboardShortcut(.leftArrow)
            Divider()
            Button("Repeat") { player.turnRepeat() }.keyboardShortcut("r")
            Button(player.isOpen ? "Hide the Player" : "Show the Player") { if player.isOpen { player.isOpen = false } else { player.show() } }.keyboardShortcut("0").disabled(player.now == nil)
        }
    }
}
#endif
