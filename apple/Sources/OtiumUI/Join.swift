import AVFoundation
import CLame

/// What a saved file says about itself.
public struct Tags: Sendable {
    public var title: String
    public var artist: String?
    public var link: String?
    public var cover: Data?

    public init(title: String, artist: String?, link: String?, cover: Data?) {
        self.title = title
        self.artist = artist
        self.link = link
        self.cover = cover
    }
}

public enum JoinFailure: Error { case noTrack, noEncoder }

/// The work ffmpeg does on the Mac, done with what an iPhone has.
public enum Join {
    /// Puts picture and sound into one file without changing either.
    /// Sample by sample, because Apple's own export believes the length YouTube's fragments declare, which is double.
    public static func copy(_ parts: [URL], to file: URL, as type: AVFileType, tags: Tags) async throws {
        try? FileManager.default.removeItem(at: file)
        let writer = try AVAssetWriter(outputURL: file, fileType: type)
        writer.metadata = metadata(tags)
        writer.shouldOptimizeForNetworkUse = true
        var lanes: [Lane] = []
        for kind in type == .m4a ? [AVMediaType.audio] : [.video, .audio] {
            for part in parts {
                let asset = AVURLAsset(url: part)
                guard let track = try await asset.loadTracks(withMediaType: kind).first else { continue }
                lanes.append(try await Lane(asset, track, writer))
                break
            }
        }
        guard !lanes.isEmpty else { throw JoinFailure.noTrack }
        // A picture with frames out of order starts a little late; everything else waits for it.
        let start = lanes.map(\.start).max()!
        guard writer.startWriting() else { throw writer.error ?? JoinFailure.noTrack }
        writer.startSession(atSourceTime: start)
        while lanes.contains(where: { !$0.isDone }) {
            try Task.checkCancellation()
            var moved = false
            for lane in lanes where !lane.isDone && lane.input.isReadyForMoreMediaData {
                try lane.step(start - lane.start)
                moved = true
            }
            if writer.status == .failed { throw writer.error ?? JoinFailure.noTrack }
            if !moved { try await Task.sleep(for: .milliseconds(3)) }
        }
        await writer.finishWriting()
        if writer.status != .completed { throw writer.error ?? JoinFailure.noTrack }
    }

    /// One track on its way from a part to the whole.
    private final class Lane {
        let input: AVAssetWriterInput
        let start: CMTime
        private(set) var isDone = false
        private let reader: AVAssetReader
        private let output: AVAssetReaderTrackOutput

        init(_ asset: AVURLAsset, _ track: AVAssetTrack, _ writer: AVAssetWriter) async throws {
            start = try await track.load(.segments).first { !$0.isEmpty }?.timeMapping.source.start ?? .zero
            input = AVAssetWriterInput(mediaType: track.mediaType, outputSettings: nil, sourceFormatHint: try await track.load(.formatDescriptions).first)
            input.transform = try await track.load(.preferredTransform)
            reader = try AVAssetReader(asset: asset)
            output = AVAssetReaderTrackOutput(track: track, outputSettings: nil)
            output.alwaysCopiesSampleData = false
            reader.add(output)
            writer.add(input)
            guard reader.startReading() else { throw reader.error ?? JoinFailure.noTrack }
        }

        func step(_ delay: CMTime) throws {
            guard let sample = output.copyNextSampleBuffer() else {
                if reader.status == .failed { throw reader.error ?? JoinFailure.noTrack }
                input.markAsFinished()
                isDone = true
                return
            }
            guard sample.numSamples > 0 else { return }
            let moved = delay == .zero ? sample : try CMSampleBuffer(copying: sample, withNewTiming: sample.sampleTimingInfos().map {
                CMSampleTimingInfo(duration: $0.duration, presentationTimeStamp: $0.presentationTimeStamp + delay, decodeTimeStamp: $0.decodeTimeStamp.isValid ? $0.decodeTimeStamp + delay : .invalid)
            })
            _ = input.append(moved)
        }
    }

    private static func metadata(_ tags: Tags) -> [AVMetadataItem] {
        func item(_ name: AVMetadataIdentifier, _ value: (any NSCopying & NSObjectProtocol)?, _ type: CFString? = nil) -> AVMetadataItem? {
            guard let value else { return nil }
            let item = AVMutableMetadataItem()
            item.identifier = name
            item.value = value
            item.extendedLanguageTag = "und"
            item.dataType = type as String?
            return item
        }
        return [
            item(.iTunesMetadataSongName, tags.title as NSString),
            item(.iTunesMetadataArtist, tags.artist as NSString?),
            item(.iTunesMetadataUserComment, tags.link as NSString?),
            item(.iTunesMetadataCoverArt, tags.cover as NSData?, kCMMetadataBaseDataType_JPEG),
        ].compactMap(\.self)
    }

