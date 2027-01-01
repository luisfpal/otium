import AVFoundation
import MediaPlayer
import OtiumCore
import SwiftUI

/// What is playing, whether from the list or straight from YouTube.
struct Now: Codable, Equatable {
    var id: Item.ID?
    var link: URL?
    var file: URL?
    var title: String
    var channel: String?
    var kind: Format.Kind
    /// Its maker's page on YouTube.
    var maker: URL?

    /// The video of YouTube's he is watching. What he saved is his own, and nothing of YouTube's belongs beside it.
    var watched: URL? { id == nil ? link : nil }
}

/// What was on when the app closed, so it is there again when he comes back.
private struct Last: Codable {
    var now: Now
    var queue: Queue
    var time: Double
    var length: Double
    var films: [Film]?
    var at: Int?
}

/// A video of YouTube's in the row that plays.
struct Film: Codable, Equatable {
    let link: URL
    let title: String
}

enum Sleep: Equatable {
    case at(Date)
    case endOfThis
}

@MainActor @Observable public final class Player {
    /// Longer than this is no song: it goes on where he left it even when it only comes next.
    private static let long = 600.0
    private static let edge = 5.0
    static let speeds = 0.5...2.5
    static let farthestSleep = 180.0
    /// So long without a sign of him, and it asks. Twice as long for what he saved.
    static let patience = 7200.0

    private(set) var now: Now?
    private(set) var isPlaying = false
    private(set) var isWaiting = false
    private(set) var time = 0.0
    private(set) var length = 0.0
    private(set) var failure: String?
    /// Shows a video on YouTube's own page.
    @ObservationIgnored var onPage: (_ link: URL, _ at: Double) -> Void = { _, _ in }
    private(set) var queue = Queue()
    private(set) var sleep: Sleep?
    private(set) var speed = 1.0
    /// Languages and subtitles, when there is something to choose.
    private(set) var choices: [Choice] = []
    /// Heights this video comes in, for one watched from YouTube.
    private(set) var qualities: [Int] = []
    /// The most he wants, or nothing to follow the connection.
    private(set) var quality: Int?
    /// The height that is on the screen now.
    private(set) var height: Int?
    private var captions: [Caption] = []
    private var words: Words?
    /// The words being said now.
    var said: String? { words?.cues.said(at: time) }
    /// The full screen of the player is showing.
    var isOpen = false
    private(set) var backend: any Backend

    let store: Store
    /// A test plays in silence.
    @ObservationIgnored var loudness = 1.0
    @ObservationIgnored private let settings: UserDefaults
    @ObservationIgnored private let system: SystemBackend
    @ObservationIgnored private var vlc: VLCBackend?
    @ObservationIgnored private var asking: Task<Void, Never>?
    @ObservationIgnored private var stopped = Date.distantPast
    @ObservationIgnored private var sleeping: Task<Void, Never>?
    @ObservationIgnored private var kept = Date.distantPast
    private var address: URL?
    /// The address of the video is not here yet, or never came.
    var isWithoutAddress: Bool { address == nil }
    @ObservationIgnored private var places: [String: Double]

    public init(store: Store, settings: UserDefaults = .standard) {
        self.store = store
        self.settings = settings
        system = SystemBackend()
        backend = system
        goesOn = settings.object(forKey: "goesOn") as? Bool ?? true
        minds = settings.object(forKey: "minds") as? Bool ?? true
        back = settings.object(forKey: "back") as? Int ?? 15
        ahead = settings.object(forKey: "ahead") as? Int ?? 15
        // Until 2.10 there was one speed for both.
        if settings.object(forKey: "speed YouTube") == nil { settings.set(settings.object(forKey: "speed") as? Double ?? 1, forKey: "speed YouTube") }
        quality = settings.object(forKey: "quality") as? Int
        places = settings.dictionary(forKey: "places") as? [String: Double] ?? [:]
        queue.shuffle(settings.bool(forKey: "shuffle"))
        listen(to: system)
        obeyTheSystem()
        store.onRemoved = { [weak self] in self?.forgetRemoved() }
        bringBack()
        takeHabits()
    }

    // MARK: How he likes it: apart for his own library and for YouTube, where a video that repeats is not what he wants after a song that does

