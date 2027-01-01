namespace Otium;

/// <summary>What YouTube answered about a video stays good for hours. So one he comes back to starts at once, and so does the next one, asked for ahead.</summary>
public sealed class Asked(Func<string, CancellationToken, Task<Stream>> ask, Func<DateTime>? clock = null)
{
    /// <summary>An address belongs to one connection and ends after six hours.</summary>
    private static readonly TimeSpan Good = TimeSpan.FromHours(3), Fresh = TimeSpan.FromMinutes(1);
    private const int Most = 30;

    private readonly Func<DateTime> clock = clock ?? (() => DateTime.UtcNow);
    private readonly Lock gate = new();
    private readonly List<(string Link, DateTime At, Stream Stream)> answers = [];
    private (string Link, Task<Stream?> Task, CancellationTokenSource Stop)? coming;
    private (string? Link, DateTime At) forgotten;

    private Stream? Kept(string link) { lock (gate) return answers.Find(one => one.Link == link && clock() - one.At < Good).Stream; }

    private Stream Keep(string link, Stream stream)
    {
        if (stream.IsLive) return stream;
        lock (gate)
        {
            answers.RemoveAll(one => one.Link == link);
            answers.Add((link, clock(), stream));
            if (answers.Count > Most) answers.RemoveAt(0);
        }
        return stream;
    }

    public async Task<Stream> Of(string link, CancellationToken stop)
    {
        if (Kept(link) is { } known) return known;
        if (coming is { } one && one.Link == link && await one.Task.WaitAsync(stop) is { } stream) return stream;
        return Keep(link, await ask(link, stop));
    }

    /// <summary>He will probably want this one next. What goes wrong is asked again, and said, when he gets there.</summary>
    public void Ahead(string link)
    {
        if (Kept(link) is not null || (coming is { } one && one.Link == link && !one.Task.IsCompleted)) return;
        coming?.Stop.Cancel();
        var stop = new CancellationTokenSource();
        coming = (link, Try(), stop);

        async Task<Stream?> Try()
        {
            try { return Keep(link, await ask(link, stop.Token)); }
            catch (Exception error) when (error is DownloadFailure or OperationCanceledException or IOException or System.Text.Json.JsonException) { return null; }
        }
    }

    /// <summary>An answer did not play. True when asking again can help: once, and not again within a minute.</summary>
    public bool Forget(string link)
    {
        lock (gate)
        {
            var isFirst = forgotten.Link != link || clock() - forgotten.At > Fresh;
            forgotten = (link, clock());
            return answers.RemoveAll(one => one.Link == link) > 0 && isFirst;
        }
    }
}
