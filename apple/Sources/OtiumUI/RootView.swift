import OtiumCore
import SwiftUI

enum Place: Hashable {
    case library
    case youTube
    case playlist(Playlist.ID)
}

/// The whole app: a few places, a bar that follows him, and the player over everything.
public struct RootView: View {
    let store: Store
    @Bindable var player: Player
    let youTube: YouTube
    @State private var place: Place
    @State private var isMenuOpen = false
    #if os(iOS)
    @Environment(\.horizontalSizeClass) private var width
    private var isNarrow: Bool { width == .compact }
    #else
    private let isNarrow = false
    #endif

    #if os(macOS)
    private var updater: Updater?

    public init(store: Store, player: Player, youTube: YouTube, updater: Updater?) { self.init(store: store, player: player, youTube: youTube, updater: updater, place: .library) }

    init(store: Store, player: Player, youTube: YouTube, updater: Updater?, place: Place) {
        self.init(store: store, player: player, youTube: youTube, place: place)
        self.updater = updater
    }
    #else
    public init(store: Store, player: Player, youTube: YouTube) {
        self.init(store: store, player: player, youTube: youTube, place: .library)
    }
    #endif

    init(store: Store, player: Player, youTube: YouTube, place: Place) {
        self.store = store
        self.player = player
        self.youTube = youTube
        _place = State(initialValue: place)
    }

    public var body: some View {
        ZStack {
            tabs
                .accessibilityHidden(player.isOpen || isMenuOpen)
            #if os(iOS)
            SideMenu(isOpen: $isMenuOpen) { YouTubeMenu(youTube: youTube, covers: store.covers, hasHome: true, say: store.say) { isMenuOpen = false } }
            #endif
            // It stays under the edge while something plays, so the picture never has to find a new home.
            if player.now != nil {
                GeometryReader { box in
                    PlayerView(player: player, youTube: youTube) { player.isOpen = false; place = .youTube; youTube.show($0) }.offset(y: player.isOpen ? 0 : box.size.height + 200)
                }
                .allowsHitTesting(player.isOpen)
                .accessibilityHidden(!player.isOpen)
                .zIndex(1)
            }
        }
        #if os(macOS)
        .background(WindowBar(isHidden: player.isOpen && player.now != nil))
        #endif
        .overlay(alignment: player.isOpen ? .top : .bottom) { Notice(text: store.notice, undo: store.undo).padding(.bottom, player.isOpen ? 0 : player.now == nil ? 8 : 76) }
        .task { youTube.onSay = store.say }
        .onChange(of: store.playlists.map(\.id)) { _, left in if case .playlist(let id) = place, !left.contains(id) { place = .library } }
        .task(id: [player.isOpen.description, player.isPlaying.description, player.now?.watched?.absoluteString, youTube.isSignedIn.description]) { if player.isOpen || player.isPlaying { youTube.look(at: player.now?.watched) } }
        .sheet(item: Bindable(youTube).marking) { _ in MarkView(youTube: youTube) }
        .onChange(of: Tongue.shared.language) { youTube.speak() }
        .animation(Look.spring, value: player.isOpen)
        .tint(Look.accent)
        .onAppear {
            store.readSignedIn = youTube.read
            player.suggest = { link in youTube.about.flatMap { $0.id == Links.videoID(link) ? $0.next : nil } }
            player.onPage = { place = .youTube; youTube.watch($0, at: $1) }
        }
        .onOpenURL { url in
            if url.isFileURL {
                let added = store.add(files: [url])
                if let first = added.first { player.play(first, among: added) }
            } else if let link = Links.find(in: url.absoluteString).first {
                player.watch(link, title: nil)
            }
        }
    }

