import AVFoundation
import Observation
import OtiumCore
import SwiftUI

/// A playlist or channel being read for the save sheet.
struct Reading: Identifiable, Equatable {
    enum Result: Equatable { case found(Int), had, failed(String) }
    let link: URL
    var title: String?
    var result: Result?
    var id: URL { link }
    var isRunning: Bool { result == nil }
}

/// Everything the app has and is fetching. Playing is the player's work.
@MainActor @Observable public final class Store {
    private static let atOnce = 3
    private static let day: TimeInterval = 86_400

    private(set) var items: [Item] = [] { didSet { save() } }
    private(set) var playlists: [Playlist] = [] { didSet { save(playlists: playlists) } }
    private(set) var progress: [Item.ID: Double] = [:]
    /// The playlists he asked for, in the save sheet until it closes: being read, or with what came of them.
    private(set) var readings: [Reading] = []
    private(set) var notice: String?
    /// Takes back what the notice tells, while it is there.
    private(set) var undo: (() -> Void)?
    @ObservationIgnored private var telling: Task<Void, Never>?
    private(set) var kind: Format.Kind
    private var formatIDs: [Format.Kind: String]

    public let shared: Shared
    public let engine: any MediaEngine
    @ObservationIgnored var asked: Asked
    let covers: Covers
    /// Told how many are left and how far they are, so the system lets them finish.
    @ObservationIgnored public var onBusy: (Int, Double) -> Void = { _, _ in }
    @ObservationIgnored var onRemoved: () -> Void = {}
    /// Reads a playlist where he is signed in, for those that only he can see.
    @ObservationIgnored var readSignedIn: (URL) async -> VideoList? = { _ in nil }
    /// Playlists being chosen from; saving them makes the same playlists here.
    @ObservationIgnored private var gathered: [(name: String, items: [Item.ID])] = []
    @ObservationIgnored private let shelf: Shelf
    @ObservationIgnored private let support: URL
    @ObservationIgnored private let settings: UserDefaults
    @ObservationIgnored private let itemsFile: ListFile<Item>
    @ObservationIgnored private let playlistsFile: ListFile<Playlist>
    @ObservationIgnored private var tasks: [Item.ID: Task<Void, Never>] = [:]
    #if os(macOS)
    @ObservationIgnored private var activity: NSObjectProtocol?
    #endif

    public init(shared: Shared, engine: any MediaEngine, support: URL, shelf: Shelf = .standard, settings: UserDefaults = .standard) throws {
        self.shared = shared
        self.engine = engine
        asked = Asked { try await engine.stream($0) }
        self.support = support
        self.shelf = shelf
        self.settings = settings
        covers = Covers(folder: support.appending(path: "covers"))
        itemsFile = ListFile(support.appending(path: "items.json"))
        playlistsFile = ListFile(support.appending(path: "playlists.json"))
        kind = settings.string(forKey: "kind").flatMap(Format.Kind.init) ?? .video
        formatIDs = [.video: settings.string(forKey: "video") ?? "video-1080", .audio: settings.string(forKey: "audio") ?? "audio-m4a"]
        playlists = try playlistsFile.load()
        items = try itemsFile.load().filter { $0.state != .ready || $0.isPicked }.map { item in
            var item = item
            if item.state == .saving { item.state = .waiting }
            if case .saved(let file, let bytes) = item.state { item.state = .saved(file: shelf.locate(file), bytes: bytes) }
            return item
        }
        look()
        Task {
            await refreshEngine()
            fill()
        }
    }

    // MARK: Reading the list

    /// What he has or is getting; links still being chosen are not in it.
    var library: [Item] { items.filter { $0.state != .ready } }
    var ready: [Item] { items.filter { $0.state == .ready } }
    /// What he ticked himself: the only videos with a tick in YouTube's pages.
    var picked: [Item] { ready.filter(\.isPicked) }
    func item(_ id: Item.ID) -> Item? { items.first { $0.id == id } }
    func items(in playlist: Playlist) -> [Item] { playlist.items.compactMap(item) }

    // MARK: Format

    var format: Format { shared.format(formatIDs[kind]!) }

    func choose(_ kind: Format.Kind) {
        self.kind = kind
        applyToReady()
    }

