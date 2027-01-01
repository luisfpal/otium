#if os(macOS)
import Foundation

/// yt-dlp as a program beside the app.
public struct Engine: MediaEngine {
    public struct Tools: Sendable {
        let quickjs: URL
        let ffmpeg: URL

        public init(quickjs: URL, ffmpeg: URL) {
            self.quickjs = quickjs
            self.ffmpeg = ffmpeg
        }

        var arguments: [String] {
            ["--no-js-runtimes", "--js-runtimes", "quickjs:" + quickjs.path(percentEncoded: false),
             "--ffmpeg-location", ffmpeg.path(percentEncoded: false)]
        }
    }

    let tools: Tools
    let shared: Shared
    let update: EngineUpdate

    public init(tools: Tools, shared: Shared, update: EngineUpdate) {
        self.tools = tools
        self.shared = shared
        self.update = update
    }

    /// Downloads into `staging`, which may hold a partial file from before, and returns the finished file.
    public func download(_ link: URL, as format: Format, staging: URL, onLine: @escaping @Sendable (OutputLine) -> Void) async throws -> URL {
        try FileManager.default.createDirectory(at: staging, withIntermediateDirectories: true)
        let arguments = tools.arguments + shared.common + format.args
            + ["-P", staging.path(percentEncoded: false), "--", link.absoluteString]
        let result = try await Self.run(await update.current().tool, arguments) { line in
            if let parsed = OutputLine(line) { onLine(parsed) }
        }
        if result.status != 0 { throw shared.failures.explain(result.errors) }
        for line in result.output.reversed() {
            if case .file(let file)? = OutputLine(line) { return file }
        }
        throw DownloadFailure(message: shared.failures.nothingSaved, engineMayBeOld: false, log: result.errors)
    }

    /// The videos of a playlist or channel, without downloading them.
    public func entries(of list: URL) async throws -> VideoList {
        let result = try await Self.run(await update.current().tool, tools.arguments + shared.list + ["--", list.absoluteString]) { _ in }
        guard result.status == 0 else { throw shared.failures.explain(result.errors) }
        return try EngineAnswer.entries(Data(result.output.joined(separator: "\n").utf8))
    }

    public func stream(_ link: URL) async throws -> Stream {
        let tool = await update.current().tool
        var log = ""
        for arguments in shared.stream {
            let result = try await Self.run(tool, tools.arguments + arguments + ["--", link.absoluteString]) { _ in }
            if result.status == 0, let stream = try EngineAnswer.stream(Data(result.output.joined(separator: "\n").utf8)) { return stream }
            log = result.errors
            // The slower way would hear the same, seconds later.
            let why = shared.failures.explain(log)
            if why.isForPage || why.message == "No connection." { throw why }
        }
        throw shared.failures.explain(log)
    }

    public func update() async throws -> Bool { try await update.run() }

    public struct RunResult: Sendable {
        public let status: Int32
        public let output: [String]
        public let errors: String
    }

    public static func run(_ tool: URL, _ arguments: [String], onLine: @escaping @Sendable (String) -> Void) async throws -> RunResult {
        let process = Process()
        let output = Pipe(), errors = Pipe()
        process.executableURL = tool
        process.arguments = arguments
        process.standardOutput = output
        process.standardError = errors
        process.standardInput = FileHandle.nullDevice
        let handle = Running(process)
        // Asked for before it starts. waitUntilExit can miss an end that comes early, and then waits forever.
        let (ended, end) = AsyncStream<Int32>.makeStream()
        process.terminationHandler = { end.yield($0.terminationStatus); end.finish() }

        return try await withTaskCancellationHandler {
            try Task.checkCancellation()
            try process.run()
            if Task.isCancelled { handle.stop() }
            async let errorText = String(decoding: errors.fileHandleForReading.readToEndInBackground(), as: UTF8.self)
            var lines: [String] = []
            for try await line in output.fileHandleForReading.bytes.lines {
                onLine(line)
                if !line.hasPrefix("OG|") { lines.append(line) }
            }
            let log = await errorText
            var status: Int32 = -1
            for await code in ended { status = code }
            try Task.checkCancellation()
            return RunResult(status: status, output: lines, errors: log)
        } onCancel: {
            handle.stop()
        }
    }
}

/// `Process` is documented as safe to signal from any thread but is not marked Sendable.
private final class Running: @unchecked Sendable {
    private let process: Process
    init(_ process: Process) { self.process = process }
    func stop() { if process.isRunning { process.interrupt() } }
}

private extension FileHandle {
    func readToEndInBackground() async -> Data {
        await withCheckedContinuation { continuation in
            DispatchQueue.global().async { continuation.resume(returning: (try? self.readToEnd()) ?? Data()) }
        }
    }
}
#endif
