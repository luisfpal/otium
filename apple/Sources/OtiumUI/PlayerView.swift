import OtiumCore
import SwiftUI
import UniformTypeIdentifiers

/// Only what is playing. Everything else leaves after a moment.
struct PlayerView: View {
    let player: Player
    let youTube: YouTube
    /// Shows a page of YouTube's.
    let visit: (URL) -> Void

    /// What the line under the finger is setting.
    enum Line { case time, speed, sleep }

    @State private var line = Line.time
    @State private var showsControls = true
    @State private var showsQueue = false
    @State private var touched = Date.now
    /// How long the buttons stay after the last touch, in seconds.
    @State private var patience = 4.0
    @State private var pulled: CGFloat = 0
    @State private var isTurned = false
    @FocusState private var hasKeys: Bool
    @Environment(\.accessibilityVoiceOverEnabled) private var voiceOver

    private var isVideo: Bool { player.now?.kind == .video }

    var body: some View {
        GeometryReader { box in
            let wide = box.size.width > box.size.height
            ZStack {
                if wide && isVideo { film } else { page(box.size) }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            // One picture for every shape of the screen: it moves, it is never made again.
            .backgroundPreferenceValue(Spot.self) { spot in
                GeometryReader { all in
                    Color.black
                    if isVideo {
                        let place = wide || spot == nil ? CGRect(origin: .zero, size: all.size) : all[spot!]
                        picture.frame(width: place.width, height: place.height).position(x: place.midX, y: place.midY)
                    }
                }
                .ignoresSafeArea()
            }
        }
        .foregroundStyle(.white)
        .environment(\.colorScheme, .dark)
        .offset(y: pulled)
        .gesture(DragGesture(minimumDistance: 20).onChanged { pull in
            if pull.translation.height > abs(pull.translation.width) { pulled = max(0, pull.translation.height) }
        }.onEnded { pull in
            let leaves = pulled > 0 && (pull.translation.height > 140 || pull.predictedEndTranslation.height > 400)
            withAnimation(Look.spring) { pulled = 0; if leaves { player.isOpen = false } }
        })
        .sheet(isPresented: $showsQueue) { QueueView(player: player) }
        .task(id: touched) { await rest() }
        .onChange(of: player.isPlaying) { touch() }
        .onChange(of: player.isOpen) { touch() }
        #if os(iOS)
        .onChange(of: player.isOpen) { if !player.isOpen, isTurned { turnPhone(.portrait) } }
        .statusBarHidden(player.isOpen && !showsControls)
        .persistentSystemOverlays(showsControls || !player.isOpen ? .automatic : .hidden)
        #else
        .focusable(player.isOpen).focusEffectDisabled().focused($hasKeys)
        .onChange(of: player.isOpen, initial: true) { hasKeys = player.isOpen }
        .onKeyPress(.space) { player.toggle(); return .handled }
        .onKeyPress(.leftArrow) { player.skipBack(); touch(); return .handled }
        .onKeyPress(.rightArrow) { player.skipAhead(); touch(); return .handled }
        .onKeyPress(.escape) { player.isOpen = false; return .handled }
        .onKeyPress("f") { NSApp.keyWindow?.toggleFullScreen(nil); return .handled }
        .onKeyPress("j") { player.skipBack(); touch(); return .handled }
        .onKeyPress("l") { player.skipAhead(); touch(); return .handled }
        .onKeyPress("k") { player.toggle(); return .handled }
        .onContinuousHover { _ in touch() }
        #endif
    }

    /// The buttons wait while he reads a menu.
    private func read() {
        patience = 30
        touched = .now
    }

    private func touch() {
        patience = 4
        touched = .now
        if !showsControls { withAnimation(Look.spring) { showsControls = true } }
    }

    private func rest() async {
        try? await Task.sleep(for: .seconds(patience))
        guard !Task.isCancelled else { return }
        withAnimation(Look.spring) {
            line = .time
            if isVideo, player.isPlaying, !voiceOver { showsControls = false }
        }
    }

    // MARK: Sideways: the video is the screen

    private var film: some View {
        ZStack {
            Color.clear
            if showsControls {
                Color.black.opacity(0.5).ignoresSafeArea().allowsHitTesting(false)
                VStack(spacing: 0) {
                    top(wide: true)
                    Spacer()
                    controls(wide: true).frame(maxWidth: 760)
                }
                .padding(Look.edge)
                .transition(.opacity)
            }
            problem
        }
        .contentShape(.rect)
        .onTapGesture { if showsControls { withAnimation(Look.spring) { showsControls = false } } else { touch() } }
    }

    // MARK: Upright: the picture, and under it the hand

    private func page(_ size: CGSize) -> some View {
        VStack(spacing: 0) {
            top(wide: false).opacity(showsControls ? 1 : 0)
            Spacer(minLength: 0)
            if isVideo {
                Color.clear.aspectRatio(16 / 9, contentMode: .fit).frame(maxWidth: .infinity)
                    .anchorPreference(key: Spot.self, value: .bounds) { $0 }
                    .overlay { problem }
                    .padding(.horizontal, -24)
            } else if let now = player.now {
                Cover(now, player.store.covers)
                    .aspectRatio(16 / 9, contentMode: .fit)
                    .clipShape(.rect(cornerRadius: Look.bigCorner, style: .continuous))
                    .frame(maxWidth: 560, maxHeight: size.height * 0.45)
                    .overlay { problem }
                    .scaleEffect(player.isPlaying ? 1 : 0.94)
                    .animation(Look.spring, value: player.isPlaying)
            }
            Spacer(minLength: Look.edge)
            // Two parts of the room below, one above: the picture sits where the eye rests.
            Spacer(minLength: 0)
            VStack(spacing: Look.edge) {
                HStack(spacing: Look.gap) {
                    names.lineLimit(2)
                    if let link = player.now?.watched { follow(link) }
                }
                controls(wide: false)
            }
            .frame(maxWidth: 560)
            .opacity(showsControls ? 1 : 0)
        }
        .padding(.horizontal, 24)
        .padding(.bottom, Look.edge)
        .contentShape(.rect)
        .onTapGesture { touch() }
    }

    // MARK: Parts

    private var picture: some View {
        ZStack {
            player.backend.view
            if player.time == 0 || player.isWithoutAddress, player.isWaiting || player.failure != nil, let now = player.now {
                Cover(now, player.store.covers).aspectRatio(16 / 9, contentMode: .fit).overlay { Color.black.opacity(0.4) }
            }
            if let said = player.said { Said(text: said, isLifted: showsControls) }
            if player.isWaiting, player.failure == nil {
                ProgressView().controlSize(.large).tint(.white)
            }
        }
    }

    /// Over the buttons' shade, or neither eye nor finger reaches it.
    @ViewBuilder private var problem: some View {
        if player.asks {
            VStack(spacing: Look.edge) {
                Text(tr("Are you still there?")).font(Look.headline)
                Button { player.play(); touch() } label: { Text(tr("Keep playing")).font(Look.title).foregroundStyle(.black).padding(.horizontal, 20).frame(minHeight: Look.control + 8).background(.white, in: .capsule).contentShape(.capsule) }
                    .buttonStyle(Press())
            }
            .padding(24).background(Look.overPicture, in: .rect(cornerRadius: Look.bigCorner, style: .continuous))
        } else if let failure = player.failure {
            VStack(spacing: Look.edge) {
                Text(tr(failure)).font(Look.headline).multilineTextAlignment(.center)
                if player.now?.id == nil {
                    HStack(spacing: Look.gap) {
                        way(tr("Try Again")) { player.play() }
                        way(tr("Watch on YouTube")) { player.watchOnYouTube() }
                    }
                }
            }
            .padding(24).background(Look.overPicture, in: .rect(cornerRadius: Look.bigCorner, style: .continuous))
        }
    }

    private func way(_ name: String, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(name).font(Look.title).padding(.horizontal, Look.edge).frame(minHeight: Look.control + 4).background(.white.opacity(0.18), in: .capsule).contentShape(.capsule) }
            .buttonStyle(Press())
    }