    private var tabs: some View {
        TabView(selection: $place) {
            Tab(tr("Library"), systemImage: "square.stack.fill", value: Place.library) {
                screen { LibraryView(store: store, player: player, playlist: nil) }
            }
            Tab("YouTube", systemImage: "play.rectangle.fill", value: Place.youTube) {
                screen { YouTubeView(store: store, player: player, youTube: youTube, openMenu: isNarrow ? { isMenuOpen = true } : nil) }
            }
            #if os(macOS)
            playlists
            #else
            if UIDevice.current.userInterfaceIdiom == .pad { playlists }
            #endif
        }
        .tabViewStyle(.sidebarAdaptable)
        .tabViewSidebarFooter {
            // The sidebar measures its footer once, so a menu that grew has to come as a new one.
            VStack(alignment: .leading, spacing: 0) {
                YouTubeMenu(youTube: youTube, covers: store.covers, hasHome: false, say: store.say) { place = .youTube }
            }
            .id(menuVersion)
        }
        #if os(macOS)
        .tabViewSidebarBottomBar {
            VStack(spacing: Look.gap) {
                if let updater, updater.ready != nil || updater.coming != nil { NewVersion(updater: updater) }
                SettingsLink {
                    HStack(spacing: Look.menuGap) {
                        Image(systemName: "gearshape").foregroundStyle(Look.accent).frame(width: Look.menuIcon, height: Look.menuIcon)
                        Text(tr("Settings"))
                        Spacer(minLength: 0)
                    }
                    .font(Look.menu).foregroundStyle(Look.ink).frame(height: Look.menuRow).contentShape(.rect)
                }
                .buttonStyle(.plain)
            }
            .padding(.horizontal, Look.gap).padding(.bottom, Look.gap).id([updater?.ready, Tongue.shared.language])
        }
        #endif
        #if os(iOS)
        .tabBarMinimizeBehavior(.onScrollDown)
        .tabViewBottomAccessory(isEnabled: player.now != nil && !player.isFloating) { NowBar(player: player) }
        #endif
    }

    private var menuVersion: [String] {
        ["\(youTube.isSignedIn)", Tongue.shared.language] + youTube.channels.map(\.title)
    }

    private var playlists: some TabContent<Place> {
        TabSection(tr("Playlists")) {
            ForEach(store.playlists) { list in
                Tab(list.name, systemImage: "music.note.list", value: Place.playlist(list.id)) {
                    screen { LibraryView(store: store, player: player, playlist: list.id) }
                }
                .contextMenu { Button(tr("Delete Playlist"), systemImage: "trash", role: .destructive) { store.remove(playlist: list.id) } }
            }
        }
    }

    private func screen(@ViewBuilder _ content: () -> some View) -> some View {
        NavigationStack { content() }
        #if os(macOS)
            .safeAreaInset(edge: .bottom, spacing: 0) {
                if player.now != nil, !player.isFloating {
                    NowBar(player: player).glassEffect(.regular, in: .capsule).frame(maxWidth: 560).padding(Look.gap)
                }
            }
        #endif
    }
}

#if os(macOS)
/// A newer Otium, on its way or ready to be opened. There only while there is one.
struct NewVersion: View {
    let updater: Updater

    var body: some View {
        if let coming = updater.coming {
            HStack(spacing: 10) {
                Ring(progress: coming.part, stops: false)
                VStack(alignment: .leading, spacing: 1) {
                    Text(tr("Getting {}", coming.version)).foregroundStyle(Look.ink).lineLimit(1).minimumScaleFactor(0.8)
                    Text(coming.part, format: .percent.precision(.fractionLength(0))).foregroundStyle(Look.muted).monospacedDigit()
                }
                .font(Look.detail)
                Spacer(minLength: 0)
            }
            .accessibilityElement(children: .combine)
        } else if let ready = updater.ready {
            Button { updater.restart() } label: {
                // The system's own button turns pale while another window is in front.
                Text(tr("Update to {}", ready)).font(Look.menu).fontWeight(.semibold).lineLimit(1).minimumScaleFactor(0.7)
                    .foregroundStyle(Look.onAccent).padding(.horizontal, 8).frame(maxWidth: .infinity, minHeight: 32).background(Look.accent, in: .capsule).contentShape(.capsule)
            }
            .buttonStyle(.plain)
            .help(tr("Restarts Otium. The new version also comes by itself the next time you quit."))
        }
    }
}

