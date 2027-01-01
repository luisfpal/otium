using System.Text.Json;
using System.Collections.Concurrent;
using Xunit;

namespace Otium;

/// <summary>One thread that does one thing at a time, as the interface has.</summary>
public sealed class Loop : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback, object?)> work = [];
    public override void Post(SendOrPostCallback act, object? state)
    {
        // After the day is over nobody listens any more.
        try { work.Add((act, state)); } catch (InvalidOperationException) { }
    }

    public static void Run(Func<Task> day)
    {
        var loop = new Loop();
        var before = Current;
        SetSynchronizationContext(loop);
        try
        {
            var task = day();
            task.ContinueWith(_ => loop.work.CompleteAdding(), TaskScheduler.Default);
            foreach (var (act, state) in loop.work.GetConsumingEnumerable()) act(state);
            task.GetAwaiter().GetResult();
        }
        finally { SetSynchronizationContext(before); }
    }

    public static async Task Until(Func<bool> done, int seconds, string what)
    {
        for (var end = DateTime.UtcNow.AddSeconds(seconds); !done(); await Task.Delay(30)) if (DateTime.UtcNow > end) Assert.Fail($"never came: {what}");
    }
}

public sealed class FakeBackend : IBackend
{
    public event Action<Report>? Reported;
    public List<string> Did { get; } = [];
    public List<Choice> Offered { get; } = [];
    public void Say(params Report[] reports) { foreach (var one in reports) Reported?.Invoke(one); }
    public void Open(string address, double at, double speed, int quality) => Did.Add($"open {Path.GetFileName(address)} {at} {quality}");
    public void Close() => Did.Add("close");
    public void Play() => Did.Add("play");
    public void Pause() => Did.Add("pause");
    public void Seek(double seconds) => Did.Add($"seek {seconds}");
    public void SetSpeed(double speed) => Did.Add($"speed {speed}");
    public double Volume { get; private set; }
    public void SetVolume(double volume) => Volume = volume;
    public IReadOnlyList<Choice> Choices() => Offered;
    public void Choose(string? id, ChoiceKind kind) => Did.Add($"choose {id ?? "nothing"} {kind}");
    public void AddSubtitles(string file) => Did.Add("subtitles");
}

/// <summary>One person's computer, thrown away after the test.</summary>
public sealed class Desk : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("otium-").FullName;
    public DateTime Clock { get; set; } = new(2026, 12, 24, 22, 0, 0, DateTimeKind.Utc);
    public FakeBackend Backend { get; } = new();
    public Shared Shared { get; } = new(Here.SharedFolder);

    private static string Tool(string windows, string mac) => Path.Combine(Here.Root, "vendor", OperatingSystem.IsWindows() ? "windows/" + windows : mac);
    public static string Ffmpeg => Tool("ffmpeg.exe", "ffmpeg");

    public Store Store(string? engine = null)
    {
        var update = new EngineUpdate(engine ?? Tool("yt-dlp/yt-dlp.exe", "yt-dlp/yt-dlp_macos"), "2026.12.12", Path.Combine(Folder, "engines"));
        return new(Path.Combine(Folder, "state"), Shared, new(new(Tool("qjs.exe", "qjs"), Ffmpeg), Shared, update), update, new(Path.Combine(Folder, "Videos"), Path.Combine(Folder, "Music")));
    }

    public Player Player(Store store) => new(store, Backend, Path.Combine(Folder, "state", "places.json"), () => Clock);

    public async Task<List<Item>> Files(Store store, params string[] names)
    {
        var place = Directory.CreateDirectory(Path.Combine(Folder, "his files")).FullName;
        foreach (var name in names) File.WriteAllText(Path.Combine(place, name), name);
        return await store.AddFiles(names.Select(name => Path.Combine(place, name)));
    }

    public void Dispose() { try { Directory.Delete(Folder, true); } catch (IOException) { } }
}

public class LifeTests
{
    private const string One = "https://youtu.be/NxYEzbbpk-4", Two = "https://youtu.be/aqz-KE-bpKQ";