    private func top(wide: Bool) -> some View {
        HStack {
            IconButton(name: tr("Close"), symbol: "chevron.down", size: 18) { player.isOpen = false }
            if wide { names.lineLimit(1) } else { Spacer() }
            if player.canFloat { IconButton(name: tr("Picture in picture"), symbol: "pip.enter", size: 17) { player.float() } }
            #if os(macOS)
            if isVideo { IconButton(name: tr("Full screen"), symbol: "arrow.up.left.and.arrow.down.right", size: 15) { NSApp.keyWindow?.toggleFullScreen(nil) } }
            #else
            if isVideo, UIDevice.current.userInterfaceIdiom == .phone {
                IconButton(name: wide ? tr("Leave full screen") : tr("Full screen"), symbol: wide ? "arrow.down.right.and.arrow.up.left" : "arrow.up.left.and.arrow.down.right", size: 15) { turnPhone(wide ? .portrait : .landscapeRight) }
            }
            #endif
            if isVideo, player.choices.contains(where: { $0.kind == .words }) || player.choices.count > 1 || player.now?.file != nil { ChoiceMenu(player: player, read: read) }
            if let link = player.now?.watched, !player.isLive { SaveMenu(player: player, link: link, read: read) }
            if let item = player.now?.id.flatMap(player.store.item) { OwnMenu(store: player.store, item: item, read: read).id(item.id) } // Closes when the next one starts: a tap meant for this one must not delete the other.
        }
    }