/// The window's own bar leaves while the player is open, and the sidebar has room for the name of a channel.
private struct WindowBar: NSViewRepresentable {
    let isHidden: Bool
    func makeNSView(context: Context) -> NSView { NSView() }
    func updateNSView(_ view: NSView, context: Context) {
        Task { @MainActor in
            view.window?.backgroundColor = Look.paperTone
            view.window?.toolbar?.isVisible = !isHidden
            view.window?.titleVisibility = isHidden ? .hidden : .visible
            view.window?.titlebarAppearsTransparent = isHidden
            // SwiftUI makes the sidebar a moment after the window, and a new minimum does not widen one that is there.
            for _ in 0..<20 {
                if let split = Self.split(in: view.window?.contentView), let side = split.arrangedSubviews.first, side.frame.width > 0 {
                    (split.delegate as? NSSplitViewController)?.splitViewItems.first?.minimumThickness = Look.sidebar
                    if side.frame.width < Look.sidebar, !split.isSubviewCollapsed(side) { split.setPosition(Look.sidebar, ofDividerAt: 0) }
                    break
                }
                try? await Task.sleep(for: .milliseconds(50))
            }
        }
    }

    private static func split(in view: NSView?) -> NSSplitView? {
        view as? NSSplitView ?? view?.subviews.lazy.compactMap { split(in: $0) }.first
    }
}
#endif

/// One sentence that leaves by itself.
struct Notice: View {
    let text: String?
    let undo: (() -> Void)?

    var body: some View {
        ZStack {
            if let text {
                HStack(spacing: Look.gap) {
                    Text(text).font(Look.detail).lineLimit(3)
                    if let undo { Button(tr("Undo"), action: undo).buttonStyle(.plain).font(Look.title).foregroundStyle(Look.accent) }
                }
                .padding(.horizontal, Look.edge).padding(.vertical, 10).glassEffect()
                    .padding(Look.gap).transition(.move(edge: .top).combined(with: .opacity))
            }
        }
        .animation(Look.spring, value: text)
        .allowsHitTesting(undo != nil)
    }
}

/// What is playing, wherever he is in the app.
struct NowBar: View {
    @Bindable var player: Player

    /// On an iPhone the title needs the room more than Next, which is one tap away and on the lock screen.
    private var isWide: Bool {
        #if os(iOS)
        UIDevice.current.userInterfaceIdiom == .pad
        #else
        true
        #endif
    }

    var body: some View {
        if let now = player.now {
            HStack(spacing: Look.gap) {
                Button { player.show() } label: {
                    HStack(spacing: Look.gap) {
                        Cover(now, player.store.covers).frame(width: 52, height: 32).clipShape(.rect(cornerRadius: 6, style: .continuous))
                        VStack(alignment: .leading, spacing: 1) {
                            Text(now.title.isEmpty ? "YouTube" : now.title).font(.system(size: 13, weight: .medium)).lineLimit(1)
                            if let channel = player.asks ? tr("Are you still there?") : now.channel { Text(channel).font(.system(size: 11)).foregroundStyle(.secondary).lineLimit(1) }
                        }
                        Spacer(minLength: 0)
                    }
                    .contentShape(.rect)
                }
                .buttonStyle(.plain)
                .accessibilityLabel(tr("Open the player") + ", \(now.title)")
                PlayButton(player: player, size: 18)
                if player.hasNext, isWide { IconButton(name: tr("Next"), symbol: "forward.fill", size: 15) { player.next() } }
                IconButton(name: tr("Close the player"), symbol: "xmark", size: 14) { player.stop() }.foregroundStyle(.secondary)
            }
            .padding(.leading, Look.edge)
            .padding(.trailing, 6)
            .overlay(alignment: .bottomLeading) {
                GeometryReader { box in
                    ZStack(alignment: .leading) {
                        Capsule().fill(.primary.opacity(0.12))
                        Capsule().fill(Look.accent).frame(width: max(2, box.size.width * (player.length > 0 ? player.time / player.length : 0)))
                    }
                    .frame(height: 2).frame(maxHeight: .infinity, alignment: .bottom)
                }
                .padding(.horizontal, 24).padding(.bottom, 1)
                .allowsHitTesting(false)
                .accessibilityHidden(true)
            }
        }
    }
}

struct PlayButton: View {
    let player: Player
    let size: CGFloat

    var body: some View {
        ZStack {
            if player.isWaiting {
                ProgressView().controlSize(.small).frame(width: 44, height: 44)
            } else {
                IconButton(name: player.isPlaying ? tr("Pause") : tr("Play"), symbol: player.isPlaying ? "pause.fill" : "play.fill", size: size) { player.toggle() }
            }
        }
    }
}
