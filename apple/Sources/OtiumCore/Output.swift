import Foundation

/// One line printed by the engine, in the shapes set in `shared/formats.json`.
public enum OutputLine: Equatable, Sendable {
    case info(title: String, channel: String?, seconds: Int?)
    case progress(stream: String, done: Double, total: Double?)
    case file(URL)

    public init?(_ line: String) {
        if line.hasPrefix("OGI|") {
            let parts = line.split(separator: "|", maxSplits: 3, omittingEmptySubsequences: false).map(String.init)
            guard parts.count == 4 else { return nil }
            self = .info(title: parts[3], channel: parts[2] == "NA" ? nil : parts[2], seconds: Double(parts[1]).map { Int($0) })
        } else if line.hasPrefix("OGF|") {
            self = .file(URL(filePath: String(line.dropFirst(4))))
        } else if line.hasPrefix("OG|") {
            let parts = line.split(separator: "|", omittingEmptySubsequences: false).map(String.init)
            guard parts.count == 4, let done = Double(parts[2]) else { return nil }
            self = .progress(stream: parts[1], done: done, total: Double(parts[3]))
        } else {
            return nil
        }
    }
}

/// Turns the separate picture and sound downloads into one line that only moves forward.
public struct ProgressLine: Sendable {
    private static let pictureShare = 0.92
    private var streams: [String] = []
    private var fraction = 0.0
    private let kind: Format.Kind

    public init(kind: Format.Kind) { self.kind = kind }

    public mutating func update(stream: String, done: Double, total: Double?) -> Double {
        if !streams.contains(stream) { streams.append(stream) }
        guard let total, total > 0 else { return fraction }
        let part = min(done / total, 1)
        let now = switch (kind, streams.count) {
        case (.audio, _): part
        case (.video, 1): part * Self.pictureShare
        case (.video, _): Self.pictureShare + part * (1 - Self.pictureShare)
        }
        fraction = max(fraction, now)
        return fraction
    }
}