    #if os(iOS)
    /// Sideways without turning the phone, also when its rotation is locked.
    private func turnPhone(_ way: UIInterfaceOrientationMask) {
        isTurned = way != .portrait
        let scene = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first
        scene?.requestGeometryUpdate(.iOS(interfaceOrientations: way))
    }
    #endif

    private var names: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(player.now?.title ?? "").font(Look.headline)
            if let channel = player.now?.channel {
                // Whose video this is leads to the rest of theirs. What is saved has nothing to do with YouTube.
                if player.now?.watched != nil, let maker = youTube.about?.maker.flatMap({ URL(string: "https://www.youtube.com/channel/\($0.id)") }) ?? player.now?.maker {
                    Button { visit(maker.appending(path: "videos")) } label: {
                        HStack(spacing: 4) { Text(channel).lineLimit(1); Image(systemName: "chevron.right").imageScale(.small).fontWeight(.semibold) }.contentShape(.rect)
                    }
                    .buttonStyle(Press()).font(Look.detail).foregroundStyle(Look.faint).accessibilityLabel(tr("More from {}", channel)).help(tr("More from {}", channel))
                } else { Text(channel).font(Look.detail).foregroundStyle(Look.faint).lineLimit(1) }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private func controls(wide: Bool) -> some View {
        VStack(spacing: Look.gap) {
            if let link = player.now?.watched { thoughts(link, wide: wide) }
            switch line {
            case .time: TimeLine(player: player) { touch() }
            case .speed:
                ValueLine(value: player.speed, range: Player.speeds, step: 0.05, label: "\(player.speed.formatted(.number.precision(.fractionLength(0...2))))×", name: tr("Speed"), normal: 1) { player.set(speed: $0); touch() }
            case .sleep:
                let place = wide ? AnyLayout(HStackLayout(spacing: Look.edge)) : AnyLayout(VStackLayout(spacing: Look.gap))
                place {
                    ValueLine(value: player.sleepMinutes, range: 0...Player.farthestSleep, step: 5, label: player.sleepMinutes == 0 ? tr("Off") : tr("{} min", Int(player.sleepMinutes)), name: tr("Sleep after"), normal: 0) { minutes in
                        player.set(sleep: minutes < 1 ? nil : .at(.now.addingTimeInterval(minutes * 60)))
                        touch()
                    }
                    .opacity(player.sleep == .endOfThis ? 0.4 : 1)
                    let isEnd = player.sleep == .endOfThis
                    Button { player.set(sleep: isEnd ? nil : .endOfThis); touch() } label: {
                        Text(tr("At the end of this one")).font(.system(size: 15, weight: .semibold)).foregroundStyle(isEnd ? .black : .white).fixedSize()
                            .padding(.horizontal, 20).frame(height: 44).background(isEnd ? AnyShapeStyle(Look.accent) : AnyShapeStyle(.white.opacity(0.14)), in: .capsule)
                    }
                    .buttonStyle(Press()).accessibilityAddTraits(isEnd ? .isSelected : [])
                }
                .padding(.bottom, wide ? 0 : Look.gap)
            }
            HStack {
                IconButton(name: tr("Previous"), symbol: "backward.fill", size: 20) { player.previous(); touch() }.frame(maxWidth: .infinity)
                IconButton(name: tr("Back {} seconds", player.back), symbol: "\(player.back).arrow.trianglehead.counterclockwise", size: 22) { player.skipBack(); touch() }.frame(maxWidth: .infinity)
                Button { player.toggle(); touch() } label: {
                    Image(systemName: player.isPlaying ? "pause.fill" : "play.fill").font(.system(size: 26)).foregroundStyle(.black)
                        .contentTransition(.symbolEffect(.replace))
                        .frame(width: 64, height: 64).background(.white, in: .circle)
                }
                .buttonStyle(Press()).accessibilityLabel(player.isPlaying ? tr("Pause") : tr("Play")).frame(maxWidth: .infinity)
                IconButton(name: tr("Forward {} seconds", player.ahead), symbol: "\(player.ahead).arrow.trianglehead.clockwise", size: 22) { player.skipAhead(); touch() }.frame(maxWidth: .infinity)
                IconButton(name: tr("Next"), symbol: "forward.fill", size: 20) { player.next(); touch() }.frame(maxWidth: .infinity)
                    .disabled(!player.hasNext).opacity(player.hasNext ? 1 : 0.3)
            }
            HStack {
                chip(tr("Speed"), on: player.speed != 1 || line == .speed, action: { turn(.speed) }) {
                    Text("\(player.speed.formatted(.number.precision(.fractionLength(0...2))))×").font(.system(size: 15, weight: .semibold)).monospacedDigit()
                }
                chip(repeatName, on: player.queue.repeat != .off, action: { player.turnRepeat(); touch() }) {
                    Image(systemName: player.queue.repeat == .one ? "repeat.1" : "repeat").font(.system(size: 17, weight: .medium))
                }
                sleepChip
                if player.qualities.count > 1 {
                    QualityMenu(player: player, read: read).frame(maxWidth: .infinity)
                }
                if player.films.count > 1 || player.queue.items.contains(where: { $0 != player.queue.now }) {
                    chip(tr("Up next"), on: false, action: { showsQueue = true }) { Image(systemName: "list.bullet").font(.system(size: 17, weight: .medium)) }
                }
            }
        }
    }

    /// Follows who made the video.
    @ViewBuilder private func follow(_ link: URL) -> some View {
        let maker = youTube.about?.maker
        if maker != nil || !youTube.isSignedIn {
            let isOn = maker?.isOn == true
            Button { touch(); if youTube.isSignedIn { youTube.follow(); if isOn, let maker { player.store.say(tr("Unsubscribed from {}", maker.title)) { youTube.follow() } } } else { youTube.mark(link, title: player.now?.title) } } label: {
                Text(isOn ? tr("Subscribed") : tr("Subscribe")).font(.system(size: 14, weight: .semibold)).foregroundStyle(isOn ? .white : .black).fixedSize()
                    .padding(.horizontal, 14).frame(height: 34).background(.white.opacity(isOn ? 0.16 : 1), in: .capsule).contentShape(.capsule)
            }
            .buttonStyle(Press()).accessibilityAddTraits(isOn ? .isSelected : [])
        }
    }

    /// What he can do with a video of YouTube's, as under the video there.
    private func thoughts(_ link: URL, wide: Bool) -> some View {
        let like = youTube.like
        func rate(_ how: String) { touch(); if youTube.isSignedIn { youTube.rate(how) } else { youTube.mark(link, title: player.now?.title) } }
        return HStack(spacing: wide ? 4 : 0) {
            if wide { follow(link); Spacer() }
            Group {
                IconButton(name: like == "LIKE" ? tr("Take the like back") : tr("Like"), symbol: like == "LIKE" ? "hand.thumbsup.fill" : "hand.thumbsup", on: like == "LIKE") { rate("LIKE") }
                IconButton(name: like == "DISLIKE" ? tr("Take the dislike back") : tr("Dislike"), symbol: like == "DISLIKE" ? "hand.thumbsdown.fill" : "hand.thumbsdown", on: like == "DISLIKE") { rate("DISLIKE") }
                IconButton(name: tr("Add to a YouTube playlist"), symbol: "bookmark") { read(); youTube.mark(link, title: player.now?.title) }
                ShareLink(item: link) { Image(systemName: "square.and.arrow.up").font(.system(size: 17, weight: .medium)).foregroundStyle(.white).frame(minWidth: 44, minHeight: 44).contentShape(.rect) }
                    .buttonStyle(Press()).accessibilityLabel(tr("Share")).help(tr("Share"))
                    .simultaneousGesture(TapGesture().onEnded(read))
            }
            .frame(maxWidth: wide ? nil : .infinity)
        }
    }

    private var sleepChip: some View {
        chip(tr("Sleep timer"), on: player.sleep != nil || line == .sleep, action: { turn(.sleep) }) {
            HStack(spacing: 4) {
                Image(systemName: player.sleep == nil ? "moon" : "moon.fill").font(.system(size: 17, weight: .medium))
                if player.sleep == .endOfThis { Text(tr("End")) } else if player.sleep != nil { TimelineView(.everyMinute) { _ in Text("\(Int(player.sleepMinutes))") } }
            }
            .font(.system(size: 15, weight: .semibold)).monospacedDigit()
        }
    }

    private var repeatName: String {
        switch player.queue.repeat { case .off: tr("Repeat, off"); case .all: tr("Repeat all"); case .one: tr("Repeat this one") }
    }

    private func turn(_ to: Line) {
        withAnimation(Look.spring) { line = line == to ? .time : to }
        touch()
    }

    private func chip(_ name: String, on: Bool, action: @escaping () -> Void, @ViewBuilder _ label: () -> some View) -> some View {
        Button(action: action) { label().foregroundStyle(on ? AnyShapeStyle(Look.accent) : AnyShapeStyle(Look.faint)).frame(minWidth: 56, minHeight: 44).contentShape(.rect) }
            .buttonStyle(Press()).accessibilityLabel(name).help(name).frame(maxWidth: .infinity)
    }
}

/// Where the picture goes when the screen is upright.
private struct Spot: PreferenceKey {
    static let defaultValue: Anchor<CGRect>? = nil
    static func reduce(value: inout Anchor<CGRect>?, nextValue: () -> Anchor<CGRect>?) { value = value ?? nextValue() }
}

/// The words being said, over the picture. They step up while the buttons are there.
private struct Said: View {
    let text: String
    let isLifted: Bool

