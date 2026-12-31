#if os(macOS)
import OtiumCore
import SwiftUI

public extension Store {
    /// The Mac's store, with the engines inside the built app.
    static func mac(resources: URL, support: URL = .applicationSupportDirectory.appending(path: "Otium"), shelf: Shelf = .standard, settings: UserDefaults = .standard) throws -> Store {
        let tools = resources.appending(path: "engine")
        let shared = try Shared(folder: resources.appending(path: "shared"))
        Tongue.shared.open(resources.appending(path: "shared/words.json"), settings: settings)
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
                if updater.ready != nil { Button(tr("Restart to Update")) { updater.restart() } }
                else { Button(tr("Check for Updates…")) { Task { await updater.look(); store.say("Otium \(updater.version) · \(updater.says)") } } } // words-ok
            }
        }
        CommandMenu(tr("Playback")) {
            Button(player.isPlaying ? tr("Pause") : tr("Play")) { player.toggle() }.keyboardShortcut("p")
            Button(tr("Next")) { player.next() }.keyboardShortcut(.rightArrow).disabled(!player.hasNext)
            Button(tr("Previous")) { player.previous() }.keyboardShortcut(.leftArrow)
            Divider()
            Button(tr("Repeat")) { player.turnRepeat() }.keyboardShortcut("r")
            Button(player.isOpen ? tr("Hide the Player") : tr("Show the Player")) { if player.isOpen { player.isOpen = false } else { player.show() } }.keyboardShortcut("0").disabled(player.now == nil)
        }
    }
}
#endif
