namespace Otium;

/// <summary>Pictures for the list, kept on the disk after the first time.</summary>
public sealed class Covers(string folder, string ffmpeg)
{
    private readonly Dictionary<string, Task<string?>> asked = [];

    /// <summary>A picture file, or null when there is none.</summary>
    public Task<string?> Of(Item item)
    {
        var name = item.Link is not null ? Links.VideoId(item.Link) : item.Id;
        if (name is null) return Task.FromResult<string?>(null);
        if (asked.TryGetValue(name, out var known) && !(known.IsCompletedSuccessfully && known.Result is null && item.Link is not null)) return known;
        return asked[name] = Make(Path.Combine(folder, name + ".jpg"), item);
    }

    private async Task<string?> Make(string target, Item item)
    {
        if (File.Exists(target)) return target;
        Directory.CreateDirectory(folder);
        var draft = target + ".new.jpg";
        try
        {
            if (item.Thumbnail is { } address) await File.WriteAllBytesAsync(draft, await Net.Client.GetByteArrayAsync(address));
            // A moment into a film, because the first picture is often black. A song carries its cover as a still.
            else if (item.File is not { } file || !await Draw(["-ss", "3", "-i", file], draft) && !await Draw(["-i", file], draft)) return null;
            File.Move(draft, target, true);
            return target;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException) { return null; }
    }

    private async Task<bool> Draw(string[] from, string to)
    {
        var run = await Engine.Run(ffmpeg, ["-loglevel", "error", "-y", .. from, "-an", "-frames:v", "1", "-vf", "scale=480:-2", to], null, default);
        return run.Status == 0 && File.Exists(to);
    }
}