    var body: some View {
        GeometryReader { box in
            let isFilm = box.size.height > 500 || box.size.width > 640
            Text(text)
                .font(.system(size: min(max(15, box.size.width * 0.026), 34), weight: .medium)).multilineTextAlignment(.center)
                .padding(.horizontal, 10).padding(.vertical, 4)
                .background(Look.overPicture, in: .rect(cornerRadius: Look.corner, style: .continuous))
                .frame(maxWidth: box.size.width * 0.86)
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .bottom)
                .padding(.bottom, isFilm ? (isLifted ? 190 : 28) : 8)
        }
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}

/// How sharp the picture may be. Alone it follows the connection.
private struct QualityMenu: View {
    let player: Player
    let read: () -> Void

    var body: some View {
        Menu {
            Section(tr("Quality")) {
                Toggle(player.quality == nil ? player.height.map { tr("Auto") + " (\($0)p)" } ?? tr("Auto") : tr("Auto"), isOn: Binding { player.quality == nil } set: { _ in player.set(quality: nil) })
                ForEach(player.qualities, id: \.self) { height in
                    Toggle(Self.name(height), isOn: Binding { player.quality == height } set: { _ in player.set(quality: height) })
                }
            }
            .onAppear(perform: read)
        } label: {
            Text(player.quality.map(Self.name) ?? tr("Auto")).font(.system(size: 15, weight: .semibold)).fixedSize()
                .foregroundStyle(player.quality == nil ? AnyShapeStyle(Look.faint) : AnyShapeStyle(Look.accent))
                .frame(minWidth: 56, minHeight: 44).contentShape(.rect)
        }
        .menuStyle(.button).buttonStyle(.plain).menuIndicator(.hidden)
        .accessibilityLabel(tr("Quality")).help(tr("Quality"))
    }

