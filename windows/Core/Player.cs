namespace Otium;

/// <summary>What is playing, whether from the list or straight from YouTube.</summary>
public sealed record Now(string? Id, string? Link, string? File, string Title, string? Channel, Kind Kind, string? Maker = null)
{
    /// <summary>The video of YouTube's he is watching. What he saved is his own, and nothing of YouTube's belongs beside it.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? Watched => Id is null ? Link : null;
}

/// <summary>What was on when the app closed, so it is there again when he comes back.</summary>
public sealed record Last(Now? Now, Queue Queue, double Time, double Length, List<Film>? Films = null, int At = 0);

/// <summary>A video of YouTube's in the row that plays.</summary>
public sealed record Film(string Link, string Title);

public enum ChoiceKind { Sound, Words }

/// <summary>A language of the sound, or a set of subtitles, that the video carries.</summary>
public sealed record Choice(ChoiceKind Kind, string Id, string Name, bool IsOn);

public abstract record Report
{
    public sealed record Time(double Seconds) : Report;
    public sealed record Length(double Seconds) : Report;
    public sealed record Playing(bool On) : Report;
    public sealed record Waiting(bool On) : Report;
    public sealed record Picture(int Height) : Report;
    public sealed record Choices : Report;
    public sealed record Ended : Report;
    public sealed record Refused : Report;
}

/// <summary>What turns a file or an address into picture and sound. Reports arrive on the thread of the interface.</summary>
public interface IBackend
{
    event Action<Report>? Reported;
    /// <param name="quality">The tallest picture to fetch, or 0 to follow the connection.</param>
    void Open(string address, double at, double speed, int quality);
    void Close();
    void Play();
    void Pause();
    void Seek(double seconds);
    void SetSpeed(double speed);
    void SetVolume(double volume);
    IReadOnlyList<Choice> Choices();
    void Choose(string? id, ChoiceKind kind);
    void AddSubtitles(string file);
}

/// <summary>When to stop by itself: at a time, or at the end of this one when there is none.</summary>
public sealed record Sleep(DateTime? At);

/// <summary>Lives as long as the app; touched only on the thread of the interface.</summary>
public sealed class Player
{
    /// <summary>Longer than this is no song: it goes on where he left it even when it only comes next.</summary>
    private const double Long = 600;
    private const double Edge = 5;
    /// <summary>So long without a sign of him, and it asks. Twice as long for what he saved.</summary>
    private const double Patience = 7200;
    public const double Slowest = 0.25, Fastest = 3, FarthestSleep = 120;

    private readonly IBackend backend;
    private readonly Kept<Dictionary<string, double>> placesFile;
    private readonly Dictionary<string, double> places;
    private readonly Kept<Last> lastFile;
    private readonly Func<DateTime> clock;
    private CancellationTokenSource asking = new();
    private DateTime kept;
    private string? address;
    private List<Ad> ads = [];
    private List<Caption> captions = [];
    private Words? words;

    public Player(Store store, IBackend backend, string placesPath, Func<DateTime>? clock = null)
    {
        (Store, this.backend, this.clock) = (store, backend, clock ?? (() => DateTime.UtcNow));
        placesFile = new(placesPath, () => []);
        places = placesFile.Load();
        Queue = new Queue().Shuffle(store.Settings.IsShuffled);
        touched = this.clock();
        Quiet = () => (this.clock() - touched).TotalSeconds;
        backend.Reported += Heard;
        store.Changed += FollowTheList;
        backend.SetVolume(Volume);
        lastFile = new(Path.Combine(Path.GetDirectoryName(placesPath)!, "last.json"), () => new(null, new(), 0, 0));
        if (store.Settings.SpeedYouTube is null) store.Set(store.Settings with { SpeedYouTube = store.Settings.Speed });
        BringBack(lastFile.Load());
        TakeRepeat();
    }

    private void BringBack(Last last)
    {
        if (last.Now is not { } now || (now.Id is { } id && Store.Item(id)?.File is null)) return;
        (Now, Time, Length, Films, At) = (now, last.Time, last.Length, last.Films ?? [], last.At);
        Queue = last.Queue.Keep(one => Store.Item(one) is not null);
    }

