using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Otium;

/// <summary>The real app on a real Windows, lived in for a while. Usage: Otium.AppTests.exe FOLDER_FOR_PICTURES. OTIUM_LIVE=1 also goes to YouTube.</summary>
public static class Day
{
    private static string pictures = "";
    private static MainWindow window = null!;
    private static Player player = null!;
    private static Store store = null!;

    [STAThread]
    public static int Main(string[] arguments)
    {
        pictures = Directory.CreateDirectory(arguments.FirstOrDefault() ?? "pictures").FullName;
        var home = Directory.CreateTempSubdirectory("otium-").FullName;
        Environment.SetEnvironmentVariable("OTIUM_HOME", home);
        File.WriteAllText(Path.Combine(home, "settings.json"), """{"language":"en"}""");
        var page = Path.Combine(AppContext.BaseDirectory, "shared", "youtube.js");
        if (!File.ReadAllText(page).StartsWith(Answers)) File.WriteAllText(page, Answers + "\n" + File.ReadAllText(page));
        // Someone who is signed in, with a pass that opens nothing.
        var pass = JsonSerializer.SerializeToUtf8Bytes(new { Client = "a", Secret = "b", Refresh = "c", Access = "good", Until = DateTime.UtcNow.AddDays(1) });
        Directory.CreateDirectory(home);
        File.WriteAllBytes(Path.Combine(home, "account"), ProtectedData.Protect(pass, null, DataProtectionScope.CurrentUser));
        var result = 1;
        var app = new App();
        app.DispatcherUnhandledException += (_, e) => { Console.WriteLine($"CRASH {e.Exception}"); Environment.Exit(2); };
        (window, store, player) = app.Begin([]);
        app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, async () =>
        {
            try { await Live(home); result = 0; Console.WriteLine("The day went well."); }
            catch (Exception error) { Console.WriteLine($"FAILED {error}"); await Picture("failed"); }
            window.Close();
        });
        app.Run();
        return result;
    }

    private static async Task Live(string home)
    {
        // This build calls itself 1.0, so the newest release is on its way from the first second.
        var ring = (Ring)window.FindName("ComingRing");
        for (var i = 0; i < 400 && ring.Part is not > 0.3; i++) await Task.Delay(10);
        await Picture("0 getting the new version");
        await Task.Delay(1500);
        await Picture("1 empty");
        ((RadioButton)window.FindName("SettingsPlace")).IsChecked = true;
        ((RadioButton)window.FindName("SettingsPlace")).RaiseEvent(new(ButtonBase.ClickEvent));
        foreach (var language in new[] { "de", "en" })
        {
            Tongue.Choose(language);
            await Task.Delay(400);
            await Picture($"1 settings {language}");
        }
        ((RadioButton)window.FindName("LibraryPlace")).IsChecked = true;
        ((RadioButton)window.FindName("LibraryPlace")).RaiseEvent(new(ButtonBase.ClickEvent));

        var place = Directory.CreateDirectory(Path.Combine(home, "his files")).FullName;
        var ffmpeg = Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg.exe");
        async Task Make(string name, params string[] how) => Check((await Engine.Run(ffmpeg, ["-loglevel", "error", "-y", .. how, Path.Combine(place, name)], Console.WriteLine, default)).Status == 0, $"ffmpeg makes {name}");
        await Make("A film.mp4", "-f", "lavfi", "-i", "testsrc2=s=1280x720:r=30:d=40", "-f", "lavfi", "-i", "sine=440:d=40", "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac");
        await Make("An old one.mkv", "-f", "lavfi", "-i", "mandelbrot=s=640x360:r=25", "-t", "12", "-c:v", "mpeg4");
        await Make("Song one.mp3", "-f", "lavfi", "-i", "sine=330:d=20");
        await Make("Song two.flac", "-f", "lavfi", "-i", "sine=550:d=20");
        File.WriteAllText(Path.Combine(place, "words.srt"), "1\n00:00:00,000 --> 00:00:39,000\nWords from a file\n");
        window.Open([place]);
        await Until(() => store.Items.Count == 4, 10, "four files");
        Check(player.Now is not null, "opening files plays the first");
        await Until(() => player.IsPlaying && player.Time > 1, 20, "a film that plays");
        await Until(() => Colours(window) > 50, 10, "a picture that is not black");
        await Picture("2 film with buttons");
        await Until(() => !Over().IsHitTestVisible, 12, "the buttons leaving");
        await Task.Delay(500);
        await Picture("3 film alone");
        var before = player.Time;
        player.SkipAhead();
        await Until(() => player.Time > before + 13, 8, "a skip of 15 seconds");
        player.AddSubtitles(Path.Combine(place, "words.srt"));
        await Until(() => player.Choices.Any(one => one.Kind == ChoiceKind.Words), 8, "subtitles from a file");
        await Task.Delay(1000);
        player.Pause();
        await Until(() => !player.IsPlaying, 5, "a pause");
        await Task.Delay(500);
        await Picture("4 paused with words");
        player.SetSpeed(1.5);
        player.Play();
        await Until(() => player.IsPlaying, 5, "going on");

        player.IsOpen = false;
        await Task.Delay(500);
        await Picture("5 list with bar");
        var song = store.Items.First(item => item.Title == "Song one");
        player.SetSpeed(1);
        player.Play(song, store.Items.Where(item => item.Kind == Kind.Audio));
        await Until(() => player.IsPlaying && player.Now?.Title == "Song one", 10, "a song");
        player.IsOpen = true;
        await Task.Delay(500);
        await Picture("6 song");
        player.Seek(18.5);
        await Until(() => player.Now?.Title == "Song two" && player.IsPlaying, 15, "the next song by itself");
        await Until(() => player.Now?.Title == "Song two" && !player.IsPlaying && !player.IsWaiting, 40, "rest at the end");
        player.Play();
        await Until(() => player.IsPlaying && player.Time is > 0.3 and < 5, 10, "playing again after the end");
        player.Stop();

        await store.Add("https://youtu.be/NxYEzbbpk-4 https://youtu.be/aqz-KE-bpKQ https://youtu.be/aircAruvnKk");
        store.Choose(store.Shared.Format("audio-m4a"), store.Ready.First().Id);
        ((Button)All(window).OfType<LibraryView>().First().FindName("EmptyButton")).RaiseEvent(new(ButtonBase.ClickEvent));
        var saving = Application.Current.Windows.OfType<SaveWindow>().Single();
        await Task.Delay(2500);
        await Picture("7 save", saving);
        saving.Close();
        store.Remove([.. store.Ready.Select(item => item.Id)]);
        store.AddPlaylist("For the train", store.Items.Select(item => item.Id));
        foreach (var dark in new[] { true, false })
        {
            Look.Follow(Application.Current.Resources, dark);
            await Task.Delay(300);
            await Picture(dark ? "8 dark" : "8 light");
        }
        await Own();
        if (Environment.GetEnvironmentVariable("OTIUM_LIVE") == "1") await YouTube();

        // Nobody answers here, so what these machines hear from YouTube changes nothing.
        store.Engine.Asked = new(async (_, stop) => { await Task.Delay(Timeout.Infinite, stop); throw new InvalidOperationException(); });
        // Whatever YouTube answers here, the link can be sent. Last, since Windows' own panel stays over the app.
        _ = player.Watch("https://www.youtube.com/watch?v=aqz-KE-bpKQ", "Big Buck Bunny", [new("https://www.youtube.com/watch?v=aircAruvnKk", "Neural networks"), new("https://www.youtube.com/watch?v=NxYEzbbpk-4", "Another one")]);
        var share = (Button)All(window).OfType<PlayerView>().First().FindName("ShareButton");
        await Until(() => share.IsVisible, 5, "a button to share");
        await Picture("10 share");
        var queue = (Button)All(window).OfType<PlayerView>().First().FindName("QueueChip");
        queue.RaiseEvent(new(ButtonBase.ClickEvent));
        await Task.Delay(1500);
        var row = PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>().Select(one => one.RootVisual).OfType<FrameworkElement>().SelectMany(All).OfType<Button>().FirstOrDefault(one => one.ToolTip is "Another one");
        Check(row is not null, "what comes next");
        await Picture("10 up next", (FrameworkElement)PresentationSource.FromVisual(row!).RootVisual);
        window.Activate();
        await Marks();
        share.RaiseEvent(new(ButtonBase.ClickEvent));
        await Task.Delay(1500);
        Console.WriteLine($"ok   shared{(Clipboard.ContainsText() && Clipboard.GetText().Contains("aqz-KE-bpKQ") ? ", by copying the link" : " with Windows' panel")}");
        player.Stop();

        // Refused: it goes to YouTube's own page by itself, and nothing is said.
        store.Engine.Asked = new((_, _) => throw new DownloadFailure("refused", false, isForPage: true));
        await player.Watch("https://www.youtube.com/watch?v=aqz-KE-bpKQ", "Big Buck Bunny");
        var view = All(window).OfType<YouTubeView>().First();
        await Until(() => !player.IsOpen && player.Now is null && player.Failure is null && view.Visibility == Visibility.Visible, 10, "a refused video in YouTube's own page");
        await Task.Delay(6000);
        await Picture("12 refused");

        // Deleted while it plays: its file goes too.
        var last = store.Items.First(item => item.Kind == Kind.Video && item.File is not null);
        player.Play(last, [last]);
        await Until(() => player.IsPlaying && player.Time > 0.5, 15, "the one to delete");
        player.Stop();
        LibraryView.Discard(store, [last.Id], withFiles: true);
        Check(File.Exists(last.File) && store.Item(last.Id) is null, "deleted, and he can still take it back");
        store.Settle();
        Check(!File.Exists(last.File), "its file gone once he cannot");
    }

    /// <summary>What is his: no buttons of YouTube's, headings by channel, several at once, and taking it back.</summary>
    private static async Task Own()
    {
        var view = All(window).OfType<LibraryView>().First();
        var rows = All(view).OfType<Rows>().First();
        store.Set(store.Settings with { Order = Order.Channel });
        await Task.Delay(500);
        await Picture("8 by channel");
        store.Set(store.Settings with { Order = Order.Newest, Only = Only.Songs });
        await Task.Delay(300);
        Check(rows.Items.Count == store.Library.Count(item => item.Kind == Kind.Audio), "only songs");
        store.Set(store.Settings with { Only = Only.All });
        rows.SelectAll();
        await Task.Delay(300);
        Check(rows.Picked.Count == store.Library.Count(), "all picked");
        await Picture("8 picked");
        rows.Unpick();
        var had = store.Items.Select(item => item.Id).ToList();
        store.Discard([had[0]]);
        var undo = (Button)window.FindName("UndoButton");
        await Until(() => undo.IsVisible, 5, "an offer to take it back");
        await Task.Delay(300);
        await Picture("8 undo", (Control)undo);
        undo.RaiseEvent(new(ButtonBase.ClickEvent));
        Check(store.Items.Select(item => item.Id).SequenceEqual(had), "taken back");
        player.Play(store.Items.First(item => item.Kind == Kind.Video), store.Items);
        player.IsOpen = true;
        var screen = All(window).OfType<PlayerView>().First();
        await Until(() => ((Button)screen.FindName("OwnButton")).IsVisible, 5, "a menu for what is his");
        Check(!((FrameworkElement)screen.FindName("Thoughts")).IsVisible && !((FrameworkElement)screen.FindName("SaveButton")).IsVisible, "nothing of YouTube's beside it");
        await Until(() => player.IsPlaying, 20, "his film");
        await Picture("8 his film");
        player.Stop();
    }

    /// <summary>What YouTube answers about his playlists, made up in the shape it gives them.</summary>
    private const string Answers = """
        (() => { const real = window.fetch, held = new Set(), names = [['WL', 'Watch later'], ['PLx', 'Music'], ['PLfull', 'Full']]; window.fetch = async (url, o) => {
          const path = String(url).match(/v1\/([^?]+)/)?.[1]; if (!path || !o?.body) return real(url, o);
          const b = JSON.parse(o.body), ok = x => new Response(JSON.stringify(x));
          if (path === 'next') return ok({ a: { likeButtonRenderer: { target: { videoId: b.videoId }, likeStatus: held.has('LL') ? 'LIKE' : held.has('no') ? 'DISLIKE' : 'INDIFFERENT' } }, b: { subscribeButtonRenderer: { channelId: 'UCSMOQeBJ2RAnuFungnQOxLg', channelName: { simpleText: 'Blender' }, subscribed: held.has('sub') } } });
          if (path.startsWith('like/')) { held.delete('LL'); held.delete('no'); if (path === 'like/like') held.add('LL'); if (path === 'like/dislike') held.add('no'); return ok({}); }
          if (path.startsWith('subscription/')) { path === 'subscription/subscribe' ? held.add('sub') : held.delete('sub'); return ok({}); }
          if (path === 'browse/edit_playlist') { if (b.playlistId === 'PLfull') return ok({ status: 'STATUS_FAILED' }); b.actions[0].addedVideoId ? held.add(b.playlistId) : held.delete(b.playlistId); return ok({ status: 'STATUS_SUCCEEDED' }); }
          if (path === 'playlist/get_add_to_playlist') return ok({ p: names.map(([playlistId, simpleText]) => ({ playlistAddToOptionRenderer: { playlistId, title: { simpleText }, containsSelectedVideos: held.has(playlistId) ? 'ALL' : 'NONE' } })) });
          return ok({}); } })();
        """;

    private static async Task Marks()
    {
        var view = All(window).OfType<YouTubeView>().First();
        ContextMenu menu = null!;
        MenuItem? Row(string name) => menu.Items.OfType<MenuItem>().FirstOrDefault(row => (string)row.Header == name);
        void Ask() { menu = view.MarkMenu("https://www.youtube.com/watch?v=aqz-KE-bpKQ", "Big Buck Bunny"); menu.PlacementTarget = window; menu.Placement = PlacementMode.Center; menu.IsOpen = true; }
        Button At(string name) => (Button)All(window).OfType<PlayerView>().First().FindName(name);
        void Press(string name) => At(name).RaiseEvent(new(ButtonBase.ClickEvent));
        // The first page of YouTube is made for this, and may be slow.
        await Until(() => view.What?.Like is not null, 60, "what he thinks of the video");
        Check((string)At("FollowButton").Content == "Subscribe" && At("FollowButton").IsVisible, "not subscribed yet");
        Press("DislikeButton");
        Press("FollowButton");
        Check(view.What is { Like: "DISLIKE", Channel.On: true } && (string)At("FollowButton").Content == "Subscribed", "a dislike and a subscription");
        await Task.Delay(800);
        await Picture("10 thoughts");
        Press("FollowButton");
        var undo = (Button)window.FindName("UndoButton");
        await Until(() => undo.IsVisible && !view.What!.Channel!.On, 5, "unsubscribed with one click");
        await Picture("10 unsubscribed");
        undo.RaiseEvent(new(ButtonBase.ClickEvent));
        Check(view.What!.Channel!.On, "subscribed again");
        Press("DislikeButton");
        Check(view.What!.Like == "INDIFFERENT", "the dislike taken back");
        await Task.Delay(800);
        Ask();
        // The first page of YouTube is made for this, and may be slow.
        await Until(() => Row("New playlist") is not null, 60, "his playlists on YouTube");
        foreach (var name in new[] { "Liked videos", "Music" }) { Check(!Row(name)!.IsChecked, $"not in {name} yet"); Row(name)!.RaiseEvent(new(MenuItem.ClickEvent)); Check(Row(name)!.IsChecked, $"in {name}"); }
        await Task.Delay(800);
        await Picture("11 marks", menu);
        menu.IsOpen = false;
        Ask();
        await Until(() => Row("Music") is { IsChecked: true } && Row("Liked videos")!.IsChecked && !Row("Watch later")!.IsChecked, 10, "YouTube remembering both");
        Row("Full")!.RaiseEvent(new(MenuItem.ClickEvent));
        await Until(() => Row("Full") is { IsChecked: false } && menu.Items.Count == 7, 10, "a refusal that is told");
        menu.IsOpen = false;
        window.Activate();
    }

    private static async Task YouTube()
    {
        store.Set(store.Settings with { ShowsCaptions = true, Quality = 360 });
        await player.Watch("https://www.youtube.com/watch?v=aircAruvnKk", null);
        Check(player.Failure is null, $"YouTube answers: {player.Failure}");
        await Until(() => player.IsPlaying && player.Time > 9, 60, "YouTube playing");
        Check(player.Height is > 0 and <= 360, $"360p was asked for and {player.Height} came");
        Check(player.Said is not null, "captions");
        await Picture("9 YouTube 360p");
        player.SetQuality(1080);
        await Until(() => player.Height == 1080 && player.IsPlaying, 40, "1080p");
        Check(player.Time > 8, "the same place after the change");
        await Task.Delay(1500);
        await Picture("9 YouTube 1080p");
        player.Stop();

        store.Save("https://www.youtube.com/watch?v=jNQXAC9IVRw", null, null, store.Shared.Format("video-720"));
        store.Save("https://www.youtube.com/watch?v=jNQXAC9IVRw", null, null, store.Shared.Format("audio-mp3"));
        await Until(() => store.Unfinished == 0, 180, "a video and a song saved");
        foreach (var item in store.Items.Where(item => item.Link is not null)) Check(File.Exists(item.File), $"saved: {item.Problem ?? item.File}");
        await Picture("9 saved");
    }

    // Tools

    private static Grid Over() => (Grid)All(window).OfType<PlayerView>().First().FindName("Over");

    private static IEnumerable<DependencyObject> All(DependencyObject from)
    {
        yield return from;
        for (var at = 0; at < VisualTreeHelper.GetChildrenCount(from); at++) foreach (var one in All(VisualTreeHelper.GetChild(from, at))) yield return one;
    }

    private static void Check(bool isTrue, string what)
    {
        if (!isTrue) throw new InvalidOperationException(what);
        Console.WriteLine($"ok   {what}");
    }

    private static async Task Until(Func<bool> done, int seconds, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            if (watch.Elapsed.TotalSeconds > seconds) throw new TimeoutException($"never came: {what}. Now {player.Now?.Title} at {player.Time:F1} of {player.Length:F1}, playing {player.IsPlaying}, waiting {player.IsWaiting}, height {player.Height}, {player.Failure}");
            await Task.Delay(50);
        }
        Console.WriteLine($"ok   {what} ({watch.Elapsed.TotalSeconds:F1} s)");
    }

    private static BitmapSource Draw(FrameworkElement from)
    {
        var all = from is Window whole ? (FrameworkElement)whole.Content : from;
        var picture = new RenderTargetBitmap((int)all.ActualWidth, (int)all.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var ground = new DrawingVisual();
        using (var draw = ground.RenderOpen()) draw.DrawRectangle((from as Control)?.Background, null, new(0, 0, all.ActualWidth, all.ActualHeight));
        picture.Render(ground);
        picture.Render(all);
        return picture;
    }

    private static int Colours(Window from)
    {
        var picture = Draw(from);
        var pixels = new int[picture.PixelWidth * picture.PixelHeight];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return pixels.Distinct().Count();
    }

    private static async Task Picture(string name, FrameworkElement? from = null)
    {
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        var file = new PngBitmapEncoder();
        file.Frames.Add(BitmapFrame.Create(Draw(from ?? window)));
        using var to = File.Create(Path.Combine(pictures, name + ".png"));
        file.Save(to);
    }
}
