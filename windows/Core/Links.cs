using System.Text.RegularExpressions;

namespace Otium;

public static partial class Links
{
    [GeneratedRegex("""[\s<>"'()\[\],]+""")] private static partial Regex Breaks { get; }
    [GeneratedRegex(@"^(?:https?://)?([^/?#]+)/?([^?#]*)(?:\?([^#]*))?.*$", RegexOptions.IgnoreCase)] private static partial Regex Address { get; }
    [GeneratedRegex(@"\A[A-Za-z0-9_-]{11}\z")] private static partial Regex Id { get; }

    /// <summary>Every YouTube link in a text, cleaned, in order, once each.</summary>
    public static List<string> Find(string text) => Breaks.Split(text).Select(Clean).OfType<string>().Distinct().ToList();

    public static bool IsList(string link) => !link.Contains("/watch?");

    public static string? VideoId(string link) => IsList(link) ? null : link[(link.IndexOf("v=", StringComparison.Ordinal) + 2)..];

    private static string? Clean(string word)
    {
        var match = Address.Match(word.Trim('.', ';', ':', '!'));
        if (!match.Success) return null;
        var host = match.Groups[1].Value.ToLowerInvariant();
        var path = match.Groups[2].Value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? Query(string name) => match.Groups[3].Value.Split('&').Select(part => part.Split('=', 2)).LastOrDefault(part => part[0] == name && part.Length == 2)?[1];

        if (host == "youtu.be") return Watch(path.FirstOrDefault());
        if ((host != "youtube.com" && !host.EndsWith(".youtube.com")) || path.Length == 0) return null;
        return path[0] switch
        {
            "watch" => Watch(Query("v")),
            "shorts" or "live" or "embed" => Watch(path.ElementAtOrDefault(1)),
            "playlist" => Query("list") is { } list ? $"https://www.youtube.com/playlist?list={list}" : null,
            var first when first.StartsWith('@') || (first is "channel" or "c" or "user" && path.Length > 1) => "https://www.youtube.com/" + string.Join('/', path),
            _ => null,
        };
    }

    private static string? Watch(string? id) => id is not null && Id.IsMatch(id) ? $"https://www.youtube.com/watch?v={id}" : null;
}
