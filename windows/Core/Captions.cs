using System.Globalization;
using System.Text.Json;

namespace Otium;

/// <summary>One set of YouTube's captions. Automatic ones were heard by YouTube, not written by a person.</summary>
public sealed record Caption(string Language, string? Name, string Address, bool IsAutomatic)
{
    public string Id => $"youtube {Language}" + (IsAutomatic ? " automatic" : "");

    /// <summary>"en-US" and "en" are one language to a reader.</summary>
    public string Root => RootOf(Language);

    public string Label
    {
        get
        {
            string plain;
            try { plain = CultureInfo.GetCultureInfo(Language, predefinedOnly: true).DisplayName; }
            catch (CultureNotFoundException) { plain = Name ?? Language; }
            return IsAutomatic ? plain + ", automatic" : plain;
        }
    }

    /// <summary>The words and when they are said, or nothing without a connection.</summary>
    public async Task<List<Cue>> Cues()
    {
        try { return Cue.Read(await Net.Client.GetStringAsync(Address)); }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException) { return []; }
    }

    /// <summary>The language that is spoken first, a person's words before the automatic ones, the rest by name.
    /// YouTube dubs some videos into many languages and hears words in each dub: only those of the real voice count.</summary>
    public static List<Caption> Sort(IEnumerable<Caption> written, IEnumerable<Caption> heard, string? spoken)
    {
        var all = written.ToLookup(caption => spoken is not null && caption.Root == RootOf(spoken));
        var real = heard.Where(caption => spoken is not null && caption.Root == RootOf(spoken)).ToList();
        return [.. all[true].OrderBy(c => c.Language != spoken).ThenBy(c => c.Language, StringComparer.Ordinal), .. real.Count > 0 ? real : heard, .. all[false].OrderBy(c => c.Label)];
    }

    private static string RootOf(string language) => language.Split('-')[0];
}

/// <summary>One set of captions with everything that is said.</summary>
/// <param name="IsReal">Kept since the app tells the real voice from a dub. Older automatic ones can be in any language.</param>
public sealed record Words(Caption Caption, List<Cue> Cues, bool IsReal = false);

/// <summary>Times are milliseconds.</summary>
public sealed record Cue(long Start, long End, string Text)
{
    private sealed record Document(Event[]? Events);
    private sealed record Event(long? TStartMs, long? DDurationMs, Part[]? Segs);
    private sealed record Part(string? Utf8);

    /// <summary>YouTube's json3. Automatic captions overlap because its player rolls two lines; here each line ends when the next begins.</summary>
    public static List<Cue> Read(string json)
    {
        var lines = new List<Cue>();
        foreach (var said in JsonSerializer.Deserialize<Document>(json, Shared.Json)?.Events ?? [])
        {
            var text = string.Concat((said.Segs ?? []).Select(part => part.Utf8)).Replace("\u200B", "").Trim();
            if (text.Length > 0 && said.TStartMs is { } start) lines.Add(new(start, start + (said.DDurationMs ?? 3000), text));
        }
        lines = [.. lines.OrderBy(line => line.Start)];
        // Two people speaking at the same moment stay together.
        var next = long.MaxValue;
        for (var at = lines.Count - 1; at >= 0; at--)
        {
            if (at + 1 < lines.Count && lines[at + 1].Start > lines[at].Start) next = lines[at + 1].Start;
            lines[at] = lines[at] with { End = Math.Min(lines[at].End, next) };
        }
        return lines;
    }

    public static string? Said(IEnumerable<Cue> cues, long at)
    {
        var text = string.Join('\n', cues.Where(cue => at >= cue.Start && at < cue.End).Select(cue => cue.Text));
        return text.Length == 0 ? null : text;
    }
}
