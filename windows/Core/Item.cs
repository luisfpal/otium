using System.Text.Json;
using System.Text.Json.Serialization;

namespace Otium;

[JsonConverter(typeof(JsonStringEnumConverter<State>))]
public enum State { Ready, Waiting, Saving, Saved, Failed }

public sealed record Item
{
    public string Id { get; init; } = Guid.NewGuid().ToString();
    /// <summary>The YouTube address. A file he added himself has none.</summary>
    public string? Link { get; init; }
    /// <summary>Empty for a file he added himself.</summary>
    public string FormatId { get; init; } = "";
    public required Kind Kind { get; init; }
    public string? Title { get; init; }
    public string? Channel { get; init; }
    public int? Seconds { get; init; }
    public State State { get; init; }
    public string? File { get; init; }
    /// <summary>Why it was not saved.</summary>
    public string? Problem { get; init; }
    /// <summary>Where he left it, in milliseconds.</summary>
    public long Position { get; init; }
    /// <summary>He chose the title himself, so YouTube's never replaces it.</summary>
    public bool IsRenamed { get; init; }
    /// <summary>The ads inside it, kept so they are skipped without a connection too.</summary>
    public List<Ad>? Ads { get; init; }
    /// <summary>He chose this video himself. One that came with a whole playlist waits only while the save window is open.</summary>
    public bool IsPicked { get; init; }

    [JsonIgnore] public bool IsUnfinished => State is State.Waiting or State.Saving;
    [JsonIgnore] public string? Thumbnail => Link is not null && Links.VideoId(Link) is { } id ? $"https://i.ytimg.com/vi/{id}/mqdefault.jpg" : null;
}

public sealed record Playlist
{
    public string Id { get; init; } = Guid.NewGuid().ToString();
    public required string Name { get; init; }
    public List<string> Items { get; init; } = [];
}

/// <summary>Something kept in one JSON file, written beside the old one first, so it survives the app being killed at any moment.</summary>
public sealed class Kept<T>(string file, Func<T> empty)
{
    public T Load()
    {
        if (!File.Exists(file)) return empty();
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(file), Shared.Json) ?? empty(); }
        catch (JsonException)
        {
            // What cannot be read is put aside, never written over.
            File.Move(file, $"{file}.unreadable", true);
            return empty();
        }
    }

    public void Save(T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".new", JsonSerializer.Serialize(value, Shared.Json));
        File.Move(file + ".new", file, true);
    }
}

public enum Outcome { Running, Found, Had, Failed }

/// <summary>A playlist or channel being read for the save window.</summary>
public sealed record Reading(string Link, string? Title, Outcome Outcome = Outcome.Running, string? Why = null)
{
    public bool IsRunning => Outcome == Outcome.Running;
}
