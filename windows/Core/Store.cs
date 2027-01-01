using System.Diagnostics;
using System.Text.Json;

namespace Otium;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<Only>))]
public enum Only { All, Songs, Videos }

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<Order>))]
public enum Order { Newest, Title, Channel }

/// <summary>What he chose, kept between runs.</summary>
public sealed record Settings
{
    public Kind Kind { get; init; } = Kind.Video;
    public string Video { get; init; } = "video-1080";
    public string Audio { get; init; } = "audio-m4a";
    public DateTime EngineChecked { get; init; }
    public Repeat Repeat { get; init; }
    public bool IsShuffled { get; init; }
    public double Speed { get; init; } = 1;
    /// <summary>The same two for YouTube, apart from his own library. Until 2.10 there was one speed for both.</summary>
    public double? SpeedYouTube { get; init; }
    public Repeat RepeatYouTube { get; init; }
    /// <summary>Seconds that the two round buttons of the player jump.</summary>
    public int Back { get; init; } = 15;
    public int Ahead { get; init; } = 15;
    /// <summary>The list of channels is unfolded.</summary>
    public bool ShowsChannels { get; init; } = true;
    public int Volume { get; init; } = 100;
    /// <summary>The next video plays by itself.</summary>
    public bool GoesOn { get; init; } = true;
    /// <summary>Between two of them it asks whether he is there, when there was no sign of him for long.</summary>
    public bool Minds { get; init; } = true;
    /// <summary>The language he chose, or nothing to follow the computer.</summary>
    public string? Language { get; init; }
    /// <summary>What the library shows, and in which order.</summary>
    public Only Only { get; init; }
    public Order Order { get; init; }
    /// <summary>Height of the picture while watching, or 0 to follow the connection.</summary>
    public int Quality { get; init; }
    public bool ShowsCaptions { get; init; }
    public string? CaptionLanguage { get; init; }
}

/// <summary>Everything the app knows and does. Touched only on the thread that made it, which the interface owns.</summary>
public sealed class Store
{
    private const int AtOnce = 3;
    private readonly string folder;
    private readonly Shelf shelf;
    private readonly EngineUpdate engines;
    private readonly Kept<List<Item>> itemsFile;
    private readonly Kept<List<Playlist>> listsFile;
    private readonly Kept<Settings> settingsFile;
    private readonly Dictionary<string, CancellationTokenSource> jobs = [];
    private readonly Dictionary<string, double> progress = [];
    private readonly SynchronizationContext home;
    /// <summary>Playlists being chosen from; saving them makes the same playlists here.</summary>
    private List<(string Name, List<string> Items)> gathered = [];

    public Store(string folder, Shared shared, Engine engine, EngineUpdate engines, Shelf shelf)
    {
        home = SynchronizationContext.Current ?? throw new InvalidOperationException("The store needs a thread that runs one thing at a time");
        (this.folder, Shared, Engine, this.engines, this.shelf) = (folder, shared, engine, engines, shelf);
        itemsFile = new(Path.Combine(folder, "items.json"), () => []);
        listsFile = new(Path.Combine(folder, "playlists.json"), () => []);
        settingsFile = new(Path.Combine(folder, "settings.json"), () => new());
        Items = [.. itemsFile.Load().Where(item => item.State != State.Ready || item.IsPicked).Select(item => item.State == State.Saving ? item with { State = State.Waiting } : item)];
        Playlists = listsFile.Load();
        Settings = settingsFile.Load();
    }

    public Shared Shared { get; }
    public Engine Engine { get; }
    public List<Item> Items { get; private set; }
    public List<Playlist> Playlists { get; private set; }
    public Settings Settings { get; private set; }
    /// <summary>The playlists he asked for, in the save window until it closes: being read, or with what came of them.</summary>
    public IReadOnlyList<Reading> Readings { get; private set; } = [];

    /// <summary>The list, the playlists or the choices are different now.</summary>
    public event Action? Changed;
    /// <summary>A download moved on, from 0 to 1.</summary>
    public event Action<string, double>? Progressed;
    /// <summary>One sentence for him.</summary>
    public event Action<string>? Said;
    /// <summary>Takes back what the last sentence told, until <see cref="Settle"/>.</summary>
    public Action? Undo { get; private set; }
    private Action? settle;
    /// <summary>Reads a playlist where he is signed in, for those that only he can see.</summary>
    public Func<string, Task<VideoList?>> ReadSignedIn { get; set; } = _ => Task.FromResult<VideoList?>(null);

