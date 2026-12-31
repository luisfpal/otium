using System.Globalization;
using System.Text.Json;

namespace Otium;

/// <summary>The app's words in his language, from <c>shared/words.json</c>. The English ones are the keys.</summary>
public static class Tongue
{
    private sealed record WordsFile(Dictionary<string, string> Names, Dictionary<string, Dictionary<string, string>> Words);
    private static WordsFile file = new([], []);

    /// <summary>What each language calls itself.</summary>
    public static IReadOnlyDictionary<string, string> Names => file.Names;
    /// <summary>The one he chose, or nothing to follow the computer.</summary>
    public static string? Chosen { get; private set; }
    public static string Language => Chosen ?? (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is var own && file.Names.ContainsKey(own) ? own : "en");
    /// <summary>For YouTube's page, which speaks it too.</summary>
    public static IReadOnlyDictionary<string, string> Words => file.Words.GetValueOrDefault(Language) ?? [];
    public static event Action? Changed;

    public static void Open(string folder) => file = JsonSerializer.Deserialize<WordsFile>(File.ReadAllText(Path.Combine(folder, "words.json")), Shared.Json)!;

    public static void Choose(string? language)
    {
        if (language == Chosen) return;
        Chosen = language;
        Changed?.Invoke();
    }

    /// <summary>This text in his language. Each {} takes one part, in order.</summary>
    public static string tr(string text, params object[] parts)
    {
        var said = (Words.GetValueOrDefault(text.ToLowerInvariant()) ?? text).Split("{}");
        return string.Concat(said.Select((piece, at) => at == 0 ? piece : (at <= parts.Length ? parts[at - 1] : "{}") + piece));
    }
}
