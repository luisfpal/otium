using System.IO.Compression;
using System.Security.Cryptography;

namespace Otium;

/// <summary>Keeps yt-dlp current, because YouTube changes and an old engine stops working.</summary>
public sealed class EngineUpdate(string bundled, string bundledVersion, string folder)
{
    private static readonly string Asset = OperatingSystem.IsLinux() ? "yt-dlp_linux.zip" : "yt-dlp_win.zip", Program = OperatingSystem.IsLinux() ? "yt-dlp_linux" : "yt-dlp.exe";
    private const string Release = "https://github.com/yt-dlp/yt-dlp/releases/";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(5) };

    /// <summary>The newest engine on this computer. Versions are dates, so text order is time order.</summary>
    public (string Version, string Tool) Current()
    {
        var newest = Versions().Max(StringComparer.Ordinal);
        return newest is not null && string.CompareOrdinal(newest, bundledVersion) > 0 ? (newest, Path.Combine(folder, newest, Program)) : (bundledVersion, bundled);
    }

    private IEnumerable<string> Versions() => Directory.Exists(folder) ? Directory.GetDirectories(folder).Select(Path.GetFileName).OfType<string>().Where(name => char.IsAsciiDigit(name[0])) : [];

    /// <summary>Deletes engines older than the current one. Only safe while nothing is downloading.</summary>
    public void RemoveOld()
    {
        var keep = Current().Version;
        foreach (var name in Versions().Where(name => name != keep).ToList()) Directory.Delete(Path.Combine(folder, name), true);
    }

    /// <summary>Returns true when a newer engine was installed.</summary>
    public async Task<bool> Run()
    {
        using var asked = await Client.SendAsync(new(HttpMethod.Head, Release + "latest"));
        var latest = asked.EnsureSuccessStatusCode().RequestMessage!.RequestUri!.Segments[^1];
        if (!char.IsAsciiDigit(latest[0])) throw new InvalidDataException($"{Release}latest led to {latest}, which is not a version");
        if (string.CompareOrdinal(latest, Current().Version) <= 0) return false;

        var place = $"{Release}download/{latest}/";
        var archive = await Client.GetByteArrayAsync(place + Asset);
        var sums = await Client.GetStringAsync(place + "SHA2-256SUMS");
        if (Checksum(Asset, sums) != Convert.ToHexStringLower(SHA256.HashData(archive))) throw new InvalidDataException($"{Asset} {latest} has the wrong checksum");

        var fresh = Path.Combine(folder, "unpacking");
        if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
        await Task.Run(() => ZipFile.ExtractToDirectory(new MemoryStream(archive), fresh));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(Path.Combine(fresh, Program), (UnixFileMode)0b111_101_101);
        var starts = await Engine.Run(Path.Combine(fresh, Program), ["--version"], null, default);
        if (starts.Output.FirstOrDefault() != latest) throw new InvalidDataException($"yt-dlp {latest} does not start: {starts.Errors}");
        Directory.Move(fresh, Path.Combine(folder, latest));
        return true;
    }

    public static string? Checksum(string name, string sums) =>
        sums.Split('\n').Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).FirstOrDefault(parts => parts.Length == 2 && parts[1].Trim() == name)?[0];
}
