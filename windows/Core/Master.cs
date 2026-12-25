using System.Text.RegularExpressions;

namespace Otium;

/// <summary>YouTube's list of streams, made fit for VLC. VLC reads only its first lines to know what it is, and those are taken up by dozens of languages.</summary>
public static partial class Master
{
    private sealed record Part(string Line, string Address, int Height, bool IsPlain, string? Group);

    /// <param name="tallest">The tallest picture to keep, or 0 for all.</param>
    public static string Fit(string master, int tallest)
    {
        var lines = master.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var parts = lines.Zip(lines.Skip(1)).Where(two => two.First.StartsWith("#EXT-X-STREAM-INF"))
            .Select(two => new Part(Subtitles.Replace(two.First, ""), two.Second, int.TryParse(Height.Match(two.First).Groups[1].Value, out var height) ? height : 0, two.First.Contains("avc1"), Group.Match(two.First).Groups[1].Value)).ToList();
        if (parts.Count == 0) return master;
        var fitting = parts.Where(part => tallest == 0 || part.Height <= tallest).ToList();
        if (fitting.Count == 0) fitting = [.. parts.Where(part => part.Height == parts.Min(one => one.Height))];
        // The form every computer has a chip for, where it exists. YouTube's taller pictures come only in the other.
        var chosen = fitting.GroupBy(part => part.Height).SelectMany(same => same.Any(part => part.IsPlain) ? same.Where(part => part.IsPlain) : same).OrderBy(part => part.Height).ToList();
        // One group of sounds, the better one, or every language would be offered twice.
        var group = chosen[^1].Group;
        var sounds = lines.Where(line => line.StartsWith("#EXT-X-MEDIA:") && line.Contains("TYPE=AUDIO") && line.Contains($"GROUP-ID=\"{group}\""))
            .OrderByDescending(IsOriginal).Select((line, at) => at == 0 ? line.Replace("DEFAULT=NO", "DEFAULT=YES") : line);
        return string.Join('\n', ["#EXTM3U", "#EXT-X-VERSION:6", "#EXT-X-INDEPENDENT-SEGMENTS", .. sounds, .. chosen.SelectMany(part => new[] { Group.Replace(part.Line, $"AUDIO=\"{group}\""), part.Address }), ""]);
    }

    /// <summary>The sizes that a list offers.</summary>
    public static List<(int Width, int Height)> Sizes(string master) => [.. Size.Matches(master).Select(one => (int.Parse(one.Groups[1].Value), int.Parse(one.Groups[2].Value))).Distinct()];

    /// <summary>VLC gives the room a decoder needs, which is a little more than the picture, such as 1090 lines for 1080. The real size is one of those that the file names.</summary>
    public static (int Width, int Height) RealSize((int Width, int Height) room, IEnumerable<(int Width, int Height)> named) => named
        .SelectMany(one => new[] { one, (Width: one.Height, Height: one.Width) }) // A video held upright is turned.
        .Where(one => one.Width > 0 && one.Height > 0 && room.Width - one.Width is >= 0 and < 100 && room.Height - one.Height is >= 0 and < 100)
        .OrderByDescending(one => one.Width * one.Height).FirstOrDefault(room);

    /// <summary>What was said in the video, and not a voice put over it.</summary>
    private static bool IsOriginal(string line) => line.Contains("original", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"RESOLUTION=\d+x(\d+)")] private static partial Regex Height { get; }
    [GeneratedRegex(@"RESOLUTION=(\d+)x(\d+)")] private static partial Regex Size { get; }
    [GeneratedRegex("(?<=[:,])AUDIO=\"([^\"]*)\"")] private static partial Regex Group { get; }
    [GeneratedRegex(",?SUBTITLES=\"[^\"]*\"")] private static partial Regex Subtitles { get; }
}