    [Fact] public void TheChosenFormatIsForWhatWaitsAndEachCanHaveItsOwn() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        await store.Add($"{One} {Two} {One}");
        store.Choose(Kind.Audio);
        store.Choose(store.Shared.Format("video-720"), store.Items[0].Id);
        Assert.Equal(["video-720", "audio-m4a"], store.Items.Select(item => item.FormatId));
        Assert.Equal("audio-m4a", desk.Store().Format.Id);
    });

    [Fact] public void TheButtonInThePageTurnsAVideoInAndOut() => Loop.Run(() =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var link = Links.Find(One)[0];
        store.Turn(link, "A");
        Assert.Equal("A", store.Ready.Single().Title);
        store.Turn(link, "A");
        Assert.Empty(store.Items);
        return Task.CompletedTask;
    });

    /// <summary>He ticked it in the page, then opened it and saved it from there.</summary>
    [Fact] public void WhatHeTickedCanAlsoBeSavedFromThePlayer() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var link = Links.Find(One)[0];
        store.Turn(link, "A");
        store.Save(link, "A", null, store.Format);
        Assert.Empty(store.Ready);
        Assert.Single(store.Items);
        store.Remove([.. store.Items.Select(item => item.Id)]);
        await Task.Delay(500);
    });

    /// <summary>The connection drops in the middle of the night. What waits goes on by itself once it is back.</summary>
    [Fact] public void ALostConnectionIsNoFailure() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var port = Random.Shared.Next(20_000, 60_000);
        store.Save($"http://127.0.0.1:{port}/a.mp4", "A", null, store.Format);
        for (var wait = 0; wait < 600 && !store.IsOffline; wait++) await Task.Delay(50);
        Assert.Equal(State.Waiting, store.Items.Single().State);
        using var server = new System.Net.HttpListener();
        server.Prefixes.Add($"http://127.0.0.1:{port}/");
        server.Start();
        var sample = Path.Combine(desk.Folder, "a.mp4");
        System.Diagnostics.Process.Start(Desk.Ffmpeg, ["-v", "error", "-f", "lavfi", "-i", "testsrc2=size=320x180:rate=10", "-f", "lavfi", "-i", "sine", "-t", "2", sample]).WaitForExit();
        var film = File.ReadAllBytes(sample);
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                var asked = await server.GetContextAsync();
                (asked.Response.ContentType, asked.Response.ContentLength64) = ("video/mp4", film.Length);
                try { if (asked.Request.HttpMethod != "HEAD") await asked.Response.OutputStream.WriteAsync(film); asked.Response.Close(); } catch (Exception) { }
            }
        });
        for (var wait = 0; wait < 1200 && store.Items.Single().State != State.Saved; wait++) await Task.Delay(50);
        Assert.Equal((State.Saved, null), (store.Items.Single().State, store.Items.Single().Problem));
        Assert.False(store.IsOffline);
    });

    /// <summary>While he looks, YouTube's robot check sends the video to its own page by itself, at his second. Anything else is said.</summary>
    [Fact] public void WhatYouTubeRefusesTheAppPlaysInItsPage() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        string Engine(string name, string says)
        {
            var file = Path.Combine(desk.Folder, name + (OperatingSystem.IsWindows() ? ".cmd" : ""));
            File.WriteAllText(file, OperatingSystem.IsWindows() ? $"@echo ERROR: {says} 1>&2\r\n@exit 1\r\n" : $"#!/bin/sh\necho 'ERROR: {says}' >&2\nexit 1\n");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            return file;
        }
        const string link = "https://www.youtube.com/watch?v=aqz-KE-bpKQ";
        (string Link, double At)? sent = null;
        var player = desk.Player(desk.Store(Engine("robot", "Sign in to confirm you are not a bot.")));
        player.PageAsked += (to, at) => sent = (to, at);
        _ = player.Watch(link, "One");
        player.Seek(30);
        await Loop.Until(() => sent is not null, 20, "the page");
        Assert.Equal((link, 30d), sent);
        Assert.Null(player.Now);

        sent = null;
        player = desk.Player(desk.Store(Engine("private", "Private video.")));
        player.PageAsked += (to, at) => sent = (to, at);
        _ = player.Watch(link, "One");
        await Loop.Until(() => player.Failure is not null, 20, "the reason");
        Assert.Equal("This video is private.", player.Failure);
        Assert.Null(sent);
    });

    [Fact] public void APlaylistSaysWhatBecameOfIt() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        // A program that always fails stands in for the engine, and his own page for what it could not read.
        var store = desk.Store(OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "where.exe") : "/usr/bin/false");
        const string list = "https://www.youtube.com/playlist?list=PLzH6n4zXuckpfMu_4Ff8E7Z1behQks5ba";
        var reading = store.Add(list, "Data");
        Assert.True(store.Readings.Single().IsRunning);
        await reading;
        Assert.Equal((Outcome.Failed, "Data"), (store.Readings.Single().Outcome, store.Readings.Single().Title));
        Assert.False(string.IsNullOrEmpty(store.Readings.Single().Why));

        store.ReadSignedIn = _ => Task.FromResult<VideoList?>(new("Data", [new(Links.Find(One)[0], "A", null, 60)]));
        await store.Read(list);
        Assert.Equal(Outcome.Found, store.Readings.Single().Outcome);
        Assert.Equal("A", store.Ready.Single().Title);

        // Only what he ticks himself is chosen. A playlist he looks at and closes leaves nothing behind, not even after a restart.
        Assert.Empty(store.Picked);
        Assert.Empty(desk.Store().Ready);
        store.Turn(Links.Find(Two)[0], "B");
        store.EndChoosing();
        Assert.Empty(store.Readings);
        Assert.Equal("B", store.Ready.Single().Title);
        Assert.Equal("B", desk.Store().Picked.Single().Title);

        // Closed while the playlist was still being read.
        var late = new TaskCompletionSource<VideoList?>();
        store.ReadSignedIn = _ => late.Task;
        reading = store.Read(list);
        store.EndChoosing();
        late.SetResult(new("Data", [new(Links.Find(One)[0], "A", null, 60)]));
        await reading;
        Assert.Equal("B", store.Ready.Single().Title);
        store.DownloadReady();
        Assert.Empty(store.Playlists);
        store.Remove([.. store.Items.Select(item => item.Id)]);
    });

    [Fact] public void ANewVersionComesOnlyWholeAndSigned() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        using var signer = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        using var room = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        room.Start();
        var place = $"http://127.0.0.1:{((System.Net.IPEndPoint)room.LocalEndpoint).Port}/";
        room.Stop();
        using var server = new System.Net.HttpListener { Prefixes = { place } };
        server.Start();
        var (setup, sent) = ("the new setup file"u8.ToArray(), "the new setup file"u8.ToArray());
        var asked = new List<string>();
        byte[] List(string version)
        {
            var list = JsonSerializer.SerializeToUtf8Bytes(new { version, news = "", files = new { windows = new { name = "Setup.exe", sha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(setup)) } } });
            return JsonSerializer.SerializeToUtf8Bytes(new { list, signature = signer.SignData(list, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.DSASignatureFormat.Rfc3279DerSequence) });
        }
        var version = "2.1";
        _ = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                var one = await server.GetContextAsync();
                lock (asked) asked.Add(one.Request.Url!.AbsolutePath);
                one.Response.Close(one.Request.Url.AbsolutePath == "/update.json" ? List(version) : sent, false);
            }
        });
        File.WriteAllText(Path.Combine(desk.Folder, "updates.json"), JsonSerializer.Serialize(new { latest = place + "update.json", files = place + "v{version}/", key = signer.ExportSubjectPublicKeyInfo() }));
        var folder = Path.Combine(desk.Folder, "update");

        sent = "half of it"u8.ToArray();
        var update = new AppUpdate(desk.Folder, "2.0.0", folder);
        await Assert.ThrowsAsync<InvalidDataException>(update.Look);
        Assert.Null(update.Setup);

        sent = setup;
        var parts = new List<double>();
        update.Changed += () => { if (update.Coming is { } coming) parts.Add(coming.Part); };
        await update.Look();
        Assert.Equal((0, 1), (parts[0], parts[^1]));
        Assert.Equal(setup, File.ReadAllBytes(update.Setup!));
        await update.Look();
        Assert.Equal(2, asked.Count(path => path == "/v2.1/Setup.exe"));

        var next = new AppUpdate(desk.Folder, "2.1.0", folder);
        await next.Look();
        Assert.Null(next.Setup);
        Assert.False(Directory.Exists(folder));
        server.Stop();
    });

    [Fact] public void TheListAndPlaylistsComeBackAndABrokenFileIsPutAside() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var items = await desk.Files(store, "b.mkv", "a.mp3");
        store.AddPlaylist("Night", items.Select(item => item.Id));
        store.AddPlaylist("Night");
        store.Rename(items[0].Id, "A film");
        var again = desk.Store();
        Assert.Equal(["A film", "a"], again.Items.Select(item => item.Title));
        Assert.Equal(["Night", "Night 2"], again.Playlists.Select(list => list.Name));
        Assert.Equal(2, again.ItemsOf(again.Playlists[0]).Count());
        Assert.True(File.Exists(items[0].File), "a file outside the app's folders keeps its name");
        var file = Path.Combine(desk.Folder, "state", "items.json");
        File.WriteAllText(file, "[{\"broken");
        Assert.Empty(desk.Store().Items);
        Assert.True(File.Exists(file + ".unreadable"));
    });

    [Fact] public void FilesWithTheSameNameAllSurvive()
    {
        using var desk = new Desk();
        var shelf = new Shelf(Path.Combine(desk.Folder, "V"), Path.Combine(desk.Folder, "M"));
        string Made(string text) { var file = Path.Combine(desk.Folder, "made.mp4"); File.WriteAllText(file, text); return file; }
        var files = new[] { "1", "2", "3" }.Select(text => shelf.Add(Made(text), "Song: live?", Kind.Video)).ToList();
        Assert.Equal(["Song- live.mp4", "Song- live 2.mp4", "Song- live 3.mp4"], files.Select(Path.GetFileName));
        Assert.Equal(["1", "2", "3"], files.Select(File.ReadAllText));
        Assert.Equal("song- LIVE 2.mp4", Path.GetFileName(shelf.Rename(files[1], "song: LIVE 2")));
        Assert.Equal("_CON.mp4", Path.GetFileName(shelf.Add(Made("4"), "CON", Kind.Video)));
        Assert.Equal("_nul.a.mp4", Path.GetFileName(shelf.Add(Made("5"), "nul.a", Kind.Video)));
    }

    [Fact] public void OneAfterTheOtherThenRest() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var player = desk.Player(store);
        var items = await desk.Files(store, "1.mp3", "2.mp3");
        player.PlayAll(items);
        Assert.False(player.IsOpen, "a song does not take the window");
        desk.Backend.Say(new Report.Playing(true), new Report.Ended());
        Assert.Equal(items[1].Id, player.Now!.Id);
        desk.Backend.Say(new Report.Playing(true), new Report.Ended());
        Assert.False(player.IsPlaying);
        player.TurnRepeat();
        player.TurnRepeat();
        desk.Backend.Say(new Report.Ended());
        Assert.Equal(["seek 0", "play"], desk.Backend.Did[^2..]);
        store.Remove([items[1].Id]);
        Assert.Null(player.Now);
    });

    [Fact] public void ALongFilmGoesOnWhereHeLeftIt() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var player = desk.Player(store);
        var film = (await desk.Files(store, "film.mkv"))[0];
        player.Play(film, [film]);
        Assert.True(player.IsOpen);
        desk.Backend.Say(new Report.Length(7200), new Report.Playing(true), new Report.Time(3000));
        player.SkipAhead();
        Assert.Equal("seek 3015", desk.Backend.Did[^1]);
        player.SkipBack();
        player.Stop();
        player.Play(store.Item(film.Id)!, store.Items);
        Assert.Equal("open film.mkv 3000 0", desk.Backend.Did[^1]);
    });

    [Fact] public void WhatPlayedIsThereAgainAtTheSameSecond() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var player = desk.Player(store);
        var songs = await desk.Files(store, "a.mp3", "b.mp3");
        player.Play(songs[0], songs);
        desk.Backend.Say(new Report.Length(180), new Report.Playing(true), new Report.Time(90));
        player.KeepPlace();

        var later = desk.Store();
        var second = desk.Player(later);
        Assert.Equal((songs[0].Id, 90.0, false, true), (second.Now?.Id, second.Time, second.IsPlaying, second.HasNext));
        second.Seek(100);
        second.Show();
        Assert.Equal("open a.mp3 100 0", desk.Backend.Did[^1]);
        // Skipped, it keeps his place, and the next one starts at its start.
        desk.Backend.Say(new Report.Length(180), new Report.Time(120));
        second.Next();
        Assert.Equal("open b.mp3 0 0", desk.Backend.Did[^1]);
        Assert.Equal(120_000, later.Item(songs[0].Id)!.Position);
        // Closed by himself, it does not come back.
        second.Stop();
        Assert.Null(desk.Player(desk.Store()).Now);
    });

    [Fact] public void HisPlaceIsKeptWhenYouTubeRefuses() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        const string link = "https://www.youtube.com/watch?v=aqz-KE-bpKQ";
        Directory.CreateDirectory(Path.Combine(desk.Folder, "state"));
        File.WriteAllText(Path.Combine(desk.Folder, "state", "places.json"), """{"aqz-KE-bpKQ":200}""");
        // A program that always fails stands in for a YouTube that refuses.
        var player = desk.Player(desk.Store(OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "where.exe") : "/usr/bin/false"));
        await player.Watch(link, "Bunny");
        Assert.NotNull(player.Failure);
        player.KeepPlace();
        var second = desk.Player(desk.Store());
        Assert.Equal(("Bunny", 200.0), (second.Now?.Title, second.Time));
        second.Stop();
        Assert.Contains("200", File.ReadAllText(Path.Combine(desk.Folder, "state", "places.json")));
    });

    [Fact] public void ADeletedPlaylistLeavesItsSongs() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var song = (await desk.Files(store, "a.mp3"))[0];
        store.RemovePlaylist(store.AddPlaylist("Night", [song.Id]).Id);
        Assert.Empty(store.Playlists);
        Assert.Single(store.Items);
        store.Undo!();
        Assert.Equal([song.Id], store.Playlists.Single().Items);
    });

    [Fact] public void DeletingCanBeTakenBack() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var items = await desk.Files(store, "a.mp3", "b.mp3", "c.mp3");
        var list = store.AddPlaylist("Night", items.Select(item => item.Id));
        List<string> gone = [], order = [.. store.Items.Select(item => item.Id)];
        store.Discard([items[1].Id], gone.Add);
        Assert.Equal((2, 2, 0), (store.Items.Count, store.Playlists[0].Items.Count, gone.Count));
        store.Undo!();
        store.Settle();
        Assert.Equal(order, store.Items.Select(item => item.Id));
        Assert.Equal(list.Items, store.Playlists[0].Items);
        Assert.Empty(gone);
        store.Discard([items[1].Id], gone.Add);
        store.Say("Something else");
        Assert.Null(store.Undo);
        Assert.Equal([items[1].File!], gone);
    });

    [Fact] public void WhatHeSendsToPlayNextIsNext() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var player = desk.Player(store);
        var items = await desk.Files(store, "1.mp3", "2.mp3", "3.mp3");
        player.PlayNext([items[0]]);
        Assert.Equal(items[0].Id, player.Now!.Id);
        Assert.Null(player.Now.Watched);
        player.Play(items[0], items);
        player.PlayNext([items[2]]);
        desk.Backend.Say(new Report.Playing(true), new Report.Ended());
        Assert.Equal(items[2].Id, player.Now!.Id);
    });

    [Fact] public void TheNextVideoPlaysByItselfUntilNobodyIsThere() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var items = await desk.Files(desk.Store(), "a.mp4", "b.mp4", "c.mp4", "d.mp4");
        // Saved ones, so that YouTube is not asked.
        var films = items.Select((_, at) => new Film($"https://www.youtube.com/watch?v=aaaaaaaaaa{at}", $"{at}")).ToList();
        items = [.. items.Select((item, at) => item with { Link = films[at].Link })];
        new Kept<List<Item>>(Path.Combine(desk.Folder, "state", "items.json"), () => []).Save(items);
        var store = desk.Store();
        var player = desk.Player(store);
        void End() { desk.Clock = desk.Clock.AddMinutes(1); desk.Backend.Say(new Report.Playing(true), new Report.Time(3), new Report.Ended()); }
        await player.Watch(films[0].Link, "0", [films[1], films[2]]);
        player.IsOpen = false;
        End();
        Assert.Equal(items[1].Id, player.Now?.Id);
        Assert.False(player.IsOpen);
        Assert.True(player.HasNext);
        // Nobody touched anything for hours: it asks, between two videos, and goes on where it was.
        desk.Clock = desk.Clock.AddHours(5);
        End();
        Assert.True(player.Asks);
        Assert.Equal(items[1].Id, player.Now?.Id);
        player.Play();
        Assert.Equal((items[2].Id, false), (player.Now?.Id, player.Asks));
        // After the last one comes what YouTube would play, and nothing when he turned that off.
        player.Suggest = _ => films[3].Link;
        store.Set(store.Settings with { GoesOn = false });
        End();
        Assert.Equal(items[2].Id, player.Now?.Id);
        store.Set(store.Settings with { GoesOn = true });
        End();
        Assert.Equal((items[3].Id, 4, 3), (player.Now?.Id, player.Films.Count, player.At));
        player.KeepPlace();
        Assert.Equal((4, 3), (desk.Player(store).Films.Count, desk.Player(store).At));
        player.Play(items[0], items);
        Assert.Empty(player.Films);
    });

    [Fact] public void ASongOnRepeatLeavesYouTubeAlone() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var items = await desk.Files(desk.Store(), "song.mp3", "a.mp4", "b.mp4");
        var films = new[] { 1, 2 }.Select(at => new Film($"https://www.youtube.com/watch?v=aaaaaaaaaa{at}", $"{at}")).ToList();
        items = [items[0], items[1] with { Link = films[0].Link }, items[2] with { Link = films[1].Link }];
        new Kept<List<Item>>(Path.Combine(desk.Folder, "state", "items.json"), () => []).Save(items);
        var store = desk.Store();
        var player = desk.Player(store);
        player.Play(items[0], items);
        player.TurnRepeat();
        player.TurnRepeat();
        player.SetSpeed(1.5);
        Assert.Equal((Repeat.One, 1.5), (player.Queue.Repeat, player.Speed));
        await player.Watch(films[0].Link, "1", [films[1]]);
        Assert.Equal((Repeat.Off, 1.0), (player.Queue.Repeat, player.Speed));
        // On repeat it goes round too, however many wait behind it and though the next one may play by itself.
        player.TurnRepeat();
        for (var round = 0; round < 3; round++)
        {
            desk.Clock = desk.Clock.AddMinutes(1);
            desk.Backend.Say(new Report.Playing(true), new Report.Time(3), new Report.Ended());
            Assert.Equal((items[1].Id, Repeat.One, 0), (player.Now?.Id, player.Queue.Repeat, player.At));
        }
        Assert.Equal((Repeat.One, Repeat.One), (store.Settings.Repeat, store.Settings.RepeatYouTube));
        player.TurnRepeat();
        Assert.Equal((Repeat.One, Repeat.Off), (store.Settings.Repeat, store.Settings.RepeatYouTube));
        desk.Clock = desk.Clock.AddMinutes(1);
        desk.Backend.Say(new Report.Playing(true), new Report.Time(3), new Report.Ended());
        Assert.Equal(items[2].Id, player.Now?.Id);
        // The other way round: YouTube repeats, his library does not.
        player.TurnRepeat();
        player.Play(items[0], items);
        player.TurnRepeat();
        Assert.Equal((Repeat.Off, Repeat.One), (store.Settings.Repeat, store.Settings.RepeatYouTube));
        await player.Watch(films[0].Link, "1", [films[1]]);
        Assert.Equal(Repeat.One, player.Queue.Repeat);
        player.TurnRepeat();
        player.Play(items[0], items);
        player.TurnRepeat();
        player.TurnRepeat();
        Assert.Equal((Repeat.One, 1.5), (player.Queue.Repeat, player.Speed));
    });

    [Fact] public void EachOneIsWhereHeLeftIt() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var player = desk.Player(store);
        var items = await desk.Files(store, "a.mp3", "b.mp3");
        void At(double seconds) => desk.Backend.Say(new Report.Length(120), new Report.Playing(true), new Report.Time(seconds));
        player.Play(items[0], items);
        At(60);
        player.Next();
        Assert.Equal("open b.mp3 0 0", desk.Backend.Did[^1]);
        At(40);
        player.Play(items[0], items);
        Assert.Equal("open a.mp3 60 0", desk.Backend.Did[^1]);
        player.Play(items[1], items);
        Assert.Equal("open b.mp3 40 0", desk.Backend.Did[^1]);
        At(1);
        player.Previous();
        Assert.Equal("open a.mp3 60 0", desk.Backend.Did[^1]);
    });

    [Fact] public void EveryLanguageHasEveryWord()
    {
        Tongue.Open(Here.SharedFolder);
        try
        {
            Assert.Equal(6, Tongue.Names.Count);
            Choose("de");
            Assert.NotEqual("Library", tr("Library"));
            Assert.Contains("A", tr("“{}” is deleted", "A"));
            Choose("en");
            Assert.Equal("Save 3", tr("Save {}", 3));
        }
        finally { Choose(null); }
    }

    [Fact] public void SleepGrowsQuietAndStops() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var player = desk.Player(store);
        var items = await desk.Files(store, "rain.mp3", "next.mp3");
        player.PlayAll(items);
        desk.Backend.Say(new Report.Playing(true));
        player.SleepAfter(10);
        Assert.Equal(10, player.SleepMinutes);
        desk.Clock = desk.Clock.AddSeconds(595);
        desk.Backend.Say(new Report.Time(595));
        Assert.Equal(50, desk.Backend.Volume, 1);
        desk.Clock = desk.Clock.AddSeconds(6);
        desk.Backend.Say(new Report.Time(601));
        Assert.Contains("pause", desk.Backend.Did);
        Assert.Equal((100, null), (desk.Backend.Volume, player.Sleep));
        player.SetSleep(new(null));
        desk.Backend.Say(new Report.Ended());
        Assert.Equal(items[0].Id, player.Now!.Id);
    });

    [Fact] public void TheSleepTimerWinsOverRepeat() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        var player = desk.Player(store);
        player.PlayAll(await desk.Files(store, "rain.mp3"));
        while (player.Queue.Repeat != Repeat.One) player.TurnRepeat();
        desk.Backend.Say(new Report.Playing(true));
        player.SleepAfter(1);
        desk.Clock = desk.Clock.AddSeconds(61);
        desk.Backend.Say(new Report.Time(61));
        // The round ended at the very moment it was stopped, and says so late.
        desk.Backend.Say(new Report.Ended());
        Assert.DoesNotContain("play", desk.Backend.Did.Skip(desk.Backend.Did.IndexOf("pause")));
        player.Play();
        desk.Backend.Say(new Report.Ended());
        Assert.Equal("play", desk.Backend.Did[^1]);
    });

    [Fact] public void AFileThatIsGoneSaysSo() => Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        string? said = null;
        store.Said += text => said = text;
        var item = (await desk.Files(store, "gone.mp3"))[0];
        File.Delete(item.File!);
        desk.Player(store).Play(item, [item]);
        Assert.Contains("no longer where it was", said);
    });
}

