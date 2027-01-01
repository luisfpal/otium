using System.Text.Json;
using System.Text.Json.Serialization;

namespace Otium;

[JsonConverter(typeof(JsonStringEnumConverter<Kind>))]
public enum Kind { Video, Audio }

public sealed record Format(string Id, Kind Kind, string Label, string Extension, string[] Args);

/// <param name="isForPage">YouTube refuses the app, and its own page still plays the video.</param>
public sealed class DownloadFailure(string message, bool engineMayBeOld, bool isForPage = false) : Exception(message)
{
    /// <summary>YouTube changed something the engine in place does not know yet.</summary>
    public bool EngineMayBeOld => engineMayBeOld;
    public bool IsForPage => isForPage;
}

/// <summary>The files in <c>shared/</c>, which every app reads.</summary>
public sealed class Shared
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record FormatsFile(string[] Common, string[] List, string[][] Stream, Format[] Formats);
    private sealed record Known(string[] Match, string Say, bool OnPage = false);
    private sealed record Failures(string NothingSaved, string Unknown, Known[] Known);
    private sealed record AdsFile(string[] Categories);

    private readonly FormatsFile file;
    private readonly Failures failures;

    public Shared(string folder)
    {
        T Read<T>(string name) => JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(folder, name)), Json)!;
        file = Read<FormatsFile>("formats.json");
        failures = Read<Failures>("failures.json");
        Stream = [.. file.Stream.Select(way => way.Select(word => word.Replace("{plugins}", Path.Combine(folder, "plugins"))).ToArray())];
        Ads = new Ads(Read<AdsFile>("ads.json").Categories);
        Page = File.ReadAllText(Path.Combine(folder, "youtube.js"));
    }

    public Ads Ads { get; }
    /// <summary>What runs inside YouTube's pages.</summary>
    public string Page { get; }
    public string[] Common => file.Common;
    public string[] List => file.List;
    /// <summary>Ways to ask for a video to watch now, the fastest first.</summary>
    public string[][] Stream { get; }
    public Format[] Formats => file.Formats;
    public string NothingSaved => failures.NothingSaved;

    public Format Format(string id) => Formats.FirstOrDefault(f => f.Id == id) ?? Formats[0];

    public DownloadFailure Explain(string log)
    {
        var hit = failures.Known.FirstOrDefault(known => known.Match.Any(word => log.Contains(word, StringComparison.OrdinalIgnoreCase)));
        return hit is null ? new(failures.Unknown, true) : new(hit.Say, false, hit.OnPage);
    }
}