    func choose(_ format: Format) {
        formatIDs[format.kind] = format.id
        kind = format.kind
        applyToReady()
    }

    func choose(_ format: Format, for id: Item.ID) {
        change(id) { $0.formatID = format.id; $0.kind = format.kind }
    }

    private func applyToReady() {
        for (kind, id) in formatIDs { settings.set(id, forKey: kind.rawValue) }
        settings.set(kind.rawValue, forKey: "kind")
        items = items.map { item in
            guard item.state == .ready else { return item }
            var item = item
            item.formatID = format.id
            item.kind = format.kind
            return item
        }
    }

    // MARK: Adding links

    func add(_ text: String, title: String? = nil) {
        let links = Links.find(in: text)
        guard !links.isEmpty else { return say(tr("That is not a YouTube video or playlist.")) }
        insert(links.filter { !Links.isList($0) }.map { Item(link: $0, format: format) })
        for list in links where Links.isList(list) { read(list, title) }
    }

    /// One tap while watching: saves this video in the chosen format.
    func save(_ link: URL, title: String?, channel: String?, as format: Format) {
        if let same = items.first(where: { $0.link == link && $0.formatID == format.id && $0.state != .ready }) {
            if case .failed = same.state { return download(same.id) }
            return say(same.isUnfinished ? tr("Already on its way.") : tr("You already have it."))
        }
        // It no longer waits among those he ticked.
        remove(Set(ready.filter { $0.link == link }.map(\.id)))
        var item = Item(link: link, title: title, channel: channel, format: format)
        item.state = .waiting
        items.insert(item, at: 0)
        fill()
        say(tr("Saving to your library."))
    }

    func read(_ list: URL, _ title: String? = nil) {
        let title = title ?? readings.first { $0.link == list }?.title
        guard !readings.contains(where: { $0.link == list && $0.isRunning }) else { return }
        readings.removeAll { $0.link == list }
        readings.append(Reading(link: list, title: title))
        Task {
            var found: VideoList?, why = ""
            do { found = try await engine.entries(of: list) } catch {
                why = (error as? DownloadFailure)?.message ?? error.localizedDescription
                found = await readSignedIn(list)
            }
            // He closed the sheet meanwhile, so nothing of it may stay chosen.
            guard let place = readings.firstIndex(where: { $0.link == list }) else { return }
            readings[place].result = found.map { take($0, title) } ?? .failed(why)
        }
    }

    /// The sheet closed: only what he picked himself stays chosen.
    func endChoosing() {
        readings = []
        gathered = []
        let left = Set(ready.filter { !$0.isPicked }.map(\.id))
        if !left.isEmpty { remove(left) }
    }

    /// Only what he does not have yet waits to be saved, so a playlist that grew can be taken again.
    private func take(_ list: VideoList, _ title: String?) -> Reading.Result {
        var fresh: [Item] = []
        let ids = list.entries.map { entry in
            if let same = items.first(where: { $0.link == entry.link && ($0.state == .ready || $0.isUnfinished || ($0.file != nil && $0.kind == kind)) }) { return same.id }
            let item = Item(link: entry.link, title: entry.title, channel: entry.channel, seconds: entry.seconds, format: format)
            fresh.append(item)
            return item.id
        }
        guard !ids.isEmpty else { return .failed("Nothing to save there.") }
        items.insert(contentsOf: fresh, at: 0)
        if let name = list.title ?? title { gathered.append((name, ids)) }
        guard fresh.isEmpty, !ids.contains(where: { item($0)?.state == .ready }) else { return .found(ids.count) }
        keepGathered()
        return .had
    }

    private func keepGathered() {
        for (name, ids) in gathered {
            let ids = ids.filter { item($0) != nil }
            guard !ids.isEmpty else { continue }
            if let same = playlists.first(where: { $0.name == name }) { put(ids, in: same.id) } else { addPlaylist(name, with: ids) }
        }
        gathered = []
    }

    /// The button on a video in YouTube's page: in, or out again.
    func turn(_ link: URL, title: String?) {
        if let same = ready.first(where: { $0.link == link }) { return remove([same.id]) }
        insert([Item(link: link, title: title, format: format)])
    }