/// <summary>Against YouTube itself. Set OTIUM_LIVE=1.</summary>
public class LiveTests
{
    private static bool IsOn => Environment.GetEnvironmentVariable("OTIUM_LIVE") == "1";
    private const string Zoo = "https://www.youtube.com/watch?v=jNQXAC9IVRw";

    [Fact] public void SavesAVideoAndASongAndPlaysWithCaptions() { if (IsOn) Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        store.Set(store.Settings with { EngineChecked = DateTime.UtcNow });
        await store.Add(Zoo);
        store.Choose(store.Shared.Format("video-720"));
        store.DownloadReady();
        store.Save(Links.Find(Zoo)[0], null, null, store.Shared.Format("audio-mp3"));
        await Loop.Until(() => store.Unfinished == 0, 180, "both files");
        Assert.All(store.Items, item => Assert.True(item.State == State.Saved, item.Problem));
        Assert.Equal(["Me at the zoo.mp3", "Me at the zoo.mp4"], store.Items.Select(item => Path.GetFileName(item.File)).Order());
        Assert.All(store.Items, item => Assert.Equal((19, "jawed"), (item.Seconds, item.Channel)));
        await Loop.Until(() => !Directory.Exists(Path.Combine(desk.Folder, "state", "partial")) || !Directory.EnumerateFileSystemEntries(Path.Combine(desk.Folder, "state", "partial")).Any(), 10, "nothing left behind");
        var words = await store.WordsOf(store.Items.Single(item => item.Kind == Kind.Video));
        Assert.Equal("en", words!.Caption.Root);
        Assert.Contains("elephants", string.Join(' ', words.Cues.Select(cue => cue.Text)));
        var covers = new Covers(Path.Combine(desk.Folder, "covers"), Desk.Ffmpeg);
        Assert.True(File.Exists(await covers.Of(store.Items[0])));
        Assert.True(File.Exists(await covers.Of(store.Items[0] with { Link = null })), "a picture out of the file itself");
    }); }

    [Fact] public void StoppingLeavesNothingRunning() { if (IsOn) Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        store.Save("https://www.youtube.com/watch?v=aqz-KE-bpKQ", null, null, store.Shared.Format("video-2160"));
        await Loop.Until(() => store.ProgressOf(store.Items[0].Id) > 0, 90, "the first bytes");
        store.Remove([store.Items[0].Id]);
        await Loop.Until(() => !Directory.Exists(Path.Combine(desk.Folder, "state", "partial")) || Directory.GetDirectories(Path.Combine(desk.Folder, "state", "partial")).Length == 0, 15, "the partial file going away");
    }); }

    [Fact] public void APlaylistIsSavedAsAPlaylist() { if (IsOn) Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        await store.Add("https://www.youtube.com/playlist?list=PLzH6n4zXuckpfMu_4Ff8E7Z1behQks5ba");
        var count = store.Ready.Count();
        Assert.True(count > 1);
        store.Remove(store.Ready.Skip(1).Select(item => item.Id).ToList());
        store.Choose(store.Shared.Format("audio-m4a"));
        store.DownloadReady();
        Assert.Single(store.Playlists.Single().Items);
        store.Remove(store.Items.Select(item => item.Id).ToList());
    }); }

    [Fact] public void WatchesWithoutSaving() { if (IsOn) Loop.Run(async () =>
    {
        using var desk = new Desk();
        var store = desk.Store();
        store.Set(store.Settings with { ShowsCaptions = true, Quality = 360 });
        var player = desk.Player(store);
        await player.Watch("https://www.youtube.com/watch?v=aircAruvnKk", null);
        Assert.Null(player.Failure);
        Assert.StartsWith("But what is a neural network", player.Now!.Title);
        Assert.Contains(1080, player.Qualities);
        Assert.EndsWith(" 0 360", desk.Backend.Did[^1]);
        desk.Backend.Say(new Report.Playing(true), new Report.Time(9));
        Assert.Contains("sloppily", player.Said);
        Assert.StartsWith("English", player.Choices.Single(one => one.IsOn).Name);
        await player.Watch("https://www.youtube.com/watch?v=aaaaaaaaaaa", null);
        Assert.Equal("This video is no longer available.", player.Failure);
    }); }
}