    /// <summary>Anything but the time.</summary>
    public event Action? Changed;
    public event Action? TimeChanged;

    public Store Store { get; }
    public Now? Now { get; private set; }
    public bool IsPlaying { get; private set; }
    public bool IsWaiting { get; private set; }
    public bool IsLive { get; private set; }
    public double Time { get; private set; }
    public double Length { get; private set; }
    public string? Failure { get; private set; }
    public Queue Queue { get; private set; }
    public Sleep? Sleep { get; private set; }
    public IReadOnlyList<Choice> Choices { get; private set; } = [];
    public IReadOnlyList<int> Qualities { get; private set; } = [];
    /// <summary>Height of the picture on the screen now.</summary>
    public int Height { get; private set; }
    /// <summary>How he likes it: apart for his own library and for YouTube, where a video that repeats is not what he wants after a song that does.</summary>
    private bool IsYouTube => Films.Count > 0;
    public double Speed => IsYouTube ? Store.Settings.SpeedYouTube ?? 1 : Store.Settings.Speed;
    private void TakeRepeat() => Queue = Queue with { Repeat = IsYouTube ? Store.Settings.RepeatYouTube : Store.Settings.Repeat };
    public int Quality => Store.Settings.Quality;
    public double Volume => Store.Settings.Volume;
    /// <summary>The words being said now.</summary>
    public string? Said => words is null ? null : Cue.Said(words.Cues, (long)(Time * 1000));

    private bool isOpen;
    /// <summary>The player fills the window, rather than waiting in its bar.</summary>
    public bool IsOpen { get => isOpen; set { if (isOpen != value) { isOpen = value; Changed?.Invoke(); } } }

    // What follows a video of YouTube's

    /// <summary>The videos that stood below the one he picked, that one first.</summary>
    public List<Film> Films { get; private set; } = [];
    /// <summary>Which of them this is.</summary>
    public int At { get; private set; }
    /// <summary>What YouTube would play after a video.</summary>
    public Func<string, string?> Suggest { get; set; } = _ => null;
    private Film? NextFilm => At + 1 < Films.Count ? Films[At + 1]
        : Films.Count > 0 && Now?.Link is { } link && Suggest(link) is { } next && Films.All(one => one.Link != next) ? new(next, "") : null;

    /// <summary>It waits for a word from him.</summary>
    public bool Asks { get; private set; }
    private Action onward = () => { };
    private DateTime touched;
    /// <summary>Seconds since there was a sign of him.</summary>
    public Func<double> Quiet { get; set; }
    private void Touch() => touched = clock();

    /// <summary>Plays one of the row. What he did not pick himself does not open the player.</summary>
    public Task See(int at, bool opens = false)
    {
        At = at;
        return View(Films[at], opens);
    }

    // Starting something

    /// <summary>Plays one item; the rest of what he is looking at follows it.</summary>
    public void Play(Item item, IEnumerable<Item> among)
    {
        Touch();
        (Films, At) = ([], 0);
        Queue = Queue.Play(item.Id, among.Where(one => one.File is not null).Select(one => one.Id));
        Start(Store.Item(item.Id) ?? item); // As it is now: his place may be newer than what was on the screen.
    }

    public void PlayAll(IEnumerable<Item> items, bool shuffled = false)
    {
        var playable = items.Where(item => item.File is not null).ToList();
        if (playable.Count == 0) return;
        Shuffle(shuffled);
        Play(shuffled ? playable[Random.Shared.Next(playable.Count)] : playable[0], playable);
    }

    /// <summary>These follow what plays now. With nothing playing they start.</summary>
    public void PlayNext(IEnumerable<Item> items)
    {
        var playable = items.Where(item => item.File is not null).ToList();
        if (playable.Count == 0) return;
        if (Now is null) { PlayAll(playable); return; }
        Queue = Queue.PlayNext(playable.Select(item => item.Id));
        KeepPlace();
        Changed?.Invoke();
        Store.Say(playable.Count == 1 ? tr("Plays next") : tr("{} play next", playable.Count));
    }

    public void PlayQueued(string id, bool fromStart = false, bool opens = true)
    {
        if (Store.Item(id) is not { } item) return;
        Queue = Queue with { Now = id };
        Start(item, fromStart, opens);
    }

