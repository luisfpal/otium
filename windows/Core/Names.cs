using System.Globalization;
using System.Text;

namespace Otium;

public static class Names
{
    private const int Longest = 180;

    /// <summary>A file name for a title that every one of his devices accepts, without the extension.</summary>
    public static string File(string title)
    {
        var clean = new StringBuilder();
        foreach (var letter in title.Normalize(NormalizationForm.FormC))
        {
            if ("/\\:|".Contains(letter)) clean.Append('-');
            else if ("?*\"<>".Contains(letter)) continue;
            else clean.Append(letter < 32 || letter == 127 ? ' ' : letter);
        }
        var words = string.Join(' ', clean.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var name = new StringBuilder();
        var bytes = 0;
        // A letter as a person sees it, so a family of emoji is never cut in half.
        for (var all = StringInfo.GetTextElementEnumerator(words); all.MoveNext();)
        {
            bytes += Encoding.UTF8.GetByteCount(all.GetTextElement());
            if (bytes > Longest) break;
            name.Append(all.GetTextElement());
        }
        var file = name.ToString().Trim('.', ' ');
        return file.Length == 0 ? "Untitled" : file;
    }

    /// <summary>The name, or <c>name 2</c>, <c>name 3</c> when it is taken.</summary>
    public static string Free(string name, Func<string, bool> taken)
    {
        if (!taken(name)) return name;
        var number = 2;
        while (taken($"{name} {number}")) number++;
        return $"{name} {number}";
    }
}