    /// <summary>Everything he has or that is on its way.</summary>
    public IEnumerable<Item> Library => Items.Where(item => item.State != State.Ready);
    /// <summary>Chosen and not saved yet.</summary>
    public IEnumerable<Item> Ready => Items.Where(item => item.State == State.Ready);
    /// <summary>What he ticked himself: the only videos with a tick in YouTube's pages.</summary>
    public IEnumerable<Item> Picked => Ready.Where(item => item.IsPicked);
    public int Unfinished => Items.Count(item => item.IsUnfinished);
    public Format Format => Shared.Format(Settings.Kind == Kind.Video ? Settings.Video : Settings.Audio);
    public Item? Item(string? id) => Items.FirstOrDefault(item => item.Id == id);
    public double ProgressOf(string id) => progress.GetValueOrDefault(id);

    /// <summary>Takes up what was not finished last time, and looks for a newer engine once a day.</summary>
    public async Task Start()
    {
        if (DateTime.UtcNow - Settings.EngineChecked > TimeSpan.FromDays(1) || Settings.EngineChecked > DateTime.UtcNow) await UpdateEngine();
        if (jobs.Count == 0) try { engines.RemoveOld(); } catch (IOException) { /* Still in use; next time. */ } catch (UnauthorizedAccessException) { }
        Fill();
    }

    // Choices

    public void Set(Settings settings)
    {
        Settings = settings;
        settingsFile.Save(settings);
        Changed?.Invoke();
    }

    /// <summary>For everything that waits.</summary>
    public void Choose(Format format)
    {
        Settings = format.Kind == Kind.Video ? Settings with { Kind = Kind.Video, Video = format.Id } : Settings with { Kind = Kind.Audio, Audio = format.Id };
        settingsFile.Save(Settings);
        Put([.. Items.Select(item => item.State == State.Ready ? item with { FormatId = format.Id, Kind = format.Kind } : item)]);
    }

    public void Choose(Kind kind) => Choose(Shared.Format(kind == Kind.Video ? Settings.Video : Settings.Audio));

    /// <summary>For one of them.</summary>
    public void Choose(Format format, string id) => Change(id, item => item with { FormatId = format.Id, Kind = format.Kind });

    // Adding

    /// <param name="isHis">He asked for these videos. The app also offers a link he has just copied, which is not a choice of his.</param>
    public async Task Add(string text, string? title = null, bool isHis = true)
    {
        var links = Links.Find(text);
        if (links.Count == 0) { Say(tr("That is not a YouTube video or playlist.")); return; }
        Insert([.. links.Where(link => !Links.IsList(link)).Select(link => New(link) with { IsPicked = isHis })]);
        await Task.WhenAll(links.Where(Links.IsList).Select(list => Read(list, title)));
    }

    private Item New(string link, string? title = null) => new() { Link = link, Title = title, FormatId = Format.Id, Kind = Format.Kind };

    public async Task Read(string list, string? title = null)
    {
        title ??= Readings.FirstOrDefault(one => one.Link == list)?.Title;
        if (Readings.Any(one => one.Link == list && one.IsRunning)) return;
        Readings = [.. Readings.Where(one => one.Link != list), new(list, title)];
        Changed?.Invoke();
        var ended = new Reading(list, title, Outcome.Failed, "This did not work.");
        // Closing the window meanwhile takes the reading away, and then nothing of it may stay chosen.
        Reading End(VideoList found) => Readings.Any(one => one.Link == list) ? Take(found, ended) : ended;
        try { ended = End(await Engine.Entries(list)); }
        catch (DownloadFailure failure)
        {
            ended = await ReadSignedIn(list) is { } found ? End(found) : ended with { Why = failure.Message };
        }
        finally
        {
            Readings = [.. Readings.Select(one => one.Link == list ? ended : one)];
            Changed?.Invoke();
        }
    }

