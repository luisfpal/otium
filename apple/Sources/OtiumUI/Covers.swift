import AVFoundation
import OtiumCore
import SwiftUI

/// Covers kept on the device, because the list has to look right without internet.
@MainActor @Observable public final class Covers {
    private let folder: URL
    @ObservationIgnored private var ready: [String: Device.Picture] = [:]
    @ObservationIgnored private var asked: [String: Task<Device.Picture?, Never>] = [:]

    init(folder: URL) { self.folder = folder }

    func cover(of item: Item) async -> Device.Picture? {
        await cover(link: item.link, file: item.file, name: item.link.flatMap(Links.videoID) ?? item.id.uuidString)
    }

    func cover(link: URL?, file: URL?, name: String) async -> Device.Picture? {
        let id = link.flatMap(Links.videoID)
        return await picture(name, from: id.map { id in ["maxresdefault", "mqdefault"].compactMap { URL(string: "https://i.ytimg.com/vi/\(id)/\($0).jpg") } } ?? [], file: file)
    }

    func picture(of channel: Channel) async -> Device.Picture? {
        await picture(channel.link.lastPathComponent, from: channel.picture.map { [$0] } ?? [], file: nil)
    }

    /// The first of these pictures that exists, or the one inside the file.
    private func picture(_ name: String, from addresses: [URL], file: URL?) async -> Device.Picture? {
        if let picture = ready[name] { return picture }
        if let task = asked[name] { return await task.value }
        let place = folder.appending(path: "\(name).jpg")
        let task = Task<Device.Picture?, Never> {
            if let data = await Self.find(place: place, addresses: addresses, file: file), let picture = Device.Picture(data: data) {
                ready[name] = picture
                return picture
            }
            return nil
        }
        asked[name] = task
        let picture = await task.value
        asked[name] = nil
        return picture
    }

    func forget(_ item: Item) { if item.link == nil { try? FileManager.default.removeItem(at: folder.appending(path: "\(item.id.uuidString).jpg")) } }

    private nonisolated static func find(place: URL, addresses: [URL], file: URL?) async -> Data? {
        if let data = try? Data(contentsOf: place) { return data }
        var data: Data?
        for address in addresses where data == nil {
            guard let (found, response) = try? await URLSession.shared.data(from: address) else { continue }
            if (response as? HTTPURLResponse)?.statusCode == 200 { data = found }
        }
        if data == nil, let file { data = await inside(file) }
        guard let data else { return nil }
        try? FileManager.default.createDirectory(at: place.deletingLastPathComponent(), withIntermediateDirectories: true)
        try? data.write(to: place, options: .atomic)
        return data
    }

    /// Who made it, when the file says so.
    nonisolated static func artist(of file: URL) async -> String? {
        guard let tags = try? await AVURLAsset(url: file).load(.commonMetadata),
              let artist = AVMetadataItem.metadataItems(from: tags, filteredByIdentifier: .commonIdentifierArtist).first else { return nil }
        return (try? await artist.load(.stringValue)).flatMap { $0.isEmpty ? nil : $0 }
    }

    /// The cover a file carries, or a picture from a little way into the video.
    private nonisolated static func inside(_ file: URL) async -> Data? {
        let asset = AVURLAsset(url: file)
        if let tags = try? await asset.load(.commonMetadata),
           let art = AVMetadataItem.metadataItems(from: tags, filteredByIdentifier: .commonIdentifierArtwork).first,
           let data = try? await art.load(.dataValue) { return data }
        guard let length = try? await asset.load(.duration), (try? await asset.loadTracks(withMediaType: .video).isEmpty) == false else { return MediaTypes.kind(of: file) == .video ? await VLCFile.picture(file) : nil }
        let maker = AVAssetImageGenerator(asset: asset)
        maker.appliesPreferredTrackTransform = true
        maker.maximumSize = CGSize(width: 1280, height: 1280)
        guard let image = try? await maker.image(at: CMTime(seconds: min(length.seconds * 0.1, 30), preferredTimescale: 600)).image else { return nil }
        let out = NSMutableData()
        guard let writer = CGImageDestinationCreateWithData(out, "public.jpeg" as CFString, 1, nil) else { return nil }
        CGImageDestinationAddImage(writer, image, nil)
        return CGImageDestinationFinalize(writer) ? out as Data : nil
    }
}

struct Cover: View {
    let covers: Covers
    let link: URL?
    let file: URL?
    let name: String
    let kind: Format.Kind
    @State private var picture: Device.Picture?

    init(_ item: Item, _ covers: Covers) {
        self.covers = covers
        link = item.link
        file = item.file
        name = item.link.flatMap(Links.videoID) ?? item.id.uuidString
        kind = item.kind
    }

    init(_ now: Now, _ covers: Covers) {
        self.covers = covers
        link = now.link
        file = now.file
        name = now.link.flatMap(Links.videoID) ?? now.id?.uuidString ?? "none"
        kind = now.kind
    }

    var body: some View {
        Rectangle().fill(Look.fill)
            .overlay {
                if let picture {
                    Image(picture).resizable().aspectRatio(contentMode: .fill)
                } else {
                    Image(systemName: kind == .video ? "film" : "music.note").foregroundStyle(.secondary)
                }
            }
            .clipped()
            .accessibilityHidden(true)
            .task(id: name + (file?.path() ?? "")) { picture = await covers.cover(link: link, file: file, name: name) }
    }
}
