import OtiumCore
import SwiftUI
import UniformTypeIdentifiers

/// Everything he has, or one playlist of it.
struct LibraryView: View {
    let store: Store
    let player: Player
    let playlist: Playlist.ID?

    private enum Show: String, CaseIterable { case all = "All", audio = "Songs", video = "Videos" }
    private enum Order: String, CaseIterable { case newest = "Newest", title = "Title", channel = "Channel" }

    @AppStorage("show") private var show = Show.all
    @AppStorage("order") private var order = Order.newest
    @State private var search = ""
    @State private var selection: Set<Item.ID> = []
    @State private var isAdding = false
    @State private var isPicking = false
    @State private var renaming: Item?
    @State private var renamingList: Playlist?
    @State private var filling: Set<Item.ID>?
    @State private var newName = ""

    private var list: Playlist? { playlist.flatMap { id in store.playlists.first { $0.id == id } } }
    private var everything: [Item] { list.map(store.items(in:)) ?? store.library }

    /// With only songs, or only videos, there is nothing to choose.
    private var isMixed: Bool { Set(everything.map(\.kind)).count > 1 }
    private var isSifted: Bool { isMixed && show != .all }
    private var byChannel: Bool { list == nil && order == .channel }

    private var makers: [(name: String, items: [Item])] {
        shown.reduce(into: []) { all, item in
            let name = item.channel ?? tr("Others")
            if all.last?.name == name { all[all.count - 1].items.append(item) } else { all.append((name, [item])) }
        }
    }

    private var shown: [Item] {
        var items = everything.filter { !isSifted || $0.kind.rawValue == show.rawValue.kindName }
        if !search.isEmpty { items = items.filter { "\($0.title ?? "") \($0.channel ?? "")".localizedStandardContains(search) } }
        guard list == nil else { return items }
        switch order {
        case .newest: return items
        case .title: return items.sorted { ($0.title ?? "").localizedStandardCompare($1.title ?? "") == .orderedAscending }
        case .channel: return items.sorted { ($0.channel ?? "\u{10FFFF}", $0.title ?? "") < ($1.channel ?? "\u{10FFFF}", $1.title ?? "") }
        }
    }

    var body: some View {
        content.onPaper()
            .navigationTitle(list?.name ?? tr("Library"))
            .toolbar { bar }
            .sheet(isPresented: $isAdding, onDismiss: store.endChoosing) { AddView(store: store) }
            .fileImporter(isPresented: $isPicking, allowedContentTypes: [.movie, .audio, .folder, .data], allowsMultipleSelection: true) { result in
                if case .success(let files) = result { place(store.add(files: files)) }
            }
            .dropDestination(for: URL.self) { urls, _ in
                let files = urls.filter(\.isFileURL), links = urls.filter { !$0.isFileURL }
                if !files.isEmpty { place(store.add(files: files)) }
                if !links.isEmpty { store.add(links.map(\.absoluteString).joined(separator: "\n")); isAdding = true }
                return true
            }
            .alert(tr("Rename"), isPresented: Binding { renaming != nil } set: { if !$0 { renaming = nil } }, presenting: renaming) { item in
                TextField(tr("Title"), text: $newName)
                Button(tr("Rename")) { store.rename(item.id, to: newName) }
                Button(tr("Cancel"), role: .cancel) {}
            }
            .alert(tr("Rename Playlist"), isPresented: Binding { renamingList != nil } set: { if !$0 { renamingList = nil } }, presenting: renamingList) { list in
                TextField(tr("Name"), text: $newName)
                Button(tr("Rename")) { store.rename(playlist: list.id, to: newName) }
                Button(tr("Cancel"), role: .cancel) {}
            }
            .alert(tr("New Playlist"), isPresented: Binding { filling != nil } set: { if !$0 { filling = nil } }, presenting: filling) { ids in
                TextField(tr("Name"), text: $newName)
                Button(tr("Create")) { store.addPlaylist(newName, with: shown.map(\.id).filter(ids.contains)) }
                Button(tr("Cancel"), role: .cancel) {}
            }
    }

    @ViewBuilder private var content: some View {
        if everything.isEmpty, store.playlists.isEmpty || playlist != nil {
            empty
        } else {
            rows
        }
    }

