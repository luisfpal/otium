using System.Globalization;

namespace Otium;

/// <summary>One line printed by the engine, in the shapes set in <c>shared/formats.json</c>.</summary>
public abstract record OutputLine
{
    public sealed record Info(string Title, string? Channel, int? Seconds) : OutputLine;
    public sealed record Step(string Stream, double Done, double? Total) : OutputLine;
    public sealed record Finished(string Path) : OutputLine;

    public static OutputLine? Parse(string line)
    {
        if (line.StartsWith("OGF|")) return new Finished(line[4..]);
        var parts = line.Split('|', 4);
        return parts[0] switch
        {
            "OGI" when parts.Length == 4 => new Info(parts[3], parts[2] == "NA" ? null : parts[2], (int?)Number(parts[1])),
            "OG" when parts.Length >= 3 && Number(parts[2]) is { } done => new Step(parts[1], done, parts.Length == 4 ? Number(parts[3]) : null),
            _ => null,
        };
    }

    private static double? Number(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
}

/// <summary>Turns the separate picture and sound downloads into one line that only moves forward.</summary>
public sealed class ProgressLine(Kind kind)
{
    private const double PictureShare = 0.92;
    private readonly HashSet<string> streams = [];
    private double fraction;

    public double Update(OutputLine.Step step)
    {
        streams.Add(step.Stream);
        if (step.Total is > 0)
        {
            var part = Math.Min(step.Done / step.Total.Value, 1);
            fraction = Math.Max(fraction, kind == Kind.Audio ? part : streams.Count == 1 ? part * PictureShare : PictureShare + part * (1 - PictureShare));
        }
        return fraction;
    }
}
