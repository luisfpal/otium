using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Otium;

/// <summary>A new version of the app, as the signed list beside every release describes it.</summary>
public sealed record Release(string Version, string News, Dictionary<string, Release.File> Files)
{
    public sealed record File(string Name, string Sha256);
    private sealed record Signed(byte[] List, byte[] Signature);

    /// <summary>Believes the list only when the key that the app was built with signed it.</summary>
    public static Release Read(string signed, byte[] key)
    {
        var envelope = JsonSerializer.Deserialize<Signed>(signed, Shared.Json)!;
        using var signer = ECDsa.Create();
        signer.ImportSubjectPublicKeyInfo(key, out _);
        if (!signer.VerifyData(envelope.List, envelope.Signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)) throw new InvalidDataException("The list of the new version has the wrong signature");
        return JsonSerializer.Deserialize<Release>(envelope.List, Shared.Json)!;
    }

    /// <summary>2.10 comes after 2.9.</summary>
    public bool IsNewerThan(string installed)
    {
        static int[] Numbers(string version) => [.. version.Split('.').Select(part => int.TryParse(part, out var number) ? number : 0), 0, 0, 0, 0];
        return Numbers(Version).Take(4).Zip(Numbers(installed)).Select(pair => pair.First.CompareTo(pair.Second)).FirstOrDefault(order => order != 0) > 0;
    }
}

/// <summary>Looks for a new version when the app starts and every six hours, fetches its setup file quietly and runs it when he leaves.</summary>
public sealed class AppUpdate(string shared, string installed, string folder)
{
    private sealed record Source(string Latest, string Files, byte[] Key);
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(20) };
    private readonly Source source = JsonSerializer.Deserialize<Source>(File.ReadAllText(Path.Combine(shared, "updates.json")), Shared.Json)!;

    /// <summary>2.2 and not 2.2.0, as everywhere else.</summary>
    public string Installed { get; } = installed.EndsWith(".0") && installed.Count(one => one == '.') == 2 ? installed[..^2] : installed;
    /// <summary>The newer version that is here and not in place yet.</summary>
    public string? Ready { get; private set; }
    /// <summary>Whether the installed one is the newest.</summary>
    public string Says { get; private set; } = Checking;
    private const string Checking = "Checking…";
    private bool isLooking;
    private DateTime lookedAt;

    /// <summary>The setup file of the version that waits.</summary>
    public string? Setup { get; private set; }
    public event Action? Changed;

    public async Task Start()
    {
        while (true)
        {
            await TryLook();
            await Task.Delay(TimeSpan.FromHours(6));
        }
    }

    /// <summary>Offline, or nothing published yet: the version in place stays, and the next look comes.</summary>
    public async Task TryLook()
    {
        if (isLooking) return;
        (isLooking, lookedAt) = (true, DateTime.UtcNow);
        Say(Checking);
        var says = "Could not check";
        try { await Look(); says = Ready is null ? "Up to date" : $"{Ready} is here"; }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or JsonException or CryptographicException or FormatException or UnauthorizedAccessException) { Trace.WriteLine(error); }
        isLooking = false;
        Say(says);
    }

    private void Say(string says) { Says = says; Changed?.Invoke(); }

    /// <summary>He may come back after days to an app that never closed.</summary>
    public void Came() { if (lookedAt != default && DateTime.UtcNow - lookedAt > TimeSpan.FromMinutes(30)) _ = TryLook(); }

    public async Task Look()
    {
        var release = Release.Read(await Client.GetStringAsync(source.Latest), source.Key);
        if (!release.IsNewerThan(installed) || !release.Files.TryGetValue("windows", out var file)) { Clean(); return; }
        var ready = Path.Combine(folder, $"Otium-Setup-{release.Version}.exe");
        if (!File.Exists(ready) || Sum(ready) != file.Sha256)
        {
            Say($"Getting {release.Version}…");
            Clean();
            Directory.CreateDirectory(folder);
            var coming = Path.Combine(folder, "coming");
            await using (var from = await Client.GetStreamAsync(source.Files.Replace("{version}", release.Version) + file.Name))
            await using (var to = File.Create(coming)) await from.CopyToAsync(to);
            if (Sum(coming) != file.Sha256) throw new InvalidDataException($"{file.Name} {release.Version} has the wrong checksum");
            File.Move(coming, ready);
        }
        (Setup, Ready) = (ready, release.Version);
    }

    private void Clean() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

    private static string Sum(string file)
    {
        using var data = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    /// <summary>Called as the app ends. The setup file waits until the app is gone, and opens the new one only if he asked for that.</summary>
    public void Finish(bool opens)
    {
        if (Setup is null) return;
        try { Process.Start(new ProcessStartInfo(Setup, opens ? "/S /OPEN" : "/S") { UseShellExecute = false }); }
        catch (System.ComponentModel.Win32Exception error) { Trace.WriteLine(error); }
    }
}
