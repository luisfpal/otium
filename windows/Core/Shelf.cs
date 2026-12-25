namespace Otium;

/// <summary>Where files live: ordinary folders, so any other program finds them too.</summary>
public sealed class Shelf(string videos, string music)
{
    private static readonly HashSet<string> Video = ["mp4", "m4v", "mov", "mkv", "webm", "avi", "wmv", "flv", "mpg", "mpeg", "ts", "m2ts", "mts", "vob", "ogv", "3gp", "divx", "asf", "rm", "rmvb", "f4v"];
    private static readonly HashSet<string> Audio = ["mp3", "m4a", "aac", "flac", "wav", "aiff", "aif", "ogg", "oga", "opus", "wma", "alac", "ape", "caf", "mka", "ac3", "dts", "amr", "mid", "midi", "m4b", "wv", "tta"];
    /// <summary>Names Windows keeps for old devices, with any ending.</summary>
    private static readonly HashSet<string> Reserved = new(["con", "prn", "aux", "nul", .. Enumerable.Range(0, 10).SelectMany(n => new[] { $"com{n}", $"lpt{n}" })], StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<string> Endings => Video.Concat(Audio);

    public static Kind? KindOf(string file)
    {
        var ending = Path.GetExtension(file).TrimStart('.').ToLowerInvariant();
        return Video.Contains(ending) ? Kind.Video : Audio.Contains(ending) ? Kind.Audio : null;
    }

    public string FolderFor(Kind kind) => kind == Kind.Video ? videos : music;

    /// <summary>Only these are the app's to rename or delete.</summary>
    public bool IsOurs(string file) => Path.GetDirectoryName(Path.GetFullPath(file)) is { } folder && new[] { videos, music }.Any(ours => Same(Path.GetFullPath(ours), folder));

    /// <summary>Moves a finished file in under its title, keeping any file that already has that name.</summary>
    public string Add(string file, string title, Kind kind)
    {
        Directory.CreateDirectory(FolderFor(kind));
        var target = Free(title, Path.GetExtension(file), FolderFor(kind), null);
        File.Move(file, target);
        return target;
    }

    /// <summary>Gives a file the name of its new title. A file outside the app's folders keeps its name.</summary>
    public string Rename(string file, string title)
    {
        if (!IsOurs(file) || !File.Exists(file)) return file;
        var target = Free(title, Path.GetExtension(file), Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file));
        if (target != file) File.Move(file, target);
        return target;
    }

    private static string Free(string title, string ending, string folder, string? own)
    {
        var name = Names.File(title);
        if (Reserved.Contains(name.Split('.')[0].Trim())) name = "_" + name;
        // The disk sees one name in capitals and small letters, so a file never collides with itself.
        return Path.Combine(folder, Names.Free(name, wanted => !(own is not null && Same(wanted, own)) && File.Exists(Path.Combine(folder, wanted + ending))) + ending);
    }

    private static bool Same(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
}