    private var empty: some View {
        VStack(spacing: Look.edge) {
            Mark().frame(width: 56, height: 56).foregroundStyle(Look.accent)
            Text(playlist == nil ? tr("Your songs and videos, offline") : tr("Add items from the library")).font(Look.headline)
            if playlist == nil {
                Button(tr("Add")) { isAdding = true }.buttonStyle(.glassProminent).controlSize(.large).foregroundStyle(Look.onAccent)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private var rows: some View {
        List(selection: $selection) {
            #if os(iOS)
            if playlist == nil, search.isEmpty { shelf }
            #endif
            if byChannel {
                ForEach(makers, id: \.name) { maker in
                    Section { ForEach(maker.items, content: row) } header: { Text(maker.name).font(Look.title).foregroundStyle(.primary) }
                }
            } else {
                ForEach(shown, content: row)
                    .onMove(perform: playlist != nil && search.isEmpty && !isSifted ? { store.move(in: playlist!, from: $0, to: $1) } : nil)
            }
        }
        .listStyle(.plain)
        .searchable(text: $search)
        #if os(macOS)
        .onDeleteCommand { if let playlist { store.take(selection, from: playlist) } else { store.discard(selection, withFiles: true) } }
        .onKeyPress(.return) { shown.first { selection.contains($0.id) }.map(act); return .handled }
        #endif
    }

    private func row(_ item: Item) -> some View {
        Row(item: item, progress: store.progress[item.id], isNow: player.now?.id == item.id, isPlaying: player.isPlaying, namesChannel: !byChannel, store: store) { act(on: item) }
            .listRowSeparator(.hidden)
            .listRowBackground(Color.clear)
            .contextMenu { menu([item.id]) }
            .swipeActions(edge: .trailing) {
                if playlist == nil {
                    Button(Device.deleteName, systemImage: "trash", role: .destructive) { store.discard([item.id], withFiles: true) }
                } else {
                    Button(tr("Take Out"), systemImage: "minus.circle", role: .destructive) { store.take([item.id], from: playlist!) }
                }
            }
            .swipeActions(edge: .leading) {
                Button(tr("Rename"), systemImage: "pencil") { ask(item) }.tint(Look.accent)
            }
    }

    #if os(iOS)
    /// On a phone the playlists sit above the list; larger screens have them at the side.
    @ViewBuilder private var shelf: some View {
        if UIDevice.current.userInterfaceIdiom == .phone, !store.playlists.isEmpty {
            ScrollView(.horizontal) {
                HStack(spacing: Look.gap) {
                    ForEach(store.playlists) { list in
                        NavigationLink {
                            LibraryView(store: store, player: player, playlist: list.id)
                        } label: {
                            PlaylistTile(list: list, store: store)
                        }
                        .buttonStyle(Press())
                        .contextMenu {
                            Button(tr("Rename Playlist"), systemImage: "pencil") { newName = list.name; renamingList = list }
                            Button(tr("Delete Playlist"), systemImage: "trash", role: .destructive) { store.remove(playlist: list.id) }
                        }
                    }
                }
                .padding(.horizontal, Look.edge)
            }
            .scrollIndicators(.hidden)
            .listRowInsets(.init(top: 4, leading: 0, bottom: Look.gap, trailing: 0))
            .listRowSeparator(.hidden)
            .listRowBackground(Color.clear)
        }
    }
    #endif

    private func act(on item: Item) {
        switch item.state {
        case .saved: player.now?.id == item.id ? player.show() : player.play(item, among: shown)
        case .failed: store.download(item.id)
        default: break
        }
    }

    private func place(_ added: [Item]) { if let playlist { store.put(added.map(\.id), in: playlist) } }

    private func ask(_ item: Item) {
        newName = item.title ?? ""
        renaming = item
    }

    @ViewBuilder private func menu(_ clicked: Set<Item.ID>) -> some View {
        let ids = clicked.isSubset(of: selection) ? selection : clicked
        let files = store.files(ids)
        if !files.isEmpty { Button(tr("Play Next"), systemImage: "text.line.first.and.arrowtriangle.forward") { player.playNext(shown.filter { ids.contains($0.id) }) } }
        if ids.count == 1, let item = ids.first.flatMap(store.item) {
            Button(tr("Rename"), systemImage: "pencil") { ask(item) }
        }
        Menu(tr("Add to Playlist"), systemImage: "text.badge.plus") {
            Button(tr("New Playlist"), systemImage: "plus") { newName = ""; filling = ids }
            ForEach(store.playlists.filter { $0.id != playlist }) { list in
                Button(list.name) { store.put(shown.map(\.id).filter(ids.contains), in: list.id) }
            }
        }
        if !files.isEmpty {
            #if os(macOS)
            Button(Device.showName, systemImage: "folder") { Device.show(files) }
            #endif
            ShareLink(tr("Share File"), items: files)
        }
        let links = shown.filter { ids.contains($0.id) }.compactMap(\.link)
        if !links.isEmpty { ShareLink(tr("Share Link"), items: links) }
        Divider()
        if let playlist { Button(tr("Take Out of Playlist"), systemImage: "minus.circle") { store.take(ids, from: playlist) } }
        Button(tr("Remove from Library"), systemImage: "eye.slash") { store.discard(ids, withFiles: false) }
        if !files.isEmpty { Button(Device.deleteName, systemImage: "trash", role: .destructive) { store.discard(ids, withFiles: true) } }
    }

    /// The iPad's tabs sit in the middle of the bar, so its two sides share the buttons and Add is never hidden.
    private var side: ToolbarItemPlacement {
        #if os(iOS)
        if UIDevice.current.userInterfaceIdiom == .pad { return .topBarLeading }
        #endif
        return .primaryAction
    }

    @ToolbarContentBuilder private var bar: some ToolbarContent {
        if isMixed {
            ToolbarItem(placement: .principal) {
                Picker(tr("Show"), selection: $show) { ForEach(Show.allCases, id: \.self) { Text(tr($0.rawValue)) } }.pickerStyle(.segmented).labelsHidden().fixedSize()
            }
        }
        ToolbarItemGroup(placement: side) {
            if !shown.isEmpty {
                Button(tr("Play All"), systemImage: "play.fill") { player.playAll(shown) }.tint(Look.ink)
                Button(tr("Shuffle"), systemImage: "shuffle") { player.playAll(shown, shuffled: true) }.tint(Look.ink)
            }
            Menu(playlist == nil ? tr("Order") : tr("Playlist"), systemImage: playlist == nil ? "line.3.horizontal.decrease" : "ellipsis") {
                if playlist == nil { Picker(tr("Order"), selection: $order) { ForEach(Order.allCases, id: \.self) { Text(tr($0.rawValue)) } }.pickerStyle(.inline) }
                if let list {
                    Button(tr("Rename Playlist"), systemImage: "pencil") { newName = list.name; renamingList = list }
                    Button(tr("Delete Playlist"), systemImage: "trash", role: .destructive) { store.remove(playlist: list.id) }
                }
            }
            .tint(Look.ink)
        }
        ToolbarSpacer(.fixed, placement: .primaryAction)
        ToolbarItem(placement: .primaryAction) {
            Menu(tr("Add"), systemImage: "plus") {
                Button(tr("YouTube Links"), systemImage: "link") { isAdding = true }
                Button(tr("Files"), systemImage: "folder") { isPicking = true }
                Button(tr("New Playlist"), systemImage: "music.note.list") { newName = ""; filling = [] }
            }
            .tint(Look.ink)
        }
    }
}

private extension String { var kindName: String { self == "Songs" ? "audio" : "video" } }

struct PlaylistTile: View {
    let list: Playlist
    let store: Store

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Group {
                if let first = store.items(in: list).first { Cover(first, store.covers) } else {
                    Rectangle().fill(Look.fill).overlay { Image(systemName: "music.note.list").foregroundStyle(.secondary) }
                }
            }
            .frame(width: 136, height: 77).clipShape(.rect(cornerRadius: Look.gap, style: .continuous))
            Text(list.name).font(Look.title).lineLimit(1)
        }
        .frame(width: 136, alignment: .leading)
    }
}

struct Row: View {
    let item: Item
    let progress: Double?
    let isNow: Bool
    let isPlaying: Bool
    var namesChannel = true
    let store: Store
    let act: () -> Void