    /// <summary>What he picks or goes back to goes on where he left it. A song that only comes next in the row starts at its start.</summary>
    private void Start(Item item, bool fromStart = false, bool opens = true)
    {
        if (item.File is null || !File.Exists(item.File)) { Store.Say(tr("“{}” is no longer where it was.", item.Title ?? tr("That file"))); return; }
        var ask = Begin(new(item.Id, item.Link, item.File, item.Title ?? Path.GetFileName(item.File), item.Channel, item.Kind));
        Length = item.Seconds ?? 0;
        ads = item.Ads ?? [];
        if (item.Kind == Kind.Video && opens) isOpen = true;
        _ = LearnAds(Store.FindAds(item), ask);
        _ = LearnWords(item, ask);
        Open(item.File, fromStart && Length is > 0 and <= Long ? 0 : item.Position / 1000.0);
    }

    private async Task LearnAds(Task<List<Ad>> search, CancellationToken ask)
    {
        var found = await search;
        if (!ask.IsCancellationRequested) ads = found;
    }

    private async Task LearnWords(Item item, CancellationToken ask)
    {
        if (await Store.WordsOf(item) is not { } found || ask.IsCancellationRequested) return;
        captions = [found.Caption];
        if (Store.Settings.ShowsCaptions) words = found;
        LearnChoices();
    }

    /// <summary>Watches a YouTube video without saving it. The saved file is used when there is one.</summary>
    /// <param name="after">The videos that stood below it, which follow it.</param>
    public Task Watch(string link, string? title, IEnumerable<Film>? after = null)
    {
        Touch();
        (Films, At) = ([new(link, title ?? ""), .. after ?? []], 0);
        return View(Films[0], opens: true);
    }

    private async Task View(Film film, bool opens)
    {
        var link = film.Link;
        if (opens) isOpen = true;
        if (Store.Items.FirstOrDefault(item => item.Link == link && item.Kind == Kind.Video && item.File is not null) is { } saved)
        {
            Queue = Queue.Play(saved.Id, [saved.Id]);
            Start(saved, opens: opens);
            return;
        }
        if (link == Now?.Link && Now.Id is null && Failure is null && IsLoaded && !Asks) { Changed?.Invoke(); return; }
        Queue = Queue.Clear();
        var ask = Begin(new(null, link, null, film.Title, null, Kind.Video));
        IsWaiting = true;
        // His place from the start, so it is not lost when YouTube refuses or there is no connection.
        Time = places.GetValueOrDefault(Links.VideoId(link) ?? "");
        Changed?.Invoke();
        _ = LearnStreamAds(link, ask);
        try
        {
            var stream = await Store.Engine.Asked.Of(link, ask);
            if (ask.IsCancellationRequested) return;
            Now = Now! with { Title = Now.Title.Length == 0 ? stream.Title : Now.Title, Channel = stream.Channel, Maker = stream.Maker };
            (IsLive, Length, Qualities, captions) = (stream.IsLive, stream.Seconds ?? 0, stream.Qualities, stream.Captions);
            Open(stream.Address, stream.IsLive ? 0 : Time);
            _ = LookAhead(ask);
            if (Store.Settings.ShowsCaptions) await Show(captions.FirstOrDefault(one => one.Language == Store.Settings.CaptionLanguage) ?? captions.FirstOrDefault(), ask);
            LearnChoices();
        }
        catch (OperationCanceledException) { }
        catch (DownloadFailure failure) when (!ask.IsCancellationRequested) { if (failure.IsForPage && isOpen) WatchOnYouTube(); else StopWaiting(failure.Message); }
        catch (DownloadFailure) { }
    }

