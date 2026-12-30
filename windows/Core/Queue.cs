using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Otium;

[JsonConverter(typeof(JsonStringEnumConverter<Repeat>))]
public enum Repeat { Off, All, One }

/// <summary>What plays, and what plays next. Holds no player.</summary>
public sealed record Queue
{
    public string? Now { get; init; }
    public Repeat Repeat { get; init; }
    public bool IsShuffled { get; init; }
    [JsonInclude] private ImmutableList<string> Seen { get; init; } = [];
    [JsonInclude] public ImmutableList<string> Items { get; private init; } = [];

    public Queue Play(string id, IEnumerable<string> among) => (this with { Now = id, Seen = [.. among] }).Arranged();

    public Queue Shuffle(bool on) => (this with { IsShuffled = on }).Arranged();

    /// <summary>Items deleted from the list leave the queue; the rest keeps its order.</summary>
    public Queue Keep(Func<string, bool> exists) =>
        this with { Now = Now is { } now && exists(now) ? now : null, Seen = Seen.RemoveAll(id => !exists(id)), Items = Items.RemoveAll(id => !exists(id)) };

    public Queue Clear() => this with { Now = null, Seen = [], Items = [] };

    /// <summary>Puts these right after what plays now, wherever they were before.</summary>
    public Queue PlayNext(IEnumerable<string> ids)
    {
        var fresh = ids.Where(id => id != Now).ToList();
        ImmutableList<string> Put(ImmutableList<string> list)
        {
            var rest = list.RemoveAll(fresh.Contains);
            return rest.InsertRange(Now is null ? 0 : rest.IndexOf(Now) + 1, fresh);
        }
        return this with { Seen = Put(Seen), Items = Put(Items) };
    }

    /// <summary><paramref name="auto"/> is the end of an item. Repeating one ends only when he presses next.</summary>
    public string? Next(bool auto) => auto && Repeat == Repeat.One ? Now : Step(1);

    public string? Previous() => Step(-1);

    private Queue Arranged()
    {
        if (!IsShuffled || Now is null) return this with { Items = Seen };
        var others = Seen.Remove(Now).ToArray();
        Random.Shared.Shuffle(others);
        return this with { Items = [Now, .. others] };
    }

    private string? Step(int by)
    {
        // A video watched from YouTube is in no list; what he put after it still follows.
        if (Now is null) return by > 0 ? Items.FirstOrDefault() : null;
        var at = Items.IndexOf(Now);
        if (at < 0) return null;
        var to = at + by;
        if (to >= 0 && to < Items.Count) return Items[to];
        return Repeat == Repeat.Off ? null : by > 0 ? Items[0] : Items[^1];
    }
}