    /// The same thing is not added twice, but one video can be saved both as picture and as sound.
    private func insert(_ new: [Item]) {
        func key(_ item: Item) -> [String] { [item.link?.absoluteString ?? "", item.formatID] }
        let open = Set(items.filter { $0.state == .ready || $0.isUnfinished }.map(key))
        let fresh = new.filter { !open.contains(key($0)) }.map { item in
            var item = item
            item.isPicked = true
            return item
        }
        items.insert(contentsOf: fresh, at: 0)
        for item in fresh where item.title == nil {
            Task {
                guard let link = item.link, let title = await Titles.fetch(link) else { return }
                change(item.id) { $0.title = title.title; $0.channel = title.author_name }
            }
        }
    }

    // MARK: Adding files

    /// Files he opens or drops. On a Mac they stay where they are; an iPhone lends them for a moment, so it keeps a copy.
    @discardableResult func add(files: [URL]) -> [Item] {
        let found = files.flatMap(Self.unfold).compactMap { file in MediaTypes.kind(of: file).map { (file, $0) } }
        guard !found.isEmpty else { say(tr("No song or video there.")); return [] }
        return found.reversed().compactMap { file, kind in
            #if os(macOS)
            return include(file, kind)
            #else
            let lent = file.startAccessingSecurityScopedResource()
            defer { if lent { file.stopAccessingSecurityScopedResource() } }
            let copy = URL.temporaryDirectory.appending(path: UUID().uuidString + "." + file.pathExtension)
            do {
                try FileManager.default.copyItem(at: file, to: copy)
                return include(try shelf.add(copy, title: file.deletingPathExtension().lastPathComponent, kind: kind), kind)
            } catch {
                say(tr("“{}” could not be copied: {}", file.lastPathComponent, error.localizedDescription))
                return nil
            }
            #endif
        }.reversed()
    }

    private static func unfold(_ file: URL) -> [URL] {
        guard (try? file.resourceValues(forKeys: [.isDirectoryKey]).isDirectory) == true else { return [file] }
        let inside = FileManager.default.enumerator(at: file, includingPropertiesForKeys: nil, options: [.skipsHiddenFiles, .skipsPackageDescendants])
        return (inside?.allObjects as? [URL] ?? []).sorted { $0.path().localizedStandardCompare($1.path()) == .orderedAscending }
    }

    private func include(_ file: URL, _ kind: Format.Kind) -> Item {
        let place = file.standardizedFileURL
        if let same = items.first(where: { $0.file?.standardizedFileURL.path() == place.path() }) { return same }
        let bytes = (try? place.resourceValues(forKeys: [.fileSizeKey]).fileSize).map(Int64.init) ?? 0
        let item = Item(file: place, bytes: bytes, kind: kind)
        items.insert(item, at: 0)
        leaveOut([place], false)
        Task {
            let length = (try? await AVURLAsset(url: place, options: [AVURLAssetPreferPreciseDurationAndTimingKey: true]).load(.duration).seconds).flatMap { $0.isFinite && $0 > 0 ? $0 : nil }
            if let seconds = length == nil ? await VLCFile.length(place) : length { learned(length: seconds, of: item.id) }
            if let artist = await Covers.artist(of: place) { change(item.id) { $0.channel = artist } }
        }
        return item
    }

    /// The ads inside a saved video as they are known today, or as they were when it was last online.
    @discardableResult func findAds(in item: Item) async -> [Ad] {
        guard let link = item.link else { return [] }
        guard let found = await shared.ads.find(link) else { return item.ads ?? [] }
        if self.item(item.id)?.ads != found { change(item.id) { $0.ads = found } }
        return found
    }

    /// What is said in a saved video. Kept beside the list, so it is there without a connection too.
    @discardableResult func words(of item: Item) async -> Words? {
        guard item.kind == .video, let link = item.link else { return nil }
        let place = wordsFile(item.id)
        var old: Words?
        if let data = try? Data(contentsOf: place), let kept = try? JSONDecoder().decode(Words?.self, from: data) {
            guard kept.isReal != true, kept.caption.isAutomatic else { return kept }
            old = kept
        }
        guard let stream = try? await asked.of(link) else { return old }
        var words: Words?
        if let caption = stream.captions.first {
            let cues = await caption.cues()
            guard !cues.isEmpty else { return old }
            words = Words(caption: caption, cues: cues, isReal: true)
        }
        guard self.item(item.id) != nil else { return nil }
        do {
            try FileManager.default.createDirectory(at: place.deletingLastPathComponent(), withIntermediateDirectories: true)
            try JSONEncoder().encode(words).write(to: place, options: .atomic)
        } catch { print("Otium: captions not kept: \(error)") }
        return words
    }