    /// <summary>Asks for the next video while this one plays, so that it starts at once.</summary>
    private async Task LookAhead(CancellationToken ask)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(10), ask); } catch (OperationCanceledException) { return; }
        if (Store.Settings.GoesOn && NextFilm?.Link is { } next && !Store.Items.Any(item => item.Link == next && item.File is not null)) Store.Engine.Asked.Ahead(next);
    }

    private async Task LearnStreamAds(string link, CancellationToken ask)
    {
        if (await Store.Shared.Ads.Find(link) is { } found && !ask.IsCancellationRequested) ads = found;
    }

    private CancellationToken Begin(Now now)
    {
        KeepPlace();
        asking.Cancel();
        asking = new();
        backend.Close();
        TakeRepeat();
        Asks = false;
        (Now, Time, Length, IsLive, Failure, IsPlaying, Height, address, words) = (now, 0, 0, false, null, false, 0, null, null);
        (Choices, Qualities, captions, ads) = ([], [], [], []);
        return asking.Token;
    }

    /// <summary>Not so for what was on when the app closed, until he plays it.</summary>
    private bool IsLoaded => address is not null || IsWaiting || Failure is not null;

    /// <summary>Shows the player. What was left from last time goes on at once.</summary>
    public void Show()
    {
        IsOpen = true;
        if (!IsLoaded) Play();
    }

    private void Open(string where, double at)
    {
        (address, Time, IsWaiting) = (where, at, true);
        stopped = default;
        backend.Open(where, at, Speed, Quality);
        backend.SetVolume(Volume);
        Changed?.Invoke();
        TimeChanged?.Invoke();
    }

    // What the engine says

    private void Heard(Report report)
    {
        if (Now is null || !IsLoaded) return;
        switch (report)
        {
            case Report.Time { Seconds: var seconds }:
                var last = Time;
                Time = seconds;
                if (!IsLive && ads.Landing(last, seconds, Length) is { } after) { Seek(after); Store.Say(tr("Ad skipped")); }
                if (clock() - kept > TimeSpan.FromSeconds(5)) KeepPlace();
                TimeChanged?.Invoke();
                if (Sleep?.At is { } end) FadeTowards(end);
                return;
            case Report.Length { Seconds: > 0 and var seconds }:
                Length = seconds;
                if (Now.Id is { } id) Store.Learned((int)seconds, id);
                break;
            case Report.Playing { On: var on }: IsPlaying = on; if (on) { Failure = null; LearnChoices(); } break;
            case Report.Waiting { On: var on }: IsWaiting = on; break;
            case Report.Picture { Height: var height }: Height = height; break;
            case Report.Choices: LearnChoices(); break;
            case Report.Ended: Finished(); break;
            // The answer was from before, perhaps from another connection.
            case Report.Refused when Now is { File: null, Link: { } link } && Store.Engine.Asked.Forget(link):
                var was = new Film(link, Now.Title);
                KeepPlace();
                Now = null;
                _ = View(was, isOpen);
                return;
            case Report.Refused: StopWaiting(Now.Id is null ? "This video does not play now." : "This file does not play."); break;
        }
        Changed?.Invoke();
    }

    private void StopWaiting(string text)
    {
        (Failure, IsWaiting, IsPlaying) = (text, false, false);
        Changed?.Invoke();
    }

    private DateTime stopped;

    private void Finished()
    {
        Time = 0;
        KeepPlace();
        // The end can be reported just after he, or the sleep timer, stopped it.
        if (clock() - stopped < TimeSpan.FromSeconds(1)) { Rest(); return; }
        if (Sleep is { At: null }) { Sleep = null; Rest(); return; }
        if (Queue.Repeat == Repeat.One || (Films.Count == 0 && Queue.Items.All(id => id == Queue.Now) && Queue.Repeat == Repeat.All)) { backend.Seek(0); backend.Play(); return; }
        if (Follower(auto: true) is not { } next) { Rest(); return; }
        if (!Store.Settings.Minds || Quiet() < Patience * (Now?.Watched is null ? 2 : 1)) { next(); return; }
        Rest();
        (onward, Asks) = (next, true);
        Changed?.Invoke();
    }

    /// <summary>What comes after this: his own row first, then the videos below the one he picked, then what YouTube would play.</summary>
    private Action? Follower(bool auto)
    {
        if (Queue.Next(auto) is { } id && (Films.Count == 0 || id != Queue.Now)) return () => PlayQueued(id, fromStart: true, opens: !auto);
        if ((auto && !Store.Settings.GoesOn) || NextFilm is not { } film) return null;
        return () =>
        {
            if (At + 1 >= Films.Count) Films.Add(film);
            _ = See(At + 1);
        };
    }

    /// <summary>At the end: quiet, at the start, ready to play again.</summary>
    private void Rest()
    {
        backend.Pause();
        backend.Seek(0);
        IsPlaying = IsWaiting = false;
    }

    // Buttons

    public void Toggle() { if (IsPlaying) Pause(); else Play(); }

    public void Play()
    {
        Touch();
        if (Asks) { Asks = false; onward(); return; }
        if (!IsLoaded && Now is { } was)
        {
            KeepPlace();
            if (was.Id is { } id) { if (Store.Item(id) is { } item) Start(item); else Stop(); return; }
            if (was.Link is { } left) { _ = View(new(left, was.Title), opens: true); return; }
        }
        if (Failure is not null && Now is { Id: null, Link: { } link, Title: var title }) { _ = View(new(link, title), opens: true); return; }
        if (Now is null) return;
        if (Length > Long && Time > 3) Seek(Time - 2);
        stopped = default;
        backend.Play();
    }

    public void Pause()
    {
        Touch();
        stopped = clock();
        backend.Pause();
        KeepPlace();
    }

    public void Seek(double seconds)
    {
        if (Now is null) return;
        Time = Math.Clamp(seconds, 0, Length > 0 ? Length : double.MaxValue);
        if (IsLoaded) backend.Seek(Time);
        TimeChanged?.Invoke();
    }

    /// <summary>What the two round buttons can jump, in seconds.</summary>
    public static readonly int[] Jumps = [5, 10, 15, 30, 45, 60];
    public void SkipBack() => Seek(Time - Store.Settings.Back);
    public void SkipAhead() => Seek(Time + Store.Settings.Ahead);

    /// <summary>With one song on repeat, Next would only start it again.</summary>
    public bool HasNext => (Queue.Next(auto: false) is { } next && next != Queue.Now) || NextFilm is not null;

    public void Next()
    {
        Touch();
        Follower(auto: false)?.Invoke();
    }

    /// <summary>As on every player: back to the start first, then to the one before.</summary>
    public void Previous()
    {
        Touch();
        if (Time <= 3 && At > 0) _ = See(At - 1);
        else if (Time <= 3 && Queue.Previous() is { } before) PlayQueued(before); else Seek(0);
    }

    public void SetSpeed(double speed)
    {
        speed = Math.Clamp(Math.Round(speed * 20) / 20, Slowest, Fastest);
        Store.Set(IsYouTube ? Store.Settings with { SpeedYouTube = speed } : Store.Settings with { Speed = speed });
        backend.SetSpeed(Speed);
        Changed?.Invoke();
    }

    public void SetVolume(int volume)
    {
        Store.Set(Store.Settings with { Volume = Math.Clamp(volume, 0, 100) });
        backend.SetVolume(Volume);
        Changed?.Invoke();
    }

    /// <summary>Opened again at the same place, so the change is seen at once and not after what is already loaded.</summary>
    public void SetQuality(int quality)
    {
        Store.Set(Store.Settings with { Quality = quality });
        if (address is not null && Qualities.Count > 0) Open(address, Time);
    }

    public void TurnRepeat()
    {
        // YouTube has no list of his to start over.
        Queue = Queue with { Repeat = IsYouTube ? Queue.Repeat == Repeat.One ? Repeat.Off : Repeat.One : (Repeat)(((int)Queue.Repeat + 1) % 3) };
        Store.Set(IsYouTube ? Store.Settings with { RepeatYouTube = Queue.Repeat } : Store.Settings with { Repeat = Queue.Repeat });
        Changed?.Invoke();
    }

    public void Shuffle(bool on)
    {
        Queue = Queue.Shuffle(on);
        Store.Set(Store.Settings with { IsShuffled = on });
        Changed?.Invoke();
    }

    /// <summary>Asks for a video to be shown on YouTube's own page.</summary>
    public event Action<string, double>? PageAsked;

    /// <summary>The way out when YouTube does not hand the video over: its own page, with its own player.</summary>
    public void WatchOnYouTube()
    {
        if (Now?.Link is not { } link) return;
        var at = Time;
        Stop();
        PageAsked?.Invoke(link, at);
    }

    /// <summary>Closes the player and forgets what was playing.</summary>
    public void Stop()
    {
        KeepPlace();
        asking.Cancel();
        backend.Close();
        (Films, At, Asks) = ([], 0, false);
        (Now, isOpen, IsPlaying, IsWaiting, Sleep, Queue) = (null, false, false, false, null, Queue.Clear());
        lastFile.Save(new(null, new(), 0, 0));
        Changed?.Invoke();
    }

    private void FollowTheList()
    {
        if (Now is null) return;
        if (Now.Id is { } gone && Store.Item(gone) is null) { Stop(); return; }
        Queue = Queue.Keep(one => Store.Item(one) is not null);
        if (Now.Id is not { } id || Store.Item(id) is not { } item) return;
        if (item.Title is { } title && title != Now.Title) Now = Now with { Title = title, File = item.File };
    }

    // Languages and captions

    public void Choose(string? id, ChoiceKind kind)
    {
        if (kind == ChoiceKind.Words)
        {
            var caption = captions.FirstOrDefault(one => one.Id == id);
            Store.Set(Store.Settings with { ShowsCaptions = id is not null, CaptionLanguage = caption is null ? Store.Settings.CaptionLanguage : caption == captions[0] ? null : caption.Language });
            backend.Choose(caption is null ? id : null, kind);
            words = null;
            if (caption is not null) _ = ShowThen(caption, asking.Token);
        }
        else backend.Choose(id, kind);
        LearnChoices();
    }

    private async Task ShowThen(Caption caption, CancellationToken ask)
    {
        await Show(caption, ask);
        if (!ask.IsCancellationRequested) LearnChoices();
    }

    private async Task Show(Caption? caption, CancellationToken ask)
    {
        if (caption is null) return;
        var found = Now?.Id is { } id && Store.Item(id) is { } item ? await Store.WordsOf(item) : new Words(caption, await caption.Cues());
        if (ask.IsCancellationRequested) return;
        if (found is null || found.Cues.Count == 0) Store.Say(tr("The captions did not arrive.")); else words = found;
    }

    /// <summary>YouTube's captions are drawn by the app, the same with and without a connection. Those inside a file are drawn by the engine.</summary>
    private void LearnChoices()
    {
        IEnumerable<Choice> found = backend.Choices();
        if (Now is { Id: null, Link: not null })
        {
            if (found.Any(one => one is { Kind: ChoiceKind.Words, IsOn: true })) backend.Choose(null, ChoiceKind.Words);
            found = found.Where(one => one.Kind != ChoiceKind.Words);
        }
        Choices = [.. captions.Select(one => new Choice(ChoiceKind.Words, one.Id, one.Label, one == words?.Caption)), .. found];
        Changed?.Invoke();
    }

    public void AddSubtitles(string file) => backend.AddSubtitles(file);

    // Sleep

    public int SleepMinutes => Sleep?.At is { } end ? (int)Math.Max(1, Math.Ceiling((end - clock()).TotalMinutes)) : 0;

    public void SetSleep(Sleep? sleep)
    {
        Sleep = sleep;
        backend.SetVolume(Volume);
        Changed?.Invoke();
    }

    public void SleepAfter(double minutes) => SetSleep(minutes < 1 ? null : new(clock().AddMinutes(Math.Min(minutes, FarthestSleep))));

    /// <summary>The last ten seconds grow quiet.</summary>
    private void FadeTowards(DateTime end)
    {
        var left = (end - clock()).TotalSeconds;
        if (left > 10) return;
        if (left > 0) { backend.SetVolume(Volume * left / 10); return; }
        Pause();
        SetSleep(null);
    }

    // Places

    /// <summary>Remembers what is on and where he is in it. The first and the last seconds count as the start.</summary>
    public void KeepPlace()
    {
        kept = clock();
        if (Now is null) return;
        var place = !IsLive && (Length <= 0 || Time > Edge && Time < Length - Edge) ? Time : 0;
        if (Now.Id is not null || Now.Link is not null) lastFile.Save(new(Now, Queue, place, Length, Films, At));
        if (IsLive) return;
        if (Now.Id is { } id) Store.Keep((long)(place * 1000), id);
        else if (Now.Link is { } link && Links.VideoId(link) is { } video && (place > 0 ? places.GetValueOrDefault(video) != place : places.ContainsKey(video)))
        {
            if (place > 0) places[video] = place; else places.Remove(video);
            placesFile.Save(places);
        }
    }
}
