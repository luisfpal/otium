using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Otium;

public sealed record Entry(string Link, string? Title, string? Channel, int? Seconds);

/// <summary>A playlist or channel with its videos.</summary>
public sealed record VideoList(string? Title, List<Entry> Entries);

/// <summary>A video as it can be watched now. Qualities are the heights he can choose from, the largest first; the spoken language comes first in Captions.</summary>
public sealed record Stream(string Address, string Title, string? Channel, int? Seconds, bool IsLive, List<int> Qualities, List<Caption> Captions, string? Maker = null);

/// <summary>The programs beside the app.</summary>
public sealed record Tools(string QuickJs, string Ffmpeg);

/// <summary>Runs yt-dlp. Knows nothing about the interface.</summary>
public sealed class Engine(Tools tools, Shared shared, EngineUpdate update)
{
    private string[] Fixed => ["--no-js-runtimes", "--js-runtimes", "quickjs:" + tools.QuickJs, "--ffmpeg-location", tools.Ffmpeg, "--encoding", "utf-8"];

    /// <summary>Downloads into a folder that may hold a partial file from before, and returns the finished file.</summary>
    public async Task<string> Download(string link, Format format, string staging, Action<OutputLine> onLine, CancellationToken stop)
    {
        Directory.CreateDirectory(staging);
        // The title names the file at the end. Until then its number does, because Windows refuses very long paths.
        var result = await Run([.. shared.Common, .. format.Args, "-o", "%(id)s.%(ext)s", "-P", staging, "--", link], line => { if (OutputLine.Parse(line) is { } parsed) onLine(parsed); }, stop);
        if (result.Status != 0) throw shared.Explain(result.Errors);
        return result.Output.Select(OutputLine.Parse).OfType<OutputLine.Finished>().LastOrDefault()?.Path ?? throw new DownloadFailure(shared.NothingSaved, false);
    }

    /// <summary>The videos of a playlist or channel, without downloading them.</summary>
    public async Task<VideoList> Entries(string list)
    {
        var result = await Run([.. shared.List, "--", list], null, default);
        return result.Status == 0 && ParseEntries(string.Join('\n', result.Output)) is { } found ? found : throw shared.Explain(result.Errors);
    }

    private Asked? asked;
    /// <summary>How a video can be watched now, without saving it.</summary>
    public Asked Asked { get => asked ??= new(Ask); set => asked = value; }

    private async Task<Stream> Ask(string link, CancellationToken stop)
    {
        var log = "";
        foreach (var way in shared.Stream)
        {
            var result = await Run([.. way, "--", link], null, stop);
            if (result.Status == 0 && ParseStream(string.Join('\n', result.Output)) is { } stream) return stream;
            log = result.Errors;
            // The slower way would hear the same, seconds later.
            if (shared.Explain(log) is { } why && (why.IsForPage || why.Message == "No connection.")) throw why;
        }
        throw shared.Explain(log);
    }

    public Task<bool> Update() => update.Run();

    private Task<Result> Run(string[] arguments, Action<string>? onLine, CancellationToken stop) => Run(update.Current().Tool, [.. Fixed, .. arguments], onLine, stop);

    public sealed record Result(int Status, List<string> Output, string Errors);

    public static async Task<Result> Run(string tool, string[] arguments, Action<string>? onLine, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(tool, arguments)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        using var ending = stop.Register(() => { try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { /* It ended by itself. */ } });
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var lines = new List<string>();
        while (await process.StandardOutput.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is { } line)
        {
            onLine?.Invoke(line);
            if (!line.StartsWith("OG|")) lines.Add(line);
        }
        var log = await errors.ConfigureAwait(false);
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        stop.ThrowIfCancellationRequested();
        return new(process.ExitCode, lines, log);
    }

    private sealed record Part(string? Url, [property: JsonPropertyName("manifest_url")] string? Manifest, string? Vcodec, string? Acodec, int? Height);
    private sealed record Track(string? Ext, string? Url, string? Name);
    private sealed record Video(string? Title, string? Channel, [property: JsonPropertyName("channel_url")] string? ChannelUrl, double? Duration, [property: JsonPropertyName("is_live")] bool? IsLive, Part[]? Formats, string? Language,
        Dictionary<string, Track[]>? Subtitles, [property: JsonPropertyName("automatic_captions")] Dictionary<string, Track[]>? Automatic);
    private sealed record Node(string? Url, string? Title, string? Channel, double? Duration, Node[]? Entries);

    /// <summary>The address that carries every quality at once, so the player follows the connection.</summary>
    /// <summary>Null when that is no answer of the engine's.</summary>
    private static T? Read<T>(string json) where T : class { try { return JsonSerializer.Deserialize<T>(json, Shared.Json); } catch (JsonException) { return null; } }

    public static Stream? ParseStream(string json)
    {
        if (Read<Video>(json) is not { } video) return null;
        var whole = (video.Formats ?? []).Where(part => part.Manifest?.Contains("hls") == true).ToList();
        var address = whole.FirstOrDefault()?.Manifest ?? (video.Formats ?? []).LastOrDefault(part => part.Vcodec != "none" && part.Acodec != "none")?.Url;
        if (address is null) return null;
        var pictures = whole.Count == 0 ? [] : video.Formats!.Where(part => part.Vcodec != "none");
        return new(address, video.Title ?? "YouTube", video.Channel, (int?)video.Duration, video.IsLive ?? false,
            [.. pictures.Select(part => part.Height).OfType<int>().Distinct().OrderDescending()], CaptionsOf(video), video.ChannelUrl);
    }

    /// <summary>What people wrote, and what YouTube heard in the language that is spoken. Its translations of that are left out.</summary>
    private static List<Caption> CaptionsOf(Video video)
    {
        static List<Caption> Read(IEnumerable<KeyValuePair<string, Track[]>> tracks, bool isAutomatic) => tracks
            .Select(track => (Code: track.Key, Form: track.Value.FirstOrDefault(form => form.Ext == "json3")))
            .Where(track => track.Form?.Url is not null)
            .Select(track => new Caption(track.Code.EndsWith("-orig") ? track.Code[..^5] : track.Code, track.Form!.Name, track.Form.Url!, isAutomatic)).ToList();
        var heard = Read((video.Automatic ?? []).Where(track => track.Key.EndsWith("-orig")), true);
        return Caption.Sort(Read((video.Subtitles ?? []).Where(track => track.Key != "live_chat"), false), heard, video.Language ?? (heard.Count == 1 ? heard[0].Language : null));
    }

    public static VideoList? ParseEntries(string json)
    {
        static IEnumerable<Entry> Flatten(Node node)
        {
            if (node.Entries is not null) return node.Entries.SelectMany(Flatten);
            return Links.Find(node.Url ?? "").FirstOrDefault() is { } link && !Links.IsList(link) ? [new Entry(link, node.Title, node.Channel, (int?)node.Duration)] : [];
        }
        if (Read<Node>(json) is not { } node) return null;
        return new(node.Title, [.. Flatten(node)]);
    }
}
