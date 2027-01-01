using System.IO.Pipes;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Otium;

/// <summary>One copy of the app. A second one hands over what it was opened with and leaves.</summary>
public sealed class App : Application
{
    /// <summary>Another folder keeps a test away from his own things.</summary>
    private static readonly string? Apart = Environment.GetEnvironmentVariable("OTIUM_HOME");
    private static readonly string State = Apart ?? Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Otium");
    /// <summary>Also where it is not there yet, as for someone new on this computer.</summary>
    private static string Folder(Environment.SpecialFolder which) => Environment.GetFolderPath(which, Environment.SpecialFolderOption.DoNotVerify);
    private static string Door => Path.Combine(State, "door");
    private static string[] opened = [];

    [STAThread]
    public static void Main(string[] with)
    {
        opened = with;
        Directory.CreateDirectory(State);
        // What is his is for nobody else on this computer.
        File.SetUnixFileMode(State, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        FileStream only;
        try { only = new(Path.Combine(State, "only"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { Hand(with); return; }
        using (only) Build().StartWithClassicDesktopLifetime(with);
    }

    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().With(new X11PlatformOptions { WmClass = "otium" });

    private static void Hand(string[] with)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Door, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(3000);
            using var writer = new StreamWriter(pipe);
            foreach (var one in with) writer.WriteLine(Path.Exists(one) ? Path.GetFullPath(one) : one);
        }
        catch (Exception error) when (error is TimeoutException or IOException or UnauthorizedAccessException) { }
    }

    public override void Initialize()
    {
        Name = "Otium";
        RequestedThemeVariant = ThemeVariant.Default;
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://Otium/")) { Source = new("avares://Otium/Look.axaml") });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = (Live = Begin(opened)).Window;
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>What a test holds on to.</summary>
    public static (MainWindow Window, Store Store, Player Player) Live { get; private set; }

    private static (MainWindow, Store, Player) Begin(string[] opened)
    {
        var here = AppContext.BaseDirectory;
        string Mine(Environment.SpecialFolder folder) => Apart is { } home ? Path.Combine(home, folder.ToString()) : Path.Combine(Folder(folder), "Otium");
        Open(Path.Combine(here, "shared"));
        var tools = new Tools(Path.Combine(here, "tools", "qjs"), "/usr/bin/ffmpeg");
        var shared = new Shared(Path.Combine(here, "shared"));
        // One thing that went wrong never takes the music with it. What it was is written down beside his list.
        Dispatcher.UIThread.UnhandledException += (_, wrong) =>
        {
            wrong.Handled = true;
            Console.Error.WriteLine(wrong.Exception);
            try { File.AppendAllText(Path.Combine(State, "problems.txt"), $"{DateTime.Now:s} {wrong.Exception}\n\n"); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        };
        var engine = new EngineUpdate(Path.Combine(here, "tools", "yt-dlp", "yt-dlp_linux"), File.ReadAllText(Path.Combine(here, "tools", "yt-dlp", "VERSION")).Trim(), Path.Combine(State, "engines"));
        var store = new Store(State, shared, new(tools, shared, engine), engine, new(Mine(Environment.SpecialFolder.MyVideos), Mine(Environment.SpecialFolder.MyMusic)));
        Choose(store.Settings.Language);
        var backend = new VlcBackend();
        var player = new Player(store, backend, Path.Combine(State, "places.json"));
        var news = new AppUpdate(Path.Combine(here, "shared"), typeof(App).Assembly.GetName().Version!.ToString(3), Path.Combine(State, "update"));
        var window = new MainWindow(store, player, backend.Frames, new(Path.Combine(State, "covers"), tools.Ffmpeg), new(State, shared.Page), news);
        window.Closed += (_, _) => { player.KeepPlace(); backend.Dispose(); news.Finish(window.OpensAgain); };
        window.Opened += (_, _) => { window.Open(opened); _ = Listen(window); _ = store.Start(); _ = news.Start(); };
        return (window, store, player);
    }

    private static async Task Listen(MainWindow window)
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(Door, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                using var reader = new StreamReader(pipe);
                window.Open((await reader.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
            // Someone hung up in the middle.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { await Task.Delay(1000); }
        }
    }
}