    private func wordsFile(_ id: Item.ID) -> URL { support.appending(path: "captions").appending(path: id.uuidString + ".json") }

    /// Takes in files that appeared in the app's folders without it.
    public func look() {
        let out = Set(settings.stringArray(forKey: "leftOut") ?? [])
        for (file, kind) in shelf.files() where !out.contains(file.standardizedFileURL.path()) { _ = include(file, kind) }
    }

    // MARK: Changing items

    func rename(_ id: Item.ID, to title: String) {
        let title = title.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !title.isEmpty, let item = item(id), title != item.title else { return }
        do {
            var state = item.state
            if case .saved(let file, let bytes) = state { state = .saved(file: try shelf.rename(file, to: title), bytes: bytes) }
            change(id) { $0.title = title; $0.state = state; $0.isRenamed = true }
            onRemoved()
        } catch {
            say(tr("It could not be renamed: {}", error.localizedDescription))
        }
    }

    func learned(length: Double, of id: Item.ID) {
        if let item = item(id), abs(Double(item.seconds ?? 0) - length) > 1 { change(id) { $0.seconds = Int(length.rounded()) } }
    }

    func keep(place: Double, of id: Item.ID) {
        if let item = item(id), item.position != place { change(id) { $0.position = place } }
    }

    // MARK: Playlists

    @discardableResult func addPlaylist(_ name: String, with ids: [Item.ID] = []) -> Playlist {
        let taken = Set(playlists.map(\.name)), clean = name.trimmingCharacters(in: .whitespacesAndNewlines)
        let playlist = Playlist(name: Names.free(clean.isEmpty ? tr("New playlist") : clean) { taken.contains($0) }, items: ids)
        playlists.append(playlist)
        return playlist
    }

    func put(_ ids: [Item.ID], in playlist: Playlist.ID) {
        edit(playlist) { list in list.items += ids.filter { !list.items.contains($0) } }
    }

    func take(_ ids: Set<Item.ID>, from playlist: Playlist.ID) { edit(playlist) { $0.items.removeAll { ids.contains($0) } } }
    func move(in playlist: Playlist.ID, from: IndexSet, to: Int) { edit(playlist) { $0.items.move(fromOffsets: from, toOffset: to) } }
    func rename(playlist: Playlist.ID, to name: String) {
        let name = name.trimmingCharacters(in: .whitespacesAndNewlines)
        if !name.isEmpty { edit(playlist) { $0.name = name } }
    }
    func remove(playlist: Playlist.ID) {
        guard let place = playlists.firstIndex(where: { $0.id == playlist }) else { return }
        let gone = playlists.remove(at: place)
        say(tr("“{}” is deleted. What was in it stays in your library.", gone.name)) { [self] in playlists.insert(gone, at: min(place, playlists.count)) }
    }

    private func edit(_ id: Playlist.ID, _ change: (inout Playlist) -> Void) {
        guard let index = playlists.firstIndex(where: { $0.id == id }) else { return }
        change(&playlists[index])
    }

    // MARK: Downloading

    func downloadReady() {
        keepGathered()
        items = items.map { item in
            var item = item
            if item.state == .ready { item.state = .waiting }
            return item
        }
        fill()
    }

    func download(_ id: Item.ID) {
        change(id) { $0.state = .waiting }
        isOffline = false
        fill()
    }

    /// Stops and forgets one that is on its way.
    func stop(_ id: Item.ID) { remove([id]) }

    /// Takes items off the list. Their files stay.
    func remove(_ ids: Set<Item.ID>) {
        for id in ids {
            tasks[id]?.cancel()
            try? FileManager.default.removeItem(at: staging(id))
            try? FileManager.default.removeItem(at: wordsFile(id))
            item(id).map(covers.forget)
        }
        items.removeAll { ids.contains($0.id) }
        playlists = playlists.map { var list = $0; list.items.removeAll { ids.contains($0) }; return list }
        onRemoved()
    }

