import OtiumCore
import OtiumUI
import SwiftUI

@main
struct OtiumMac: App {
    @NSApplicationDelegateAdaptor private var delegate: Delegate

    var body: some Scene {
        Window("Otium", id: "main") {
            RootView(store: delegate.store, player: delegate.player, youTube: delegate.youTube, updater: delegate.updater).frame(minWidth: 640, minHeight: 480)
        }
        .defaultSize(width: 1080, height: 720)
        .commands { PlaybackCommands(player: delegate.player, store: delegate.store, updater: delegate.updater) }
        Settings { SettingsView(player: delegate.player, updater: delegate.updater) }
    }
}

@MainActor
final class Delegate: NSObject, NSApplicationDelegate {
    let store: Store = {
        do {
            return try .mac(resources: Bundle.main.resourceURL!)
        } catch {
            fatalError("Otium.app is incomplete, build it with scripts/build-mac.sh: \(error)")
        }
    }()
    lazy var player = Player(store: store)
    let youTube = YouTube(script: (try? String(contentsOf: Bundle.main.resourceURL!.appending(path: "shared/youtube.js"), encoding: .utf8)) ?? "", pass: .applicationSupportDirectory.appending(path: "Otium/account.json"))

    let updater = Updater(app: Bundle.main.bundleURL)

    func applicationDidFinishLaunching(_ notification: Notification) { updater?.start() }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }
    func applicationDidBecomeActive(_ notification: Notification) { store.look(); updater?.came() }
    func applicationWillTerminate(_ notification: Notification) {
        player.keepPlace()
        store.quit()
        updater?.finish()
    }
}
