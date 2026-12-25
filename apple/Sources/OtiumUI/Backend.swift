import AVFoundation
import AVKit
import SwiftUI
import SwiftVLC

/// What a player engine tells the app.
enum Report {
    case time(Double)
    case length(Double)
    case playing(Bool)
    case waiting(Bool)
    case choices
    case ended
    /// The picture is in its own small window, or no longer is.
    case floats(Bool)
    /// He sent the picture back to the app.
    case returns
    /// The height of the picture as it comes in.
    case picture(Int)
    /// This engine cannot play it.
    case refused(String)
}

/// A language or a set of subtitles inside a file.
struct Choice: Identifiable, Equatable {
    enum Kind { case sound, words }
    let kind: Kind
    let id: String
    let name: String
    let isOn: Bool
}

/// One way to play a file: the system's, or VLC's.
@MainActor protocol Backend: AnyObject {
    var report: (Report) -> Void { get set }
    var view: AnyView { get }
    func open(_ address: URL, at seconds: Double, speed: Double)
    func play()
    func pause()
    func seek(to seconds: Double)
    func set(speed: Double)
    func set(volume: Double)
    /// The tallest picture to ask for, or nothing to follow the connection.
    func set(quality: Int?)
    func close()
    func choices() async -> [Choice]
    /// No id turns the subtitles off.
    func choose(_ id: String?, _ kind: Choice.Kind) async
}

extension Backend { func set(quality: Int?) {} }

/// AVFoundation: the least battery, picture in picture, AirPlay.
@MainActor final class SystemBackend: NSObject, Backend {
    var report: (Report) -> Void = { _ in }
    private let player = AVPlayer()
    private let layer = AVPlayerLayer()
    private var pip: AVPictureInPictureController?
    private var playsOnReturn = false
    private var watchers: [NSKeyValueObservation] = []
    private var ending: NSObjectProtocol?
    private var clock: Any?
    private var wanted = false
    private var speed = 1.0
    private var quality: Int?

    override init() {
        super.init()
        player.audiovisualBackgroundPlaybackPolicy = .continuesIfPossible
        layer.player = player
        layer.videoGravity = .resizeAspect
        if AVPictureInPictureController.isPictureInPictureSupported() {
            pip = AVPictureInPictureController(playerLayer: layer)
            pip?.delegate = self
            #if os(iOS)
            pip?.canStartPictureInPictureAutomaticallyFromInline = true
            #endif
        }
        clock = player.addPeriodicTimeObserver(forInterval: CMTime(value: 1, timescale: 4), queue: .main) { [weak self] time in
            MainActor.assumeIsolated { self?.report(.time(time.seconds)) }
        }
        watchers.append(player.observe(\.timeControlStatus) { [weak self] _, _ in
            Task { @MainActor in self?.say() }
        })
    }

    var view: AnyView { AnyView(LayerView(layer: layer)) }
    var hasPictureInPicture: Bool { pip != nil }
    func togglePictureInPicture() { pip.map { $0.isPictureInPictureActive ? $0.stopPictureInPicture() : $0.startPictureInPicture() } }

    private func say() {
        if player.timeControlStatus == .playing { player.currentItem?.preferredForwardBufferDuration = 0 }
        report(.waiting(player.timeControlStatus == .waitingToPlayAtSpecifiedRate))
        report(.playing(player.timeControlStatus != .paused))
    }

    func open(_ address: URL, at seconds: Double, speed: Double) {
        self.speed = speed
        wanted = true
        watchers.removeLast(watchers.count - 1)
        ending.map(NotificationCenter.default.removeObserver)
        let item = AVPlayerItem(asset: AVURLAsset(url: address, options: address.isFileURL ? [AVURLAssetPreferPreciseDurationAndTimingKey: true] : nil))
        item.audioTimePitchAlgorithm = .timeDomain
        if !address.isFileURL {
            // YouTube starts in half the time this way; the buffer grows again once it plays.
            item.startsOnFirstEligibleVariant = true
            item.preferredForwardBufferDuration = 2
            if let quality { item.preferredMaximumResolution = CGSize(width: quality * 8, height: quality) }
        }
        watchers.append(item.observe(\.presentationSize) { [weak self] item, _ in
            let height = Int(item.presentationSize.height)
            Task { @MainActor in if self?.player.currentItem === item, height > 0 { self?.report(.picture(height)) } }
        })
        watchers.append(item.observe(\.status) { [weak self] item, _ in
            let status = item.status, reason = item.error?.localizedDescription ?? "", length = item.duration.seconds
            Task { @MainActor in
                guard let self, self.player.currentItem === item else { return }
                if status == .failed { self.report(.refused(reason)) }
                if status == .readyToPlay { self.report(.length(length.isFinite ? length : 0)) }
            }
        })
        ending = NotificationCenter.default.addObserver(forName: AVPlayerItem.didPlayToEndTimeNotification, object: item, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated { self?.report(.ended) }
        }
        player.replaceCurrentItem(with: item)
        if seconds > 0 { player.seek(to: CMTime(seconds: seconds, preferredTimescale: 600)) }
        player.playImmediately(atRate: Float(speed))
    }