    private var isYouTube: Bool { !films.isEmpty }
    private func habit(_ name: String) -> String { isYouTube ? name + " YouTube" : name }

    private func takeHabits() {
        queue.repeat = settings.string(forKey: habit("repeat")).flatMap(Repeat.init) ?? .off
        speed = settings.object(forKey: habit("speed")) as? Double ?? 1
    }

    /// Seconds that the two round buttons jump.
    static let jumps = [5, 10, 15, 30, 45, 60]
    private(set) var back: Int
    private(set) var ahead: Int
    func jumpBack(_ seconds: Int) { back = seconds; settings.set(seconds, forKey: "back"); tellTheSystem() }
    func jumpAhead(_ seconds: Int) { ahead = seconds; settings.set(seconds, forKey: "ahead"); tellTheSystem() }
    func skipBack() { skip(-Double(back)) }
    func skipAhead() { skip(Double(ahead)) }

    private func bringBack() {
        guard let kept = settings.data(forKey: "last"), let last = try? JSONDecoder().decode(Last.self, from: kept) else { return }
        if let id = last.now.id, store.item(id)?.file == nil { return }
        now = last.now
        queue = last.queue
        queue.keep { store.item($0) != nil }
        time = last.time
        length = last.length
        films = last.films ?? []
        at = last.at ?? 0
    }

    // MARK: What follows a video of YouTube's

    /// The videos that stood below the one he picked, that one first.
    private(set) var films: [Film] = []
    /// Which of them this is.
    private(set) var at = 0
    /// What YouTube would play after a video.
    @ObservationIgnored var suggest: (URL) -> URL? = { _ in nil }
    private var film: Film? {
        if films.indices.contains(at + 1) { return films[at + 1] }
        guard !films.isEmpty, let next = now?.link.flatMap(suggest), !films.contains(where: { $0.link == next }) else { return nil }
        return Film(link: next, title: "")
    }