    static func name(_ height: Int) -> String { height == 2160 ? "4K" : "\(height)p" }
}

/// Saves what he is watching. The last format he used is first.
private struct SaveMenu: View {
    let player: Player
    let link: URL
    let read: () -> Void

    private var saving: Item? { player.store.items.first { $0.link == link && $0.state != .ready } }

    var body: some View {
        Menu {
            ForEach(Format.Kind.allCases, id: \.self) { kind in
                Section(kind == .video ? tr("Video") : tr("Audio")) {
                    ForEach(player.store.shared.formats(of: kind)) { format in
                        Button(format.label) { player.store.save(link, title: player.now?.title, channel: player.now?.channel, as: format) }
                    }
                }
                .onAppear(perform: read)
            }
        } label: {
            Group {
                if let saving, saving.isUnfinished { Ring(progress: player.store.progress[saving.id]) } else {
                    Image(systemName: saving?.file != nil ? "checkmark.circle.fill" : "arrow.down.circle").font(.system(size: 20, weight: .medium)).foregroundStyle(.white)
                }
            }
            .frame(minWidth: 44, minHeight: 44).contentShape(.rect)
        }
        .menuStyle(.button).buttonStyle(.plain).menuIndicator(.hidden)
        .accessibilityLabel(tr("Save")).help(tr("Save"))
    }
}

/// What he can do with something of his own while it plays.
private struct OwnMenu: View {
    let store: Store
    let item: Item
    let read: () -> Void
    @State private var isNaming = false
    @State private var name = ""

