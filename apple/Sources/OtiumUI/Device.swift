import SwiftUI

/// The few things a Mac and an iPhone do differently.
@MainActor enum Device {
    #if os(macOS)
    typealias Picture = NSImage
    static var clipboard: String { NSPasteboard.general.string(forType: .string) ?? "" }
    static let showName = "Show in Finder"
    static let deleteName = "Move to Trash"
    static func show(_ files: [URL]) { NSWorkspace.shared.activateFileViewerSelecting(files) }
    static func delete(_ file: URL) throws { try FileManager.default.trashItem(at: file, resultingItemURL: nil) }
    static func badge(_ count: Int) { NSApp?.dockTile.badgeLabel = count == 0 ? nil : String(count) }
    #else
    typealias Picture = UIImage
    static var clipboard: String { UIPasteboard.general.string ?? "" }
    static let deleteName = "Delete"
    static func delete(_ file: URL) throws { try FileManager.default.removeItem(at: file) }
    static func badge(_ count: Int) {}
    #endif
}

extension Image {
    init(_ picture: Device.Picture) {
        #if os(macOS)
        self.init(nsImage: picture)
        #else
        self.init(uiImage: picture)
        #endif
    }
}