    /// Turns the sound into an MP3 of the best variable quality.
    public static func mp3(_ part: URL, to file: URL, tags: Tags) async throws {
        let asset = AVURLAsset(url: part)
        guard let track = try await asset.loadTracks(withMediaType: .audio).first,
              let format = try await track.load(.formatDescriptions).first?.audioStreamBasicDescription else { throw JoinFailure.noTrack }
        let rate = format.mSampleRate > 48000 ? 48000 : format.mSampleRate
        let reader = try AVAssetReader(asset: asset)
        let output = AVAssetReaderTrackOutput(track: track, outputSettings: [
            AVFormatIDKey: kAudioFormatLinearPCM, AVLinearPCMIsFloatKey: true, AVLinearPCMBitDepthKey: 32,
            AVLinearPCMIsNonInterleaved: false, AVLinearPCMIsBigEndianKey: false, AVNumberOfChannelsKey: 2, AVSampleRateKey: rate,
        ])
        reader.add(output)
        guard let lame = lame_init() else { throw JoinFailure.noEncoder }
        defer { lame_close(lame) }
        lame_set_in_samplerate(lame, Int32(rate))
        lame_set_num_channels(lame, 2)
        lame_set_VBR(lame, 4)
        lame_set_VBR_quality(lame, 0)
        lame_set_quality(lame, 5)
        lame_set_bWriteVbrTag(lame, 1)
        guard lame_init_params(lame) >= 0, reader.startReading() else { throw reader.error ?? JoinFailure.noEncoder }

        let head = id3(tags)
        FileManager.default.createFile(atPath: file.path(percentEncoded: false), contents: head)
        let out = try FileHandle(forUpdating: file)
        defer { try? out.close() }
        try out.seekToEnd()
        var coded = [UInt8](repeating: 0, count: 1 << 18)
        while let sample = output.copyNextSampleBuffer() {
            try Task.checkCancellation()
            guard let block = sample.dataBuffer else { continue }
            let sound = try block.dataBytes().withUnsafeBytes { Array($0.bindMemory(to: Float.self)) }
            for start in stride(from: 0, to: sound.count, by: 65536) {
                let piece = sound[start..<min(start + 65536, sound.count)]
                let left = stride(from: piece.startIndex, to: piece.endIndex - 1, by: 2).map { piece[$0] }
                let right = stride(from: piece.startIndex + 1, to: piece.endIndex, by: 2).map { piece[$0] }
                let count = lame_encode_buffer_ieee_float(lame, left, right, Int32(left.count), &coded, Int32(coded.count))
                guard count >= 0 else { throw JoinFailure.noEncoder }
                try out.write(contentsOf: coded.prefix(Int(count)))
            }
        }
        if reader.status == .failed { throw reader.error ?? JoinFailure.noTrack }
        let rest = lame_encode_flush(lame, &coded, Int32(coded.count))
        try out.write(contentsOf: coded.prefix(Int(max(0, rest))))
        // The first frame says how long the song is.
        let length = Int(lame_get_lametag_frame(lame, &coded, UInt(coded.count)))
        if length > 0, length <= coded.count {
            try out.seek(toOffset: UInt64(head.count))
            try out.write(contentsOf: coded.prefix(length))
        }
    }

    /// The head of an MP3 with its title, artist and cover (ID3 version 2.3).
    static func id3(_ tags: Tags) -> Data {
        func big(_ size: Int) -> Data { withUnsafeBytes(of: UInt32(size).bigEndian) { Data($0) } }
        func frame(_ name: String, _ body: Data) -> Data { Data(name.utf8) + big(body.count) + Data([0, 0]) + body }
        func text(_ name: String, _ value: String?) -> Data {
            guard let value, let words = value.data(using: .utf16LittleEndian) else { return Data() }
            return frame(name, Data([1, 0xFF, 0xFE]) + words)
        }
        var frames = text("TIT2", tags.title) + text("TPE1", tags.artist)
        if let cover = tags.cover { frames += frame("APIC", Data([0]) + Data("image/jpeg".utf8) + Data([0, 3, 0]) + cover) }
        let size = frames.count
        return Data("ID3".utf8) + Data([3, 0, 0]) + Data([21, 14, 7, 0].map { UInt8((size >> $0) & 0x7F) }) + frames
    }
}