    var body: some View {
        Menu {
            Section(tr("Add to Playlist")) {
                ForEach(store.playlists) { list in
                    Toggle(list.name, isOn: Binding { list.items.contains(item.id) } set: { $0 ? store.put([item.id], in: list.id) : store.take([item.id], from: list.id) })
                }
                Button(tr("New Playlist"), systemImage: "plus") { name = ""; isNaming = true }
            }
            .onAppear(perform: read)
            Section {
                if let link = item.link { ShareLink(tr("Share Link"), item: link) }
                if let file = item.file { ShareLink(tr("Share File"), item: file) }
                #if os(macOS)
                if let file = item.file { Button(Device.showName, systemImage: "folder") { Device.show([file]) } }
                #endif
            }
            Section {
                Button(tr("Remove from Library"), systemImage: "eye.slash") { store.discard([item.id], withFiles: false) }
                if item.file != nil { Button(Device.deleteName, systemImage: "trash", role: .destructive) { store.discard([item.id], withFiles: true) } }
            }
        } label: {
            Image(systemName: "ellipsis.circle").font(.system(size: 18, weight: .medium)).foregroundStyle(.white).frame(minWidth: 44, minHeight: 44).contentShape(.rect)
        }
        .menuStyle(.button).buttonStyle(.plain).menuIndicator(.hidden)
        .accessibilityLabel(tr("More")).help(tr("More"))
        .alert(tr("New Playlist"), isPresented: $isNaming) {
            TextField(tr("Name"), text: $name)
            Button(tr("Create")) { store.addPlaylist(name, with: [item.id]) }
            Button(tr("Cancel"), role: .cancel) {}
        }
    }
}

/// Subtitles and languages. A file he has can also take subtitles from another file.
private struct ChoiceMenu: View {
    let player: Player
    let read: () -> Void
    @State private var isPicking = false

