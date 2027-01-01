import Foundation

/// What YouTube answered about a video stays good for hours. So one he comes back to starts at once, and so does the next one, asked for ahead.
@MainActor public final class Asked {
    /// An address belongs to one connection and ends after six hours.
    static let good = Duration.seconds(3 * 3600), fresh = Duration.seconds(60), most = 30

    private let clock: () -> ContinuousClock.Instant
    private let ask: @Sendable (URL) async throws -> Stream
    private var answers: [(link: URL, at: ContinuousClock.Instant, stream: Stream)] = []
    private var coming: (link: URL, task: Task<Stream?, Never>)?
    private var forgotten: (link: URL, at: ContinuousClock.Instant)?

    public init(clock: @escaping () -> ContinuousClock.Instant = { .now }, _ ask: @escaping @Sendable (URL) async throws -> Stream) {
        self.clock = clock
        self.ask = ask
    }

    private func kept(_ link: URL) -> Stream? {
        answers.first { $0.link == link && $0.at.duration(to: clock()) < Self.good }?.stream
    }

    private func keep(_ stream: Stream, for link: URL) {
        guard !stream.isLive else { return }
        answers.removeAll { $0.link == link }
        answers.append((link, clock(), stream))
        if answers.count > Self.most { answers.removeFirst() }
    }

    public func of(_ link: URL) async throws -> Stream {
        if let known = kept(link) { return known }
        if let coming, coming.link == link, let stream = await coming.task.value { return stream }
        let stream = try await ask(link)
        keep(stream, for: link)
        return stream
    }

    /// He will probably want this one next. What goes wrong is asked again, and said, when he gets there.
    public func ahead(_ link: URL) {
        guard kept(link) == nil, coming?.link != link else { return }
        coming?.task.cancel()
        coming = (link, Task { [ask] in
            let stream = try? await ask(link)
            if let stream { keep(stream, for: link) }
            if coming?.link == link { coming = nil }
            return stream
        })
    }

    /// An answer did not play. True when asking again can help: once, and not again within a minute.
    public func forget(_ link: URL) -> Bool {
        let isFirst = forgotten.map { $0.link != link || $0.at.duration(to: clock()) > Self.fresh } ?? true
        forgotten = (link, clock())
        guard let at = answers.firstIndex(where: { $0.link == link }) else { return false }
        answers.remove(at: at)
        return isFirst
    }
}