    func play() { player.rate = Float(speed) }
    func pause() { player.pause() }
    func seek(to seconds: Double) { player.seek(to: CMTime(seconds: seconds, preferredTimescale: 600), toleranceBefore: .zero, toleranceAfter: .zero) }
    func set(speed: Double) {
        self.speed = speed
        if player.rate != 0 { player.rate = Float(speed) }
    }
    func set(volume: Double) { player.volume = Float(volume) }
    func set(quality: Int?) { self.quality = quality }
    func close() {
        player.pause()
        player.replaceCurrentItem(with: nil)
    }

    private func group(_ kind: Choice.Kind) async -> AVMediaSelectionGroup? {
        try? await player.currentItem?.asset.loadMediaSelectionGroup(for: kind == .sound ? .audible : .legible)
    }

    func choices() async -> [Choice] {
        var found: [Choice] = []
        for kind in [Choice.Kind.sound, .words] {
            guard let group = await group(kind), let item = player.currentItem else { continue }
            let chosen = item.currentMediaSelection.selectedMediaOption(in: group)
            let options = AVMediaSelectionGroup.playableMediaSelectionOptions(from: group.options).filter { !$0.hasMediaCharacteristic(.containsOnlyForcedSubtitles) }
            found += options.enumerated().map { Choice(kind: kind, id: String($0), name: $1.displayName, isOn: $1 == chosen) }
        }
        return found
    }

    func choose(_ id: String?, _ kind: Choice.Kind) async {
        guard let group = await group(kind), let item = player.currentItem else { return }
        let options = AVMediaSelectionGroup.playableMediaSelectionOptions(from: group.options).filter { !$0.hasMediaCharacteristic(.containsOnlyForcedSubtitles) }
        item.select(id.flatMap(Int.init).flatMap { options.indices.contains($0) ? options[$0] : nil }, in: group)
    }
}

/// VLC's engine, for everything else.
@MainActor final class VLCBackend: Backend {
    var report: (Report) -> Void = { _ in }
    private let player = SwiftVLC.Player()
    private var watcher: Task<Void, Never>?
    private var start = 0.0
    /// VLC lets go of a file at its end; playing again opens it again.
    private var isOver = false
    private var speed = 1.0

    private var isShown = false
    private var opening: Task<Void, Never>?

    var view: AnyView { AnyView(VideoView(player).onAppear { self.isShown = true }.onDisappear { self.isShown = false }) }

    func open(_ address: URL, at seconds: Double, speed: Double) {
        start = seconds
        isOver = false
        self.speed = speed
        watcher?.cancel()
        let events = player.events
        watcher = Task { [weak self] in
            for await event in events { self?.heard(event) }
        }
        opening?.cancel()
        opening = Task {
            // Without a place to draw VLC drops the picture, so it gets a moment to appear. In the background there is none.
            for _ in 0..<25 where !isShown { try? await Task.sleep(for: .milliseconds(20)) }
            guard !Task.isCancelled else { return }
            do { try player.play(url: address) } catch { report(.refused("\(error)")) }
        }
    }

    private func heard(_ event: PlayerEvent) {
        switch event {
        case .timeChanged(let time):
            // A clock that moves is the best sign of all; the first signs can come before anyone listens.
            report(.time(time.seconds))
            report(.waiting(false))
            report(.playing(player.state.isPlaying))
            if let length = player.duration { report(.length(length.seconds)) }
        case .tracksChanged: report(.choices)
        case .lengthChanged(let length): report(.length(length.seconds))
        case .stateChanged(let state): heard(state)
        case .endReached:
            isOver = true
            report(.ended)
        default: break
        }
    }

    private func heard(_ state: PlayerState) {
        if state.isPlaying {
            if start > 0 { seek(to: start); start = 0 }
            setRate()
        }
        if state.isError { report(.refused("VLC's engine could not open it")) }
        report(.waiting(state.isOpening || state.isBuffering))
        report(.playing(state.isPlaying || state.isOpening || state.isBuffering))
    }