    var body: some View {
        HStack(spacing: Look.gap) {
            Button(action: act) {
                HStack(spacing: Look.gap) {
                    cover
                    VStack(alignment: .leading, spacing: 3) {
                        Text(item.title ?? item.link?.absoluteString ?? "").font(Look.title).lineLimit(2).foregroundStyle(isNow ? AnyShapeStyle(Look.accent) : AnyShapeStyle(.primary))
                        if !detail.isEmpty { Text(detail).font(Look.detail).foregroundStyle(.secondary).lineLimit(2) }
                    }
                    .multilineTextAlignment(.leading)
                    Spacer(minLength: 0)
                }
                .contentShape(.rect)
            }
            .buttonStyle(.plain)
            trailing
        }
        .padding(.vertical, 3)
    }

    private var cover: some View {
        Cover(item, store.covers)
            .frame(width: Look.cover.width, height: Look.cover.height)
            .overlay {
                if isNow {
                    Color.black.opacity(0.45)
                    Image(systemName: "waveform").font(.system(size: 18, weight: .semibold)).foregroundStyle(.white).symbolEffect(.variableColor.iterative, isActive: isPlaying)
                }
            }
            .overlay(alignment: .bottomLeading) {
                if item.position > 0, let seconds = item.seconds, seconds > 0 {
                    GeometryReader { box in
                        Rectangle().fill(Look.accent).frame(width: box.size.width * min(1, item.position / Double(seconds)), height: 3).frame(maxHeight: .infinity, alignment: .bottom)
                    }
                }
            }
            .overlay(alignment: .bottomTrailing) {
                if let seconds = item.seconds {
                    HStack(spacing: 3) {
                        if item.kind == .audio { Image(systemName: "music.note").accessibilityLabel(tr("Song")) }
                        Text(Look.clock(Double(seconds)))
                    }
                    .font(Look.badge).foregroundStyle(.white).padding(.horizontal, 5).padding(.vertical, 2)
                    .background(Look.overPicture, in: .rect(cornerRadius: 5)).padding(4)
                }
            }
            .clipShape(.rect(cornerRadius: Look.corner, style: .continuous))
    }