    /// <summary>The window closed: only what he picked himself stays chosen.</summary>
    public void EndChoosing()
    {
        (Readings, gathered) = ([], []);
        var left = Ready.Where(item => !item.IsPicked).Select(item => item.Id).ToList();
        if (left.Count > 0) Remove(left); else Changed?.Invoke();
    }

    /// <summary>Only what he does not have yet waits to be saved, so a playlist that grew can be taken again.</summary>
    private Reading Take(VideoList list, Reading reading)
    {
        var fresh = new List<Item>();
        var ids = new List<string>();
        foreach (var entry in list.Entries)
        {
            var had = Items.Concat(fresh).FirstOrDefault(item => item.Link == entry.Link && (item.State == State.Ready || item.IsUnfinished || (item.State == State.Saved && item.Kind == Format.Kind)));
            if (had is null) fresh.Add(had = New(entry.Link, entry.Title) with { Channel = entry.Channel, Seconds = entry.Seconds });
            ids.Add(had.Id);
        }
        if (ids.Count == 0) return reading with { Why = "Nothing to save there." };
        Put([.. fresh, .. Items]);
        if ((list.Title ?? reading.Title) is { } name) gathered.Add((name, ids));
        if (fresh.Count > 0 || ids.Any(id => Item(id)!.State == State.Ready)) return reading with { Outcome = Outcome.Found, Why = null };
        KeepGathered();
        return reading with { Outcome = Outcome.Had, Why = null };
    }

    private void KeepGathered()
    {
        foreach (var (name, all) in gathered)
        {
            var ids = all.Where(id => Item(id) is not null).Distinct().ToList();
            if (ids.Count == 0) continue;
            if (Playlists.FirstOrDefault(list => list.Name == name) is { } same) Put(ids, same.Id); else AddPlaylist(name, ids);
        }
        gathered = [];
    }

    /// <summary>The button on a video in YouTube's page: in, or out again.</summary>
    public void Turn(string link, string? title)
    {
        if (Ready.FirstOrDefault(item => item.Link == link) is { } waiting) Remove([waiting.Id]); else Insert([New(link, title) with { IsPicked = true }]);
    }

    /// <summary>The same thing is not added twice, but one video can be saved both as picture and as sound.</summary>
    private void Insert(List<Item> added)
    {
        var fresh = added.Where(item => !Items.Any(old => (old.State == State.Ready || old.IsUnfinished) && old.Link == item.Link && old.FormatId == item.FormatId)).ToList();
        Put([.. fresh, .. Items]);
        foreach (var item in fresh.Where(item => item.Title is null)) _ = LearnTitle(item);
    }

    private sealed record Card(string Title, [property: System.Text.Json.Serialization.JsonPropertyName("author_name")] string? Channel);