    var body: some View {
        let words = player.choices.filter { $0.kind == .words }, sounds = player.choices.filter { $0.kind == .sound }
        Menu {
            Section(tr("Subtitles")) {
                if !words.isEmpty {
                    Toggle(tr("Off"), isOn: Binding { !words.contains(where: \.isOn) } set: { _ in player.choose(nil, .words) })
                    ForEach(words) { choice in Toggle(choice.name, isOn: Binding { choice.isOn } set: { _ in player.choose(choice.id, .words) }) }
                }
                if player.now?.file != nil { Button(tr("From a File"), systemImage: "folder") { isPicking = true } }
            }
            .onAppear(perform: read)
            if sounds.count > 1 {
                Section(tr("Language")) {
                    ForEach(sounds) { choice in Toggle(choice.name, isOn: Binding { choice.isOn } set: { _ in player.choose(choice.id, .sound) }) }
                }
            }
        } label: {
            Image(systemName: words.contains(where: \.isOn) ? "captions.bubble.fill" : "captions.bubble").font(.system(size: 17, weight: .medium)).foregroundStyle(.white)
                .frame(minWidth: 44, minHeight: 44).contentShape(.rect)
        }
        .menuStyle(.button).buttonStyle(.plain).menuIndicator(.hidden)
        .accessibilityLabel(tr("Subtitles and language")).help(tr("Subtitles and language"))
        .fileImporter(isPresented: $isPicking, allowedContentTypes: ["srt", "ass", "ssa", "vtt"].compactMap { UTType(filenameExtension: $0) }) { result in
            if case .success(let file) = result { player.add(subtitles: file) }
        }
    }
}

/// A line that follows the finger, with a thumb that grows while held.
struct Slide: View {
    let fraction: Double
    let name: String
    let value: String
    let move: (Double, Bool) -> Void
    @State private var held = false

    var body: some View {
        GeometryReader { box in
            let width = box.size.width, at = width * min(max(fraction, 0), 1)
            ZStack(alignment: .leading) {
                Capsule().fill(.white.opacity(0.22)).frame(height: held ? 8 : 4)
                Capsule().fill(.white).frame(width: at, height: held ? 8 : 4)
                Circle().fill(.white).frame(width: held ? 20 : 12, height: held ? 20 : 12).offset(x: at - (held ? 10 : 6))
            }
            .frame(maxHeight: .infinity)
            .contentShape(.rect)
            .gesture(DragGesture(minimumDistance: 0).onChanged { touch in
                if !held { withAnimation(Look.spring) { held = true } }
                move(min(max(touch.location.x / max(width, 1), 0), 1), false)
            }.onEnded { touch in
                withAnimation(Look.spring) { held = false }
                move(min(max(touch.location.x / max(width, 1), 0), 1), true)
            })
        }
        .frame(height: 44)
        .accessibilityElement()
        .accessibilityLabel(name)
        .accessibilityValue(value)
        .accessibilityAdjustableAction { way in move(min(max(fraction + (way == .increment ? 0.05 : -0.05), 0), 1), true) }
    }
}

private struct TimeLine: View {
    let player: Player
    let touch: () -> Void
    @State private var dragged: Double?

    var body: some View {
        let time = dragged ?? player.time
        HStack(spacing: Look.gap) {
            if player.isLive {
                Text(tr("Live")).foregroundStyle(Look.accent).frame(height: 44)
            } else {
                Text(Look.clock(time)).frame(minWidth: 44, alignment: .leading)
                Slide(fraction: player.length > 0 ? time / player.length : 0, name: tr("Position"), value: tr("{} of {}", Look.clock(time), Look.clock(player.length))) { fraction, done in
                    touch()
                    dragged = done ? nil : fraction * player.length
                    if done { player.seek(to: fraction * player.length) }
                }
                .disabled(player.length <= 0)
                Text("-" + Look.clock(player.length - time)).frame(minWidth: 44, alignment: .trailing)
            }
        }
        .font(.system(size: 12, weight: .medium)).monospacedDigit().foregroundStyle(Look.faint)
    }
}

/// The same line, setting a number: minus, the track, plus, and the number where the time was.
private struct ValueLine: View {
    let value: Double
    let range: ClosedRange<Double>
    let step: Double
    let label: String
    let name: String
    let normal: Double
    let set: (Double) -> Void

