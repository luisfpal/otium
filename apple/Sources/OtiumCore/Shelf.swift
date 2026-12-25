import Foundation

/// Where files live: ordinary folders, so any other app finds them too.
public struct Shelf: Sendable {
    let movies: URL
    let music: URL

    public init(movies: URL, music: URL) {
        self.movies = movies
        self.music = music
    }

    #if os(macOS)
    public static var standard: Shelf {
        Shelf(movies: .moviesDirectory.appending(path: "Otium"), music: .musicDirectory.appending(path: "Otium"))
    }
    #else
    /// Seen in the Files app, under On My iPhone.
    public static var standard: Shelf {
        Shelf(movies: .documentsDirectory.appending(path: "Movies"), music: .documentsDirectory.appending(path: "Music"))
    }
    #endif

    public func folder(for kind: Format.Kind) -> URL { kind == .video ? movies : music }

    /// Moves a finished file in under its title, keeping any file that already has that name.
    public func add(_ file: URL, title: String, kind: Format.Kind) throws -> URL {
        let folder = folder(for: kind)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let target = free(title, file.pathExtension, in: folder)
        try FileManager.default.moveItem(at: file, to: target)
        return target
    }

    /// Gives a file the name of its new title. A file outside the app's folders keeps its name: it is not ours to change.
    public func rename(_ file: URL, to title: String) throws -> URL {
        let folder = file.deletingLastPathComponent().standardizedFileURL
        guard [movies, music].contains(where: { $0.standardizedFileURL.path() == folder.path() }) else { return file }
        let name = Names.file(for: title), old = file.deletingPathExtension().lastPathComponent
        guard name != old else { return file }
        // Only the capitals change: the disk sees one name, so there is nothing to collide with.
        let target = name.compare(old, options: .caseInsensitive) == .orderedSame
            ? folder.appending(path: "\(name).\(file.pathExtension)") : free(title, file.pathExtension, in: folder, except: old)
        guard target.lastPathComponent != file.lastPathComponent else { return file }
        try FileManager.default.moveItem(at: file, to: target)
        return target
    }

    /// Files someone put in the folders without the app.
    public func files() -> [(file: URL, kind: Format.Kind)] {
        [Format.Kind.video, .audio].flatMap { kind in
            let found = (try? FileManager.default.contentsOfDirectory(at: folder(for: kind), includingPropertiesForKeys: nil, options: .skipsHiddenFiles)) ?? []
            return found.compactMap { file in MediaTypes.kind(of: file).map { (file, $0) } }
        }
    }

    /// An iPhone moves an app's folder on every update, so a saved place is found again by its last part.
    public func locate(_ file: URL) -> URL {
        guard !FileManager.default.fileExists(atPath: file.path(percentEncoded: false)) else { return file }
        let parent = file.deletingLastPathComponent().lastPathComponent
        for folder in [movies, music] where folder.lastPathComponent == parent {
            let here = folder.appending(path: file.lastPathComponent)
            if FileManager.default.fileExists(atPath: here.path(percentEncoded: false)) { return here }
        }
        return file
    }

    private func free(_ title: String, _ ending: String, in folder: URL, except own: String? = nil) -> URL {
        let name = Names.free(Names.file(for: title)) {
            $0 != own && FileManager.default.fileExists(atPath: folder.appending(path: "\($0).\(ending)").path(percentEncoded: false))
        }
        return folder.appending(path: "\(name).\(ending)")
    }
}

public enum MediaTypes {
    private static let video: Set = ["mp4", "m4v", "mov", "mkv", "webm", "avi", "wmv", "flv", "mpg", "mpeg", "ts", "m2ts", "mts", "vob", "ogv", "3gp", "divx", "asf", "rm", "rmvb", "f4v"]
    private static let audio: Set = ["mp3", "m4a", "aac", "flac", "wav", "aiff", "aif", "ogg", "oga", "opus", "wma", "alac", "ape", "caf", "mka", "ac3", "dts", "amr", "mid", "midi", "m4b", "wv", "tta"]
    public static let all = video.union(audio)

    public static func kind(of file: URL) -> Format.Kind? {
        let ending = file.pathExtension.lowercased()
        return video.contains(ending) ? .video : audio.contains(ending) ? .audio : nil
    }
}