    /// As `remove`, but he can take it back for a moment. `withFiles` puts the files in the Trash too.
    func discard(_ ids: Set<Item.ID>, withFiles: Bool) {
        let were = items, lists = playlists, gone = were.filter { ids.contains($0.id) }, files = withFiles ? files(ids) : []
        guard !gone.isEmpty else { return }
        remove(ids)
        var moved: [(from: URL, to: URL)] = []
        for file in files {
            do { if let place = try Device.delete(file) { moved.append((file, place)) } } catch { return say(tr("“{}” could not be deleted: {}", file.lastPathComponent, error.localizedDescription)) }
        }
        if !withFiles { leaveOut(gone.compactMap(\.file), true) }
        let what = gone.count == 1 ? tr(files.isEmpty ? "“{}” is out of the library" : "“{}” is in the Trash", gone[0].title ?? tr("That one"))
            : tr(files.isEmpty ? "{} items are out of the library" : "{} items are in the Trash", gone.count)
        say(what) { [self] in
            for (from, to) in moved { try? FileManager.default.moveItem(at: to, to: from) }
            leaveOut(gone.compactMap(\.file), false)
            let now = Dictionary(uniqueKeysWithValues: items.map { ($0.id, $0) })
            let back = were.compactMap { old -> Item? in
                if let same = now[old.id] { return same }
                guard ids.contains(old.id) else { return nil }
                var old = old
                if old.state == .saving { old.state = .waiting }
                return old
            }
            items = items.filter { new in !were.contains { $0.id == new.id } } + back
            playlists = playlists.map { list in
                guard let old = lists.first(where: { $0.id == list.id })?.items else { return list }
                var list = list
                list.items = old.filter { list.items.contains($0) || ids.contains($0) } + list.items.filter { !old.contains($0) }
                return list
            }
            fill()
        }
    }

    /// Files he took off the list stay in the app's folders, and must not come back by themselves.
    private func leaveOut(_ files: [URL], _ out: Bool) {
        let paths = Set(files.map { $0.standardizedFileURL.path() }), had = Set(settings.stringArray(forKey: "leftOut") ?? [])
        settings.set(Array(out ? had.union(paths) : had.subtracting(paths)), forKey: "leftOut")
    }

    /// Stops the engine. What was running starts again on the next launch.
    public func quit() { for task in tasks.values { task.cancel() } }

    /// The connection is gone. What waits goes on by itself: it is tried again after a while, and ever less often.
    private(set) var isOffline = false
    @ObservationIgnored private var pause = firstPause
    private static let firstPause = Duration.seconds(10), lastPause = Duration.seconds(120)

    private func waitForConnection(_ id: Item.ID) {
        change(id) { $0.state = .waiting }
        guard !isOffline else { return }
        isOffline = true
        Task {
            try? await Task.sleep(for: pause)
            pause = min(pause * 2, Self.lastPause)
            isOffline = false
            fill()
        }
    }

    private func fill() {
        if !isOffline { for item in items where item.state == .waiting && tasks[item.id] == nil {
            guard tasks.count < Self.atOnce else { break }
            change(item.id) { $0.state = .saving }
            tasks[item.id] = Task { await run(item) }
        } }
        tellBusy()
        #if os(macOS)
        let unfinished = items.count { $0.isUnfinished }
        if unfinished > 0, activity == nil {
            activity = ProcessInfo.processInfo.beginActivity(options: [.userInitiated, .idleSystemSleepDisabled], reason: tr("Downloading"))
        } else if unfinished == 0, let running = activity {
            ProcessInfo.processInfo.endActivity(running)
            activity = nil
        }
        #endif
    }

    private func tellBusy() {
        let unfinished = items.count { $0.isUnfinished }
        Device.badge(unfinished)
        onBusy(unfinished, progress.isEmpty ? 0 : progress.values.reduce(0, +) / Double(max(1, unfinished)))
    }