    var body: some View {
        HStack(spacing: 4) {
            IconButton(name: tr("Less"), symbol: "minus", size: 16) { change(-step) }.buttonRepeatBehavior(.enabled)
            Slide(fraction: (value - range.lowerBound) / (range.upperBound - range.lowerBound), name: name, value: label) { fraction, _ in
                put(range.lowerBound + fraction * (range.upperBound - range.lowerBound))
            }
            IconButton(name: tr("More"), symbol: "plus", size: 16) { change(step) }.buttonRepeatBehavior(.enabled)
            Text(label).font(.system(size: 13, weight: .semibold)).monospacedDigit().frame(minWidth: 56, alignment: .trailing)
                .onTapGesture(count: 2) { set(normal) }
        }
    }

    private func change(_ by: Double) { put(value + by) }
    private func put(_ new: Double) { set(min(max(((new / step).rounded() * step), range.lowerBound), range.upperBound)) }
}

/// What plays after this.
struct QueueView: View {
    let player: Player
    @Environment(\.dismiss) private var dismiss

    /// The videos that stood below the one he picked.
    private var films: some View {
        List {
            GoesOn(player: player).listRowSeparator(.hidden).listRowBackground(Color.clear)
            ForEach(Array(player.films.enumerated()).dropFirst(player.at), id: \.element.link) { at, film in
                Button { player.see(at, opens: true); dismiss() } label: {
                    HStack(spacing: Look.gap) {
                        Cover(Now(link: film.link, title: film.title, kind: .video), player.store.covers).frame(width: Look.cover.width, height: Look.cover.height).clipShape(.rect(cornerRadius: Look.corner, style: .continuous))
                        Text(film.title.isEmpty ? "YouTube" : film.title).font(Look.title).foregroundStyle(at == player.at ? Look.accent : Look.ink).lineLimit(2)
                        Spacer(minLength: 0)
                    }
                    .contentShape(.rect)
                }
                .buttonStyle(.plain).listRowSeparator(.hidden).listRowBackground(Color.clear)
            }
        }
        .listStyle(.plain)
        .onPaper()
    }

    var body: some View {
        NavigationStack {
            ScrollViewReader { scroll in
                if player.films.count > 1 { films } else { List(player.queue.items.compactMap(player.store.item)) { item in
                    Row(item: item, progress: nil, isNow: item.id == player.now?.id, isPlaying: player.isPlaying, store: player.store) { player.play(queued: item.id) }
                        .listRowSeparator(.hidden).listRowBackground(Color.clear).id(item.id)
                }
                .listStyle(.plain)
                .onPaper()
                .onAppear { if let id = player.now?.id { scroll.scrollTo(id, anchor: .top) } } }
            }
            .navigationTitle(tr("Up Next"))
            #if os(iOS)
            .navigationBarTitleDisplayMode(.inline)
            #endif
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button(tr("Close"), systemImage: "xmark") { dismiss() }.tint(Look.ink) }
                if player.films.count < 2 { ToolbarItem(placement: .primaryAction) {
                    Button(tr("Shuffle"), systemImage: "shuffle") { player.shuffle(!player.queue.isShuffled) }
                        .tint(player.queue.isShuffled ? Look.accent : Look.ink)
                        .accessibilityAddTraits(player.queue.isShuffled ? .isSelected : [])
                } }
            }
        }
        .tint(Look.accent)
        #if os(macOS)
        .frame(width: 460, height: 520)
        #else
        .presentationDetents([.medium, .large])
        #endif
    }
}