    /// <summary>The name in a fraction of a second, from YouTube's public oEmbed address. Without it the row keeps its link until the download brings the title.</summary>
    private async Task LearnTitle(Item item)
    {
        try
        {
            var card = JsonSerializer.Deserialize<Card>(await Net.Client.GetStringAsync("https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString(item.Link!)), Shared.Json)!;
            Change(item.Id, now => now.IsRenamed ? now : now with { Title = card.Title, Channel = card.Channel });
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException) { }
    }

    // Downloading

    public void DownloadReady()
    {
        KeepGathered();
        Put([.. Items.Select(item => item.State == State.Ready ? item with { State = State.Waiting } : item)]);
        Fill();
    }

    public void Download(string id)
    {
        Change(id, item => item with { State = State.Waiting, Problem = null });
        IsOffline = false;
        Fill();
    }

    /// <summary>Saves one video now, in one format.</summary>
    public void Save(string link, string? title, string? channel, Format format)
    {
        if (Items.FirstOrDefault(item => item.Link == link && item.FormatId == format.Id && item.State != State.Ready) is { } same)
        {
            if (same.State == State.Failed) Download(same.Id); else Say(same.IsUnfinished ? tr("Already on its way.") : tr("You already have it."));
            return;
        }
        // It no longer waits among those he ticked.
        if (Ready.Where(item => item.Link == link).Select(item => item.Id).ToList() is { Count: > 0 } ticked) Remove(ticked);
        Put([new() { Link = link, Title = title, Channel = channel, FormatId = format.Id, Kind = format.Kind, State = State.Waiting }, .. Items]);
        Fill();
    }

    /// <summary>Leaves the list. The file stays.</summary>
    public void Remove(IReadOnlyCollection<string> ids)
    {
        foreach (var id in ids) if (jobs.TryGetValue(id, out var job)) job.Cancel();
        Playlists = [.. Playlists.Select(list => list with { Items = [.. list.Items.Except(ids)] })];
        listsFile.Save(Playlists);
        Put([.. Items.Where(item => !ids.Contains(item.Id))]);
        foreach (var id in ids)
        {
            if (File.Exists(WordsFile(id))) File.Delete(WordsFile(id));
            if (!jobs.ContainsKey(id)) Clear(id);
        }
    }

    public bool IsOurs(Item item) => item.File is { } file && shelf.IsOurs(file);

    /// <summary>Leaves the list, and he can take it back for a moment. Only when that is over do the files go through <paramref name="discard"/>, which puts them in the Recycle Bin.</summary>
    public void Discard(IReadOnlyCollection<string> ids, Action<string>? discard = null)
    {
        List<Item> were = Items, gone = [.. were.Where(item => ids.Contains(item.Id))];
        if (gone.Count == 0) return;
        var lists = Playlists;
        Remove(ids);
        var what = gone.Count == 1 ? tr(discard is null ? "“{}” is out of the library" : "“{}” is deleted", gone[0].Title ?? tr("That one"))
            : tr(discard is null ? "{} items are out of the library" : "{} items are deleted", gone.Count);
        Offer(what, () =>
        {
            var back = were.Select(old => Item(old.Id) ?? (!ids.Contains(old.Id) ? null : old.State == State.Saving ? old with { State = State.Waiting } : old)).OfType<Item>();
            var added = Items.Where(item => were.All(old => old.Id != item.Id));
            Playlists = [.. Playlists.Select(list =>
            {
                var had = lists.FirstOrDefault(old => old.Id == list.Id)?.Items ?? [];
                return list with { Items = [.. had.Where(id => list.Items.Contains(id) || ids.Contains(id)), .. list.Items.Except(had)] };
            })];
            listsFile.Save(Playlists);
            Put([.. added, .. back]);
            Fill();
        }, () => { foreach (var item in gone) if (discard is not null && item.File is { } file && File.Exists(file)) discard(file); });
    }

    public void Offer(string text, Action undo, Action? after = null)
    {
        Settle();
        settle = after;
        Undo = () => { (Undo, settle) = (null, null); undo(); };
        Said?.Invoke(text);
    }

    /// <summary>The offer to take something back is over.</summary>
    public void Settle()
    {
        var now = settle;
        (Undo, settle) = (null, null);
        now?.Invoke();
    }

    /// <summary>The connection is gone. What waits goes on by itself: it is tried again after a while, and ever less often.</summary>
    public bool IsOffline { get; private set; }
    private static readonly TimeSpan FirstPause = TimeSpan.FromSeconds(10), LastPause = TimeSpan.FromSeconds(120);
    private TimeSpan pause = FirstPause;

    private async Task WaitForConnection(string id)
    {
        var isFirst = !IsOffline;
        IsOffline = true;
        Change(id, now => now with { State = State.Waiting });
        if (!isFirst) return;
        await Task.Delay(pause);
        pause = pause * 2 < LastPause ? pause * 2 : LastPause;
        IsOffline = false;
        Fill();
    }

    private void Fill()
    {
        if (IsOffline) return;
        foreach (var item in Items.Where(item => item.State == State.Waiting && !jobs.ContainsKey(item.Id)).ToList())
        {
            if (jobs.Count >= AtOnce) return;
            var job = jobs[item.Id] = new();
            Change(item.Id, now => now with { State = State.Saving });
            _ = Run(item, job.Token);
        }
    }

    private async Task Run(Item item, CancellationToken stop)
    {
        try
        {
            var format = Shared.Format(item.FormatId);
            var steps = new ProgressLine(format.Kind);
            var finished = await Engine.Download(item.Link!, format, Path.Combine(Staging(item.Id), format.Id), line => home.Post(_ => Show(line, item.Id, steps), null), stop);
            // The last lines of the engine, with the title among them, are still on their way here.
            await Task.Yield();
            var title = Item(item.Id)?.Title ?? Path.GetFileNameWithoutExtension(finished);
            var file = await Task.Run(() => shelf.Add(finished, title, format.Kind), CancellationToken.None);
            Change(item.Id, now => now with { State = State.Saved, File = file });
            pause = FirstPause;
            if (Item(item.Id) is { } saved) { _ = FindAds(saved); _ = WordsOf(saved); }
        }
        catch (OperationCanceledException) { }
        catch (DownloadFailure failure) when (failure.Message == "No connection.") { _ = WaitForConnection(item.Id); }
        catch (DownloadFailure failure)
        {
            Change(item.Id, now => now with { State = State.Failed, Problem = failure.Message });
            if (failure.EngineMayBeOld) _ = RetryWithNewerEngine(item.Id);
        }
        // Whatever it was, he sees it on the item and can try again.
        catch (Exception failure)
        {
            Trace.WriteLine(failure);
            Change(item.Id, now => now with { State = State.Failed, Problem = failure.Message });
        }
        finally
        {
            jobs.Remove(item.Id);
            progress.Remove(item.Id);
            if (Item(item.Id) is not { State: State.Failed or State.Waiting }) Clear(item.Id);
            Fill();
        }
    }

    private void Show(OutputLine line, string id, ProgressLine steps)
    {
        if (line is OutputLine.Info info) Change(id, item => item with { Title = item.IsRenamed ? item.Title : info.Title, Channel = info.Channel ?? item.Channel, Seconds = info.Seconds ?? item.Seconds });
        if (line is not OutputLine.Step step || !jobs.ContainsKey(id)) return;
        progress[id] = steps.Update(step);
        Progressed?.Invoke(id, progress[id]);
    }

    /// <summary>YouTube changes and an old engine stops working.</summary>
    private async Task RetryWithNewerEngine(string id)
    {
        if (await UpdateEngine() && Item(id) is { State: State.Failed }) Download(id);
    }

    private async Task<bool> UpdateEngine()
    {
        try
        {
            var isNew = await Engine.Update();
            Set(Settings with { EngineChecked = DateTime.UtcNow });
            return isNew;
        }
        // Offline, or GitHub is down: the engine in place stays.
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }

    // Files

    /// <summary>Songs and videos already on the computer, played from where they are. Folders are searched.</summary>
    public async Task<List<Item>> AddFiles(IEnumerable<string> paths)
    {
        var files = await Task.Run(() => paths.SelectMany(path => Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Order() : (IEnumerable<string>)[path])
            .Where(file => Shelf.KindOf(file) is not null && File.Exists(file)).ToList());
        var found = files.Select(file => Items.FirstOrDefault(item => string.Equals(item.File, file, StringComparison.OrdinalIgnoreCase))
            ?? new Item { Kind = Shelf.KindOf(file)!.Value, Title = Path.GetFileNameWithoutExtension(file), State = State.Saved, File = file }).ToList();
        if (found.Count == 0) Say(tr("No song or video there."));
        Put([.. found.Where(item => Item(item.Id) is null), .. Items]);
        return found;
    }

    /// <summary>The ads inside a saved video as they are known today, or as they were when it was last online.</summary>
    public async Task<List<Ad>> FindAds(Item item)
    {
        if (item.Link is null || await Shared.Ads.Find(item.Link) is not { } found) return item.Ads ?? [];
        if (Item(item.Id) is { } now && !found.SequenceEqual(now.Ads ?? [])) Change(item.Id, old => old with { Ads = found });
        return found;
    }

    /// <summary>What is said in a saved video. Kept beside the list, so it is there without a connection too.</summary>
    public async Task<Words?> WordsOf(Item item)
    {
        if (item.Link is null || item.Kind != Kind.Video) return null;
        var file = WordsFile(item.Id);
        // One that was cut short as it was written is asked for again.
        Words? old = null;
        if (File.Exists(file))
            try
            {
                old = JsonSerializer.Deserialize<Words?>(await File.ReadAllTextAsync(file), Shared.Json);
                if (old is null or { IsReal: true } or { Caption.IsAutomatic: false }) return old;
            }
            catch (JsonException) { }
        Stream stream;
        try { stream = await Engine.Asked.Of(item.Link, default); } catch (DownloadFailure) { return old; }
        Words? words = null;
        if (stream.Captions.FirstOrDefault() is { } caption)
        {
            var cues = await caption.Cues();
            if (cues.Count == 0) return old;
            words = new(caption, cues, IsReal: true);
        }
        if (Item(item.Id) is null) return null;
        new Kept<Words?>(file, () => null).Save(words);
        return words;
    }

    private string WordsFile(string id) => Path.Combine(folder, "captions", id + ".json");

    public void Rename(string id, string title)
    {
        title = title.Trim();
        if (title.Length == 0 || Item(id) is not { } item) return;
        var file = item.File;
        try { if (file is not null) file = shelf.Rename(file, title); }
        catch (IOException) { /* It is playing. The list keeps the new name, the file its old one. */ }
        Change(id, now => now with { Title = title, IsRenamed = true, File = file });
    }

    public void Learned(int seconds, string id) { if (Item(id) is { } item && item.Seconds != seconds) Change(id, now => now with { Seconds = seconds }); }

    public void Keep(long position, string id) { if (Item(id) is { } item && item.Position != position) Change(id, now => now with { Position = position }); }

    // Playlists

    public IEnumerable<Item> ItemsOf(Playlist list) => list.Items.Select(Item).OfType<Item>();

    public Playlist AddPlaylist(string name, IEnumerable<string>? ids = null)
    {
        var clean = name.Trim() is { Length: > 0 } given ? given : tr("Playlist");
        var list = new Playlist { Name = Names.Free(clean, wanted => Playlists.Any(old => old.Name == wanted)), Items = [.. ids ?? []] };
        PutLists([.. Playlists, list]);
        return list;
    }

    public void Put(IEnumerable<string> ids, string into) => ChangeList(into, list => list with { Items = [.. list.Items.Concat(ids).Distinct()] });

    public void Take(IEnumerable<string> ids, string from) => ChangeList(from, list => list with { Items = [.. list.Items.Except(ids)] });

    public void Move(string id, string inList, int by) => ChangeList(inList, list =>
    {
        int at = list.Items.IndexOf(id), to = at + by;
        if (at < 0 || to < 0 || to >= list.Items.Count) return list;
        List<string> items = [.. list.Items];
        items.RemoveAt(at);
        items.Insert(to, id);
        return list with { Items = items };
    });

    public void RenamePlaylist(string id, string name)
    {
        if (name.Trim() is { Length: > 0 } clean) ChangeList(id, list => list with { Name = Names.Free(clean, wanted => Playlists.Any(old => old.Name == wanted && old.Id != id)) });
    }

    public void RemovePlaylist(string id)
    {
        if (Playlists.FirstOrDefault(list => list.Id == id) is not { } gone) return;
        var at = Playlists.IndexOf(gone);
        PutLists([.. Playlists.Where(list => list.Id != id)]);
        Offer(tr("“{}” is deleted. What was in it stays in your library.", gone.Name), () => PutLists([.. Playlists.Take(at), gone, .. Playlists.Skip(at)]));
    }

    private void ChangeList(string id, Func<Playlist, Playlist> edit) => PutLists([.. Playlists.Select(list => list.Id == id ? edit(list) : list)]);

    private void PutLists(List<Playlist> lists)
    {
        Playlists = lists;
        listsFile.Save(lists);
        Changed?.Invoke();
    }

    private string Staging(string id) => Path.Combine(folder, "partial", id);

    private void Clear(string id)
    {
        try { if (Directory.Exists(Staging(id))) Directory.Delete(Staging(id), true); }
        catch (IOException) { /* A stopped program still holds it for a moment. */ }
        catch (UnauthorizedAccessException) { }
    }

    private void Change(string id, Func<Item, Item> edit) => Put([.. Items.Select(item => item.Id == id ? edit(item) : item)]);

    private void Put(List<Item> items)
    {
        Items = items;
        itemsFile.Save(items);
        Changed?.Invoke();
    }

    public void Say(string text) { Settle(); Said?.Invoke(text); }
}