    func play() {
        guard isOver else { return player.resume() }
        isOver = false
        do { try player.play() } catch { report(.refused("\(error)")) }
    }
    func pause() { player.pause() }
    func seek(to seconds: Double) { if isOver { start = seconds } else { try? player.seek(to: .seconds(seconds)) } }
    func set(speed: Double) {
        self.speed = speed
        setRate()
    }
    private func setRate() { try? player.setPlaybackRate(PlaybackRate(Float(speed))) }
    func set(volume: Double) { try? player.setAudioVolume(Volume(Float(volume))) }
    func close() {
        opening?.cancel()
        watcher?.cancel()
        player.stop()
    }

    func choices() async -> [Choice] {
        func name(_ track: Track) -> String {
            track.language.flatMap { Locale.current.localizedString(forIdentifier: $0) } ?? track.trackDescription ?? track.name
        }
        return player.audioTracks.map { Choice(kind: .sound, id: $0.id, name: name($0), isOn: $0.id == player.selectedAudioTrack?.id) }
            + player.subtitleTracks.map { Choice(kind: .words, id: $0.id, name: name($0), isOn: $0.id == player.selectedSubtitleTrack?.id) }
    }

    func choose(_ id: String?, _ kind: Choice.Kind) async {
        switch kind {
        case .sound: if let track = player.audioTracks.first(where: { $0.id == id }) { player.selectedAudioTrack = track }
        case .words: player.selectedSubtitleTrack = player.subtitleTracks.first { $0.id == id }
        }
    }

    func add(subtitles file: URL) { try? player.addExternalTrack(from: file, type: .subtitle) }
}

extension Duration {
    var seconds: Double { Double(components.seconds) + Double(components.attoseconds) / 1e18 }
}

#if os(macOS)
private struct LayerView: NSViewRepresentable {
    let layer: AVPlayerLayer
    final class Surface: NSView {
        let picture: AVPlayerLayer
        init(_ picture: AVPlayerLayer) {
            self.picture = picture
            super.init(frame: .zero)
            wantsLayer = true
            layer?.addSublayer(picture)
        }
        required init?(coder: NSCoder) { nil }
        override func layout() {
            super.layout()
            CATransaction.begin()
            CATransaction.setDisableActions(true)
            picture.frame = bounds
            CATransaction.commit()
        }
    }
    func makeNSView(context: Context) -> Surface { Surface(layer) }
    func updateNSView(_ view: Surface, context: Context) {}
}
#else
private struct LayerView: UIViewRepresentable {
    let layer: AVPlayerLayer
    final class Surface: UIView {
        let picture: AVPlayerLayer
        init(_ picture: AVPlayerLayer) {
            self.picture = picture
            super.init(frame: .zero)
            layer.addSublayer(picture)
        }
        required init?(coder: NSCoder) { nil }
        override func layoutSubviews() {
            super.layoutSubviews()
            CATransaction.begin()
            CATransaction.setDisableActions(true)
            picture.frame = bounds
            CATransaction.commit()
        }
    }
    func makeUIView(context: Context) -> Surface { Surface(layer) }
    func updateUIView(_ view: Surface, context: Context) {}
}
#endif

/// VLC's engine asked about files the system does not read.
enum VLCFile {
    static func length(_ file: URL) async -> Double? {
        guard let media = try? Media(url: file), (try? await media.parse()) != nil else { return nil }
        return media.duration?.seconds
    }

    static func picture(_ file: URL) async -> Data? {
        guard let media = try? Media(url: file), (try? await media.parse()) != nil, media.tracks().contains(where: { $0.type == .video }) else { return nil }
        let at = min((media.duration?.seconds ?? 0) * 0.1, 30)
        return try? await media.thumbnail(at: .seconds(at), width: 1280, seekMode: .fast)
    }
}

extension SystemBackend: AVPictureInPictureControllerDelegate {
    nonisolated func pictureInPictureControllerDidStartPictureInPicture(_ controller: AVPictureInPictureController) {
        MainActor.assumeIsolated { report(.floats(true)) }
    }

    nonisolated func pictureInPictureController(_ controller: AVPictureInPictureController, restoreUserInterfaceForPictureInPictureStopWithCompletionHandler done: @escaping (Bool) -> Void) {
        nonisolated(unsafe) let done = done
        MainActor.assumeIsolated {
            playsOnReturn = player.rate > 0
            report(.returns)
            // The system stops a film whose place is not on the screen yet, so it hears "ready" once it is.
            Task { try? await Task.sleep(for: .milliseconds(350)); done(true) }
        }
    }

    nonisolated func pictureInPictureControllerDidStopPictureInPicture(_ controller: AVPictureInPictureController) {
        MainActor.assumeIsolated {
            report(.floats(false))
            if playsOnReturn, player.rate == 0 { play() }
            playsOnReturn = false
        }
    }
}