    private func run(_ item: Item) async {
        defer {
            tasks[item.id] = nil
            progress[item.id] = nil
            fill()
        }
        do {
            let file: URL
            do {
                file = try await save(item)
            } catch let failure as DownloadFailure where failure.engineMayBeOld {
                guard try await engine.update() else { throw failure }
                file = try await save(item)
            }
            let bytes = try FileManager.default.attributesOfItem(atPath: file.path(percentEncoded: false))[.size] as? Int64 ?? 0
            change(item.id) { $0.state = .saved(file: file, bytes: bytes) }
            pause = Self.firstPause
            Task { await findAds(in: item); await words(of: item) }
        } catch is CancellationError {
            return
        } catch {
            guard !Task.isCancelled else { return }
            if (error as? DownloadFailure)?.message == "No connection." { return waitForConnection(item.id) }
            change(item.id) { $0.state = .failed(message: (error as? DownloadFailure)?.message ?? error.localizedDescription) }
        }
    }

    private func save(_ item: Item) async throws -> URL {
        guard let link = item.link else { throw CancellationError() }
        let format = shared.format(item.formatID)
        let folder = staging(item.id).appending(path: format.id)
        let (lines, feed) = AsyncStream.makeStream(of: OutputLine.self)
        let watcher = Task {
            var steps = ProgressLine(kind: format.kind)
            for await line in lines { show(line, of: item.id, steps: &steps) }
        }
        defer {
            feed.finish()
            watcher.cancel()
        }
        let finished = try await engine.download(link, as: format, staging: folder) { feed.yield($0) }
        try Task.checkCancellation()
        // His own name for it wins over YouTube's, also when he gave it while it was on its way.
        let title = self.item(item.id)?.title ?? finished.deletingPathExtension().lastPathComponent
        let kept = try shelf.add(finished, title: title, kind: format.kind)
        try? FileManager.default.removeItem(at: staging(item.id))
        return kept
    }

    private func show(_ line: OutputLine, of id: Item.ID, steps: inout ProgressLine) {
        switch line {
        case .info(let title, let channel, let seconds):
            change(id) {
                if !$0.isRenamed { $0.title = title }
                $0.channel = channel ?? $0.channel
                $0.seconds = seconds ?? $0.seconds
            }
        case .progress(let stream, let done, let total):
            let now = steps.update(stream: stream, done: done, total: total)
            if abs(now - (progress[id] ?? 0)) >= 0.005 { progress[id] = now; tellBusy() }
        case .file:
            break
        }
    }

    /// Once a day. Without a connection the current engine simply stays.
    private func refreshEngine() async {
        let last = settings.double(forKey: "engineChecked")
        guard Date.now.timeIntervalSince1970 - last > Self.day else { return }
        Task {
            guard (try? await engine.update()) != nil else { return }
            settings.set(Date.now.timeIntervalSince1970, forKey: "engineChecked")
        }
    }

    // MARK: Files

    func files(_ ids: Set<Item.ID>) -> [URL] {
        items.compactMap { item in
            guard ids.contains(item.id), let file = item.file else { return nil }
            return FileManager.default.fileExists(atPath: file.path(percentEncoded: false)) ? file : nil
        }
    }

    private func staging(_ id: Item.ID) -> URL { support.appending(path: "partial").appending(path: id.uuidString) }

    func change(_ id: Item.ID, _ edit: (inout Item) -> Void) {
        guard let index = items.firstIndex(where: { $0.id == id }) else { return }
        edit(&items[index])
    }

    private func save() {
        do { try itemsFile.save(items) } catch { say(tr("The list could not be saved: {}", error.localizedDescription)) }
    }

    private func save(playlists: [Playlist]) {
        do { try playlistsFile.save(playlists) } catch { say(tr("The playlists could not be saved: {}", error.localizedDescription)) }
    }

    func say(_ text: String) { say(text, undo: nil) }

    func say(_ text: String, undo back: (() -> Void)?) {
        telling?.cancel()
        notice = text
        undo = back.map { back in { [weak self] in self?.hush(); back() } }
        telling = Task {
            try? await Task.sleep(for: .seconds(back == nil ? 4 : 7))
            if !Task.isCancelled { hush() }
        }
    }

    private func hush() {
        telling?.cancel()
        notice = nil
        undo = nil
    }
}
