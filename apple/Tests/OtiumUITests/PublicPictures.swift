import AppKit
import OtiumCore
import SwiftUI
import Testing
@testable import OtiumUI

private let library = ProcessInfo.processInfo.environment["OTIUM_PICTURES"].map { URL(filePath: $0) }

/// Looks as it does in front, without taking the front from anyone.
private final class FrontWindow: NSWindow {
    override var isKeyWindow: Bool { true }
    override var isMainWindow: Bool { true }
    @objc(_hasActiveAppearance) var hasActiveAppearance: Bool { true }
    @objc(_hasActiveControls) var hasActiveControls: Bool { true }
    /// One point of it touches the sharpest screen, so it is drawn as sharply; the rest stays outside.
    func hide() {
        let sharpest = NSScreen.screens.max { $0.backingScaleFactor < $1.backingScaleFactor }!
        setFrameOrigin(NSPoint(x: sharpest.frame.maxX - 1, y: sharpest.frame.minY + 60))
        orderBack(nil)
    }
}

/// The pictures of the front page, from the real app and a library of open films: scripts/pictures.sh.
@MainActor @Suite struct PublicPictures {
    @Test(.enabled(if: library != nil)) func take() async throws {
        let desk = Desk()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open(), player = desk.player(store)
        let files = try FileManager.default.contentsOfDirectory(at: library!, includingPropertiesForKeys: nil)
        let order = ["WING IT!", "Coffee Run", "Gymnopédie No. 1", "Sprite Fright", "Llamigos", "Gymnopédie No. 2", "Gran Dillama", "Gymnopédie No. 3"]
        let sorted = try order.map { name in try #require(files.first { $0.deletingPathExtension().lastPathComponent.precomposedStringWithCanonicalMapping == name }) }
        let items = store.add(files: sorted)
        store.addPlaylist("Short films", with: items.filter { $0.kind == .video }.map(\.id))
        store.addPlaylist("Slow piano", with: items.filter { $0.kind == .audio }.map(\.id))
        try await Task.sleep(for: .seconds(2))

        player.play(items[2], among: items)
        try await wait(8) { player.isPlaying }
        player.seek(to: 64)
        player.pause()
        player.isOpen = false
        for dark in [false, true] { try await picture(store, player, desk.page(), "library", dark: dark) }
        player.isOpen = true
        for dark in [false, true] { try await picture(store, player, desk.page(), "listen", dark: dark) }

        player.play(items[1], among: items)
        try await wait(8) { player.isPlaying }
        player.seek(to: 38)
        try await Task.sleep(for: .seconds(1))
        player.pause()
        for dark in [false, true] { try await picture(store, player, desk.page(), "watch", dark: dark, size: NSSize(width: 1120, height: 700)) }
        player.stop()

        store.add("https://youtu.be/aqz-KE-bpKQ https://youtu.be/_cMxraX_5RE https://youtu.be/UXqq0ZvbOnk https://youtu.be/u9lj-c29dxI")
        try await wait(20) { store.ready.count == 4 && store.ready.allSatisfy { $0.title != nil } }
        store.choose(store.shared.format("audio-m4a"), for: store.ready[2].id)
        for dark in [false, true] { try await picture(store, player, desk.page(), "save", dark: dark, sheet: AnyView(AddView(store: store))) }
        store.remove(Set(store.ready.map(\.id)))

    }

    @Test(.enabled(if: library != nil), arguments: [false, true]) func takeYouTube(dark: Bool) async throws {
        let desk = Desk(), page = desk.page()
        defer { try? FileManager.default.removeItem(at: desk.folder) }
        let store = try desk.open()
        NSApp.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
        page.page.appearance = NSApp.appearance
        // A page in a hidden window stops drawing unless it is told that it is seen.
        let seen = Selector(("_setWindowOcclusionDetectionEnabled:"))
        typealias Set = @convention(c) (AnyObject, Selector, Bool) -> Void
        unsafeBitCast(page.page.method(for: seen), to: Set.self)(page.page, seen, false)
        page.skipSignIn()
        page.show(URL(string: "https://www.youtube.com/@BlenderStudio/videos")!)
        Task {
            try await Task.sleep(for: .seconds(7))
            // The most watched are the films. YouTube's mark of the country would say where this was made.
            _ = try? await page.page.evaluateJavaScript("[...document.querySelectorAll('chip-shape button, yt-chip-cloud-chip-renderer, [role=tab]')].find(b => b.textContent.trim() === 'Popular')?.click(); document.getElementById('country-code')?.remove(); 0")
            try await Task.sleep(for: .seconds(5))
            _ = try? await page.page.evaluateJavaScript("scrollTo(0, 372); 0")
        }
        try await picture(store, desk.player(store), page, "youtube", dark: dark, place: .youTube, size: NSSize(width: 1120, height: 700), wait: 17)
    }

    private func picture(_ store: Store, _ player: Player, _ page: YouTube, _ name: String, dark: Bool, place: Place = .library, size: NSSize = NSSize(width: 900, height: 562), sheet: AnyView? = nil, wait seconds: Double = 2) async throws {
        let look = NSAppearance(named: dark ? .darkAqua : .aqua)
        // Menus and web pages follow the app, not the window.
        NSApp.appearance = look
        let window = FrontWindow(contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.appearance = look
        window.contentViewController = NSHostingController(rootView: RootView(store: store, player: player, youTube: page, place: place).environment(\.controlActiveState, .key))
        window.setContentSize(size)
        window.hide()
        defer { window.contentViewController = nil; window.close() }
        try await Task.sleep(for: .seconds(seconds))
        try save(window, name, dark)
        guard let sheet else { return }
        let panel = FrontWindow(contentViewController: NSHostingController(rootView: sheet.environment(\.controlActiveState, .key).clipShape(.rect(cornerRadius: 24, style: .continuous))))
        panel.isReleasedWhenClosed = false
        panel.appearance = look
        panel.styleMask = [.borderless]
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hide()
        defer { panel.contentViewController = nil; panel.close() }
        try await Task.sleep(for: .seconds(2))
        try save(panel, name + "-sheet", dark)
    }

    private func save(_ window: NSWindow, _ name: String, _ dark: Bool) throws {
        let bitmap = NSBitmapImageRep(cgImage: try #require(ownWindow(window)))
        #expect(!bitmap.isEmpty)
        let place = root.appending(path: "build/pictures")
        try FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
        try bitmap.representation(using: .png, properties: [:])!.write(to: place.appending(path: "\(name)-\(dark ? "dark" : "light").png"))
    }
}