    /// The next video plays by itself.
    private(set) var goesOn: Bool
    func goOn(_ on: Bool) { goesOn = on; settings.set(on, forKey: "goesOn") }
    /// Between two of them it asks, when there was no sign of him for long.
    private(set) var minds: Bool
    func mind(_ on: Bool) { minds = on; settings.set(on, forKey: "minds") }
    /// It waits for a word from him.
    private(set) var asks = false
    @ObservationIgnored private var onward: () -> Void = {}
    @ObservationIgnored private var touchedAt = Date.now
    private func touch() { touchedAt = .now }
    /// Seconds since anyone touched this device. On a Mac any key or move counts, also in another app.
    @ObservationIgnored lazy var quiet: () -> Double = { [weak self] in
        let here = -(self?.touchedAt.timeIntervalSinceNow ?? 0)
        #if os(macOS)
        return min(here, CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: CGEventType(rawValue: ~0)!))
        #else
        return here
        #endif
    }

    /// Plays one of the row. What he did not pick himself does not open the player.
    func see(_ new: Int, opens: Bool = false) {
        guard films.indices.contains(new) else { return }
        at = new
        view(films[new], opens: opens)
    }

    public private(set) var isLive = false
    @ObservationIgnored private var ads: [Ad] = []
    /// The picture is in its own small window, which has the buttons too.
    private(set) var isFloating = false

    // MARK: Starting something

    /// Plays one item; the rest of what he is looking at follows it.
    func play(_ item: Item, among items: [Item]) {
        touch()
        (films, at) = ([], 0)
        queue.play(item.id, among: items.filter { $0.file != nil }.map(\.id))
        start(store.item(item.id) ?? item) // As it is now: his place may be newer than what was on the screen.
    }

    func playAll(_ items: [Item], shuffled: Bool = false) {
        let playable = items.filter { $0.file != nil }
        guard let first = shuffled ? playable.randomElement() : playable.first else { return }
        shuffle(shuffled)
        play(first, among: playable)
    }

    /// These follow what plays now. With nothing playing they start.
    func playNext(_ items: [Item]) {
        let playable = items.filter { $0.file != nil }
        guard now != nil else { return playAll(playable) }
        queue.next(playable.map(\.id))
        keepPlace()
        store.say(playable.count == 1 ? tr("Plays next") : tr("{} play next", playable.count))
    }

    func play(queued id: Item.ID, fromStart: Bool = false, opens: Bool = true) {
        guard let item = store.item(id) else { return }
        queue.move(to: id)
        start(item, fromStart: fromStart, opens: opens)
    }

    /// What he picks or goes back to goes on where he left it. A song that only comes next in the row starts at its start.
    private func start(_ item: Item, fromStart: Bool = false, opens: Bool = true) {
        guard let file = item.file, FileManager.default.fileExists(atPath: file.path(percentEncoded: false)) else {
            store.say(tr("“{}” is no longer where it was.", item.title ?? tr("That file")))
            return
        }
        begin(Now(id: item.id, link: item.link, file: file, title: item.title ?? file.lastPathComponent, channel: item.channel, kind: item.kind))
        length = Double(item.seconds ?? 0)
        ads = item.ads ?? []
        Task {
            let found = await store.findAds(in: item)
            if now?.id == item.id { ads = found }
        }
        Task {
            guard let words = await store.words(of: item), now?.id == item.id else { return }
            captions = [words.caption]
            await showWanted(kept: words)
        }
        if item.kind == .video, opens { isOpen = true }
        open(file, at: fromStart && length > 0 && length <= Self.long ? 0 : item.position)
    }

    /// Watches a YouTube video without saving it. The saved file is used when there is one.
    func watch(_ link: URL, title: String?, after: [Film] = []) {
        touch()
        films = [Film(link: link, title: title ?? "")] + after
        at = 0
        view(films[0], opens: true)
    }

    private func view(_ film: Film, opens: Bool) {
        let link = film.link
        if opens { isOpen = true }
        if let saved = store.items.first(where: { $0.link == link && $0.kind == .video && $0.file != nil }) {
            queue.play(saved.id, among: [saved.id])
            return start(saved, opens: opens)
        }
        guard link != now?.link || failure != nil || now?.id != nil || !isLoaded || asks else { return }
        queue.clear()
        begin(Now(id: nil, link: link, file: nil, title: film.title, channel: nil, kind: .video))
        isWaiting = true
        // His place from the start, so it is not lost when YouTube refuses or there is no connection.
        time = Links.videoID(link).flatMap { places[$0] } ?? 0
        asking = Task {
            async let name = Titles.fetch(link)
            do {
                let stream = try await store.asked.of(link)
                guard !Task.isCancelled else { return }
                // The title of a live one comes with today's date in it.
                if var known = now {
                    if known.title.isEmpty { known.title = stream.title }
                    known.channel = known.channel ?? stream.channel
                    now = known
                }
                isLive = stream.isLive
                length = Double(stream.seconds ?? 0)
                qualities = stream.qualities
                captions = stream.captions
                Task { await showWanted() }
                open(stream.address, at: stream.isLive ? 0 : time)
                try? await Task.sleep(for: .seconds(10))
                guard !Task.isCancelled, goesOn, let next = self.film?.link, !store.items.contains(where: { $0.link == next && $0.file != nil }) else { return }
                store.asked.ahead(next)
            } catch {
                guard !Task.isCancelled else { return }
                if isOpen, (error as? DownloadFailure)?.isForPage == true { return watchOnYouTube() }
                if let name = await name { now?.title = name.title; now?.channel = name.author_name }
                stopWaiting((error as? DownloadFailure)?.message ?? error.localizedDescription)
            }
        }
        Task {
            if let found = await store.shared.ads.find(link), now?.link == link { ads = found }
        }
        Task {
            guard let name = await Titles.fetch(link), now?.link == link else { return }
            now?.title = name.title
            now?.channel = name.author_name
            now?.maker = name.author_url
        }
    }

    private func begin(_ new: Now) {
        keepPlace()
        asking?.cancel()
        backend.close()
        address = nil
        now = new
        takeHabits()
        asks = false
        time = 0
        length = 0
        isLive = false
        failure = nil
        isPlaying = false
        choices = []
        ads = []
        captions = []
        words = nil
        qualities = []
        height = nil
    }

    /// Not so for what was on when the app closed, until he plays it.
    private var isLoaded: Bool { address != nil || isWaiting || failure != nil }

    /// Shows the player. What was left from last time goes on at once.
    func show() {
        isOpen = true
        if !isLoaded { play() }
    }

    private func open(_ url: URL, at seconds: Double) {
        stopped = .distantPast
        #if os(iOS)
        try? AVAudioSession.sharedInstance().setCategory(.playback, mode: .moviePlayback)
        try? AVAudioSession.sharedInstance().setActive(true)
        #endif
        address = url
        use(system)
        time = seconds
        isWaiting = true
        asking = Task {
            // The system says at once which files are not for it.
            let fits = url.isFileURL ? ((try? await AVURLAsset(url: url).load(.isPlayable)) ?? false) : true
            guard !Task.isCancelled else { return }
            if !fits || Self.hasSubtitles(beside: url) { use(vlcBackend()) }
            backend.set(quality: quality)
            backend.open(url, at: seconds, speed: speed)
            tellTheSystem()
        }
    }

    /// VLC reads subtitles that lie beside a video; the system does not.
    private static func hasSubtitles(beside url: URL) -> Bool {
        url.isFileURL && ["srt", "ass", "ssa", "vtt"].contains { FileManager.default.fileExists(atPath: url.deletingPathExtension().appendingPathExtension($0).path(percentEncoded: false)) }
    }

    func choose(_ id: String?, _ kind: Choice.Kind) {
        Task {
            if kind == .words {
                let caption = captions.first { $0.id == id }
                settings.set(id != nil, forKey: "captions")
                if let caption { settings.set(caption == captions.first ? nil : caption.language, forKey: "captionLanguage") }
                await show(caption)
                await backend.choose(caption == nil ? id : nil, kind)
            } else {
                await backend.choose(id, kind)
            }
            await learnChoices()
        }
    }

    /// As he left it on the last video: off, or on in the language that is spoken, or in another he chose.
    private func showWanted(kept: Words? = nil) async {
        if settings.bool(forKey: "captions") {
            let wanted = settings.string(forKey: "captionLanguage")
            await show(captions.first { $0.language == wanted } ?? captions.first, kept: kept)
        }
        await learnChoices()
    }

    private func show(_ caption: Caption?, kept: Words? = nil) async {
        guard let caption else { words = nil; return }
        let link = now?.link
        if let kept, kept.caption == caption { words = kept; return }
        if let id = now?.id, let item = store.item(id) { words = await store.words(of: item); return }
        let cues = await caption.cues()
        guard now?.link == link else { return }
        if cues.isEmpty { store.say(tr("The captions did not arrive.")) } else { words = Words(caption: caption, cues: cues) }
    }

    /// YouTube's captions are drawn by the app, the same with and without a connection. Those inside a file are drawn by the engine.
    private func learnChoices() async {
        var found = await backend.choices()
        if now?.id == nil, now?.file == nil {
            if found.contains(where: { $0.kind == .words && $0.isOn }) { await backend.choose(nil, .words) }
            found.removeAll { $0.kind == .words }
        }
        choices = captions.map { Choice(kind: .words, id: $0.id, name: $0.label, isOn: $0 == words?.caption) } + found
    }

    func set(quality new: Int?) {
        quality = new
        settings.set(new, forKey: "quality")
        // Opened again at the same place, so the change is seen at once and not after what is already loaded.
        if let address, !qualities.isEmpty { open(address, at: time) }
    }

    func add(subtitles file: URL) {
        guard let address else { return }
        #if os(iOS)
        _ = file.startAccessingSecurityScopedResource()
        #endif
        let engine = vlcBackend(), place = time
        if backend !== engine {
            use(engine)
            engine.open(address, at: place, speed: speed)
        }
        Task {
            try? await Task.sleep(for: .milliseconds(500))
            engine.add(subtitles: file)
            try? await Task.sleep(for: .milliseconds(500))
            await learnChoices()
        }
    }

    private func vlcBackend() -> VLCBackend {
        if let vlc { return vlc }
        let new = VLCBackend()
        listen(to: new)
        vlc = new
        return new
    }

    private func use(_ new: any Backend) {
        if backend !== new { backend.close(); backend = new }
        backend.set(volume: loudness)
    }

    private func listen(to engine: any Backend) {
        engine.report = { [weak self, weak engine] report in
            guard let self, engine === self.backend, self.now != nil, self.isLoaded else { return }
            self.heard(report)
        }
    }

    private func heard(_ report: Report) {
        switch report {
        case .time(let seconds):
            guard seconds.isFinite else { return }
            let last = time
            time = seconds
            if !isLive, let after = ads.landing(from: last, to: seconds, length: length) {
                seek(to: after)
                store.say(tr("Ad skipped"))
            }
            if Date.now.timeIntervalSince(kept) > 5 { keepPlace() }
        case .length(let seconds):
            guard seconds > 0, abs(seconds - length) > 0.05 else { return }
            length = seconds
            if let id = now?.id { store.learned(length: seconds, of: id) }
            tellTheSystem()
        case .playing(let on):
            guard on != isPlaying else { return }
            isPlaying = on
            if on { Task { await learnChoices() } }
            tellTheSystem()
        case .waiting(let on): isWaiting = on
        case .floats(let on):
            isFloating = on
            if on { isOpen = false }
        case .returns: isOpen = true
        case .choices: Task { await learnChoices() }
        case .picture(let height): self.height = height
        case .ended: finished()
        case .refused(let reason):
            if let now, now.file == nil, let link = now.link, store.asked.forget(link) {
                // The answer was from before, perhaps from another connection.
                keepPlace()
                self.now = nil
                view(Film(link: link, title: now.title), opens: isOpen)
            } else if backend === system, let address {
                use(vlcBackend())
                backend.open(address, at: time, speed: speed)
            } else {
                print("Otium: \(now?.title ?? "") does not play: \(reason)")
                stopWaiting("This file does not play.")
            }
        }
    }

    func stopWaiting(_ text: String) {
        asking?.cancel()
        failure = text
        isWaiting = false
        isPlaying = false
        tellTheSystem()
    }

    private func finished() {
        time = 0
        keepPlace()
        // The end can be reported just after he, or the sleep timer, stopped it.
        if stopped.timeIntervalSinceNow > -1 { return rest() }
        if sleep == .endOfThis {
            sleep = nil
            return rest()
        }
        if queue.repeat == .one || (films.isEmpty && queue.items.allSatisfy { $0 == queue.now } && queue.repeat == .all) {
            backend.seek(to: 0)
            return backend.play()
        }
        guard let next = follower(auto: true) else { return rest() }
        if !minds || quiet() < Self.patience * (now?.watched == nil ? 2 : 1) { return next() }
        rest()
        onward = next
        asks = true
    }

    /// What comes after this: his own row first, then the videos below the one he picked, then what YouTube would play.
    private func follower(auto: Bool) -> (() -> Void)? {
        if let id = queue.next(auto: auto), films.isEmpty || id != queue.now { return { [self] in play(queued: id, fromStart: true, opens: !auto) } }
        guard goesOn || !auto, let film else { return nil }
        return { [self] in
            if !films.indices.contains(at + 1) { films.append(film) }
            see(at + 1)
        }
    }

    /// At the end: quiet, at the start, ready to play again.
    private func rest() {
        backend.pause()
        backend.seek(to: 0)
        isPlaying = false
        tellTheSystem()
    }

    // MARK: Buttons

    func toggle() { isPlaying ? pause() : play() }

    func play() {
        touch()
        if asks { asks = false; return onward() }
        if !isLoaded, let was = now {
            keepPlace()
            if let id = was.id { return store.item(id).map { start($0) } ?? stop() }
            if let link = was.link { return view(Film(link: link, title: was.title), opens: true) }
        }
        if failure != nil, let link = now?.link, now?.id == nil { failure = nil; let title = now?.title ?? ""; now = nil; return view(Film(link: link, title: title), opens: true) }
        if length > Self.long, time > 3 { seek(to: time - 2) }
        stopped = .distantPast
        backend.play()
    }

    func pause() {
        touch()
        stopped = .now
        backend.pause()
        keepPlace()
    }

    func seek(to seconds: Double) {
        time = min(max(0, seconds), length > 0 ? length : .infinity)
        guard isLoaded else { return }
        backend.seek(to: time)
        tellTheSystem()
    }

    func skip(_ seconds: Double) { seek(to: time + seconds) }

    /// With one song on repeat, Next would only start it again.
    var hasNext: Bool { (queue.next(auto: false).map { $0 != queue.now } ?? false) || film != nil }
    var hasPrevious: Bool { queue.previous() != nil || at > 0 }

    func next() {
        touch()
        follower(auto: false)?()
    }

    /// As on every player: back to the start first, then to the one before.
    func previous() {
        touch()
        if time > 3 || !hasPrevious { return seek(to: 0) }
        if at > 0 { see(at - 1) } else { queue.previous().map { play(queued: $0) } }
    }

    func set(speed new: Double) {
        speed = min(max(Self.speeds.lowerBound, (new * 20).rounded() / 20), Self.speeds.upperBound)
        settings.set(speed, forKey: habit("speed"))
        backend.set(speed: speed)
        tellTheSystem()
    }

    func turnRepeat() {
        // YouTube has no list of his to start over.
        queue.repeat = switch queue.repeat { case .off: isYouTube ? .one : .all; case .all: .one; case .one: .off }
        settings.set(queue.repeat.rawValue, forKey: habit("repeat"))
    }

    func shuffle(_ on: Bool) {
        queue.shuffle(on)
        settings.set(on, forKey: "shuffle")
    }

    /// The way out when YouTube does not hand the video over: its own page, with its own player.
    func watchOnYouTube() {
        guard let link = now?.link else { return }
        let at = time
        stop()
        onPage(link, at)
    }

    /// Closes the player and forgets what was playing.
    func stop() {
        keepPlace()
        asking?.cancel()
        backend.close()
        now = nil
        (films, at, asks) = ([], 0, false)
        isOpen = false
        isPlaying = false
        queue.clear()
        set(sleep: nil)
        settings.removeObject(forKey: "last")
        MPNowPlayingInfoCenter.default().nowPlayingInfo = nil
    }

    private func forgetRemoved() {
        if let id = now?.id, store.item(id) == nil { return stop() }
        queue.keep { store.item($0) != nil }
        if let id = now?.id, let item = store.item(id) {
            now?.title = item.title ?? now?.title ?? ""
            now?.file = item.file
        }
        tellTheSystem()
    }

    // MARK: Sleep

    func set(sleep new: Sleep?) {
        sleeping?.cancel()
        sleep = new
        backend.set(volume: loudness)
        guard case .at(let end) = new else { return }
        sleeping = Task {
            let fade = 10.0
            try? await Task.sleep(for: .seconds(max(0, end.timeIntervalSinceNow - fade)))
            for step in stride(from: 1.0, through: 0, by: -0.05) {
                guard !Task.isCancelled else { return }
                backend.set(volume: step * loudness)
                try? await Task.sleep(for: .seconds(min(fade, max(0, end.timeIntervalSinceNow)) * 0.05))
            }
            guard !Task.isCancelled else { return }
            pause()
            backend.set(volume: loudness)
            sleep = nil
        }
    }

    var sleepMinutes: Double {
        guard case .at(let end) = sleep else { return 0 }
        return max(1, (end.timeIntervalSinceNow / 60).rounded(.up))
    }

    // MARK: Places

    /// Remembers what is on and where he is in it. The first and the last seconds count as the start.
    public func keepPlace() {
        kept = .now
        guard let now else { return }
        let place = !isLive && (length <= 0 || time > Self.edge && time < length - Self.edge) ? time : 0
        if now.id != nil || now.link != nil, let last = try? JSONEncoder().encode(Last(now: now, queue: queue, time: place, length: length, films: films, at: at)) { settings.set(last, forKey: "last") }
        if let id = now.id {
            store.keep(place: place, of: id)
        } else if let id = now.link.flatMap(Links.videoID) {
            places[id] = place > 0 ? place : nil
            settings.set(places, forKey: "places")
        }
    }

    // MARK: Lock screen, headphones, keyboard

    private func obeyTheSystem() {
        let center = MPRemoteCommandCenter.shared()
        func on(_ command: MPRemoteCommand, _ act: @escaping @MainActor (Player, MPRemoteCommandEvent) -> Void) {
            command.addTarget { [weak self] event in
                MainActor.assumeIsolated {
                    guard let self, self.now != nil else { return .noActionableNowPlayingItem }
                    act(self, event)
                    return .success
                }
            }
        }
        on(center.playCommand) { player, _ in player.play() }
        on(center.pauseCommand) { player, _ in player.pause() }
        on(center.togglePlayPauseCommand) { player, _ in player.toggle() }
        on(center.nextTrackCommand) { player, _ in player.next() }
        on(center.previousTrackCommand) { player, _ in player.previous() }
        on(center.skipBackwardCommand) { player, _ in player.skipBack() }
        on(center.skipForwardCommand) { player, _ in player.skipAhead() }
        on(center.changePlaybackPositionCommand) { player, event in
            if let event = event as? MPChangePlaybackPositionCommandEvent { player.seek(to: event.positionTime) }
        }
        #if os(iOS)
        NotificationCenter.default.addObserver(forName: AVAudioSession.interruptionNotification, object: nil, queue: .main) { [weak self] note in
            let ended = note.userInfo?[AVAudioSessionInterruptionTypeKey] as? UInt == AVAudioSession.InterruptionType.ended.rawValue
            let resume = (note.userInfo?[AVAudioSessionInterruptionOptionKey] as? UInt).map { AVAudioSession.InterruptionOptions(rawValue: $0).contains(.shouldResume) } ?? false
            MainActor.assumeIsolated {
                guard let self, self.now != nil else { return }
                if ended, resume { self.play() } else if !ended { self.keepPlace() }
            }
        }
        NotificationCenter.default.addObserver(forName: AVAudioSession.routeChangeNotification, object: nil, queue: .main) { [weak self] note in
            let gone = note.userInfo?[AVAudioSessionRouteChangeReasonKey] as? UInt == AVAudioSession.RouteChangeReason.oldDeviceUnavailable.rawValue
            MainActor.assumeIsolated { if gone { self?.pause() } }
        }
        #endif
    }

    private func tellTheSystem() {
        guard let now else { return }
        let center = MPRemoteCommandCenter.shared(), long = length > Self.long || now.id == nil
        center.skipBackwardCommand.preferredIntervals = [NSNumber(value: back)]
        center.skipForwardCommand.preferredIntervals = [NSNumber(value: ahead)]
        center.skipBackwardCommand.isEnabled = long
        center.skipForwardCommand.isEnabled = long
        center.nextTrackCommand.isEnabled = !long
        center.previousTrackCommand.isEnabled = !long
        var info: [String: Any] = [
            MPMediaItemPropertyTitle: now.title,
            MPNowPlayingInfoPropertyElapsedPlaybackTime: time,
            MPNowPlayingInfoPropertyPlaybackRate: isPlaying ? speed : 0,
            MPNowPlayingInfoPropertyMediaType: (now.kind == .video ? MPNowPlayingInfoMediaType.video : .audio).rawValue,
        ]
        info[MPMediaItemPropertyArtist] = now.channel
        if length > 0 { info[MPMediaItemPropertyPlaybackDuration] = length }
        let system = MPNowPlayingInfoCenter.default()
        info[MPMediaItemPropertyArtwork] = system.nowPlayingInfo?[MPMediaItemPropertyTitle] as? String == now.title ? system.nowPlayingInfo?[MPMediaItemPropertyArtwork] : nil
        system.nowPlayingInfo = info
        system.playbackState = isPlaying ? .playing : .paused
        guard info[MPMediaItemPropertyArtwork] == nil else { return }
        Task {
            let name = now.link.flatMap(Links.videoID) ?? now.id?.uuidString ?? "none"
            guard let picture = await store.covers.cover(link: now.link, file: now.file, name: name), self.now?.title == now.title else { return }
            system.nowPlayingInfo?[MPMediaItemPropertyArtwork] = Self.artwork(picture)
        }
    }

    /// The system asks for the picture on a thread of its own.
    private nonisolated static func artwork(_ picture: Device.Picture) -> MPMediaItemArtwork {
        #if os(macOS)
        nonisolated(unsafe) let picture = picture
        #endif
        return MPMediaItemArtwork(boundsSize: picture.size) { _ in picture }
    }

    // MARK: Picture in picture

    var canFloat: Bool { now?.kind == .video && backend === system && system.hasPictureInPicture }
    func float() { system.togglePictureInPicture() }
}