    private var detail: String {
        switch item.state {
        case .failed(let message): tr(message)
        case .waiting where store.isOffline: facts([tr("No connection.")])
        case .waiting: facts([tr("Waiting"), store.shared.format(item.formatID).label])
        case .saving: facts([progress.map { $0.formatted(.percent.precision(.fractionLength(0))) } ?? tr("Starting"), store.shared.format(item.formatID).label])
        case .saved, .ready: namesChannel ? item.channel ?? item.file?.pathExtension.uppercased() ?? "" : ""
        }
    }

    private func facts(_ parts: [String?]) -> String { parts.compactMap(\.self).joined(separator: " · ") }

    @ViewBuilder private var trailing: some View {
        switch item.state {
        case .waiting, .saving:
            Button { store.stop(item.id) } label: { Ring(progress: item.state == .waiting ? 0 : progress).frame(minWidth: Look.control, minHeight: Look.control).contentShape(.rect) }
                .buttonStyle(Press()).accessibilityLabel(tr("Stop")).help(tr("Stop"))
        case .failed:
            IconButton(name: tr("Try again"), symbol: "arrow.clockwise", size: 15) { store.download(item.id) }
        case .saved, .ready: EmptyView()
        }
    }
}

/// Fills as the download advances; turns while the engine is still asking YouTube.
struct Ring: View {
    let progress: Double?
    var stops = true
    @Environment(\.accessibilityReduceMotion) private var still

    var body: some View {
        TimelineView(.animation(paused: progress != nil || still)) { time in
            let turn = time.date.timeIntervalSinceReferenceDate.truncatingRemainder(dividingBy: 1)
            ZStack {
                Circle().stroke(Look.fill, lineWidth: Look.ring)
                Circle()
                    .trim(from: 0, to: progress ?? 0.2)
                    .stroke(Look.accent, style: StrokeStyle(lineWidth: Look.ring, lineCap: .round))
                    .rotationEffect(.degrees(progress == nil ? turn * 360 - 90 : -90))
                    .animation(Look.spring, value: progress)
                if stops { RoundedRectangle(cornerRadius: 1.5).fill(.secondary).frame(width: 7, height: 7) }
            }
        }
        .frame(width: 22, height: 22)
        .accessibilityValue(progress.map { $0.formatted(.percent.precision(.fractionLength(0))) } ?? tr("Starting"))
    }
}

/// The app's sign: a play triangle turned down, landing on a line.
struct Mark: Shape {
    func path(in rect: CGRect) -> Path {
        let unit = min(rect.width, rect.height) / 100
        func at(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: rect.midX + (x - 50) * unit, y: rect.midY + (y - 50) * unit) }
        var triangle = Path()
        triangle.move(to: at(24, 22))
        triangle.addLine(to: at(76, 22))
        triangle.addLine(to: at(50, 62))
        triangle.closeSubpath()
        var path = triangle.union(triangle.strokedPath(StrokeStyle(lineWidth: 10 * unit, lineJoin: .round)))
        path.addRoundedRect(in: CGRect(origin: at(18, 76), size: CGSize(width: 64 * unit, height: 9 * unit)), cornerSize: CGSize(width: 4.5 * unit, height: 4.5 * unit))
        return path
    }
}
