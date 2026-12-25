import Foundation
import JavaScriptCore
import OtiumCore

/// yt-dlp running inside this process, because iPhone starts no second program.
final class PythonEngine: @unchecked Sendable {
    static let shared = PythonEngine()

    private let queue = DispatchQueue(label: "otium.python.start")
    private var started: Result<String, DownloadFailure>?
    private let lock = NSLock()
    private var listeners: [Int64: @Sendable (String) -> Void] = [:]
    private var lastJob: Int64 = 0

    /// Starts Python with one yt-dlp and returns its version.
    func start(home: URL, code: URL, ytdlp: URL) throws -> String {
        try queue.sync {
            if let started { return try started.get() }
            let failure = og_start(home.path(percentEncoded: false), code.path(percentEncoded: false),
                { job, text in PythonEngine.shared.heard(job, String(cString: text!)) },
                { code in strdup(PythonEngine.javascript(String(cString: code!))) })
            let result: Result<String, DownloadFailure>
            if let failure {
                result = .failure(DownloadFailure(message: "The engine did not start.", engineMayBeOld: false, log: Self.take(failure)))
            } else {
                result = Self.call("load", 0, ytdlp.path(percentEncoded: false))
            }
            started = result
            return try result.get()
        }
    }

    /// Changes to a newer yt-dlp without leaving the app.
    func load(_ ytdlp: URL) throws { _ = try Self.call("load", 0, ytdlp.path(percentEncoded: false)).get() }

    /// Runs one function of engine.py on a thread of its own.
    func ask(_ function: String, _ request: [String: Any], onLine: @escaping @Sendable (String) -> Void = { _ in }) async throws -> String {
        let text = String(decoding: try JSONSerialization.data(withJSONObject: request), as: UTF8.self)
        let job = lock.withLock { lastJob += 1; listeners[lastJob] = onLine; return lastJob }
        defer { lock.withLock { listeners[job] = nil } }
        let result: Result<String, DownloadFailure> = await withTaskCancellationHandler {
            await withCheckedContinuation { continuation in
                let thread = Thread { continuation.resume(returning: Self.call(function, job, text)) }
                thread.stackSize = 8 << 20
                thread.start()
            }
        } onCancel: {
            DispatchQueue.global().async { _ = Self.call("stop", job, "") }
        }
        try Task.checkCancellation()
        return try result.get()
    }

    private func heard(_ job: Int64, _ text: String) {
        lock.withLock { listeners[job] }?(text)
    }

    private static func call(_ function: String, _ job: Int64, _ argument: String) -> Result<String, DownloadFailure> {
        let text = take(og_call(function, job, argument))
        guard text.first != "\u{1}" else {
            return .failure(DownloadFailure(message: "", engineMayBeOld: true, log: String(text.dropFirst())))
        }
        return .success(text)
    }

    private static func take(_ text: UnsafeMutablePointer<CChar>) -> String {
        defer { free(text) }
        return String(cString: text)
    }

    /// What a command line JavaScript would print. YouTube's player nests deeply, so it gets a large stack.
    private static func javascript(_ code: String) -> String {
        let answer = Answer(), done = DispatchSemaphore(value: 0)
        let thread = Thread {
            let context = JSContext()!
            var printed: [String] = []
            var failure: String?
            context.exceptionHandler = { _, error in failure = error?.toString() ?? "unknown JavaScript error" }
            let log: @convention(block) (String) -> Void = { printed.append($0) }
            context.setObject(["log": log], forKeyedSubscript: "console" as NSString)
            context.evaluateScript(code)
            answer.text = failure.map { "\u{1}" + $0 } ?? printed.joined(separator: "\n")
            done.signal()
        }
        thread.stackSize = 64 << 20
        thread.start()
        done.wait()
        return answer.text
    }

    /// Written by one thread before the other reads it.
    private final class Answer: @unchecked Sendable { var text = "" }
}
