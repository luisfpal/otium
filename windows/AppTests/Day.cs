using System.Diagnostics;
using System.IO;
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
        await Task.Delay(1500);
        await Picture("1 empty");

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
        player.Skip(1);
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
        if (Environment.GetEnvironmentVariable("OTIUM_LIVE") == "1") await YouTube();

        // Whatever YouTube answers here, the link can be sent. Last, since Windows' own panel stays over the app.
        _ = player.Watch("https://www.youtube.com/watch?v=aqz-KE-bpKQ", "Big Buck Bunny");
        var share = (Button)All(window).OfType<PlayerView>().First().FindName("ShareButton");
        await Until(() => share.IsVisible, 5, "a button to share");
        await Picture("10 share");
        share.RaiseEvent(new(ButtonBase.ClickEvent));
        await Task.Delay(1500);
        Console.WriteLine($"ok   shared{(Clipboard.ContainsText() && Clipboard.GetText().Contains("aqz-KE-bpKQ") ? ", by copying the link" : " with Windows' panel")}");
        player.Stop();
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

    private static BitmapSource Draw(Window from)
    {
        var all = (FrameworkElement)from.Content;
        var picture = new RenderTargetBitmap((int)all.ActualWidth, (int)all.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var ground = new DrawingVisual();
        using (var draw = ground.RenderOpen()) draw.DrawRectangle(from.Background, null, new(0, 0, all.ActualWidth, all.ActualHeight));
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

    private static async Task Picture(string name, Window? from = null)
    {
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        var file = new PngBitmapEncoder();
        file.Frames.Add(BitmapFrame.Create(Draw(from ?? window)));
        using var to = File.Create(Path.Combine(pictures, name + ".png"));
        file.Save(to);
    }
}
