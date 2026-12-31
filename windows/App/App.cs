using System.IO;
using System.IO.Pipes;
using System.Windows;
using Microsoft.Win32;

namespace Otium;

/// <summary>One copy of the app. A second one hands over what it was opened with and leaves.</summary>
public sealed class App : Application
{
    private const string Door = "Otium.open";

    [STAThread]
    public static void Main(string[] opened)
    {
        using var only = new Mutex(true, "Otium.only", out var isFirst);
        if (!isFirst) { Hand(opened); return; }
        var app = new App();
        app.Begin(opened);
        app.Run();
    }

    private static void Hand(string[] opened)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Door, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(3000);
            using var writer = new StreamWriter(pipe);
            foreach (var one in opened) writer.WriteLine(Path.Exists(one) ? Path.GetFullPath(one) : one);
        }
        catch (Exception error) when (error is TimeoutException or IOException or UnauthorizedAccessException) { }
    }

    public (MainWindow, Store, Player) Begin(string[] opened)
    {
        Resources.MergedDictionaries.Add(new() { Source = new("pack://application:,,,/Otium;component/Look.xaml") });
#pragma warning disable WPF0001 // Windows 11's own menus and scroll bars, light and dark.
        ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        Look.Follow(Resources);
        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(() => { Look.Follow(Resources); foreach (Window window in Windows) Look.Dress(window); });
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(Dispatcher));

        var here = AppContext.BaseDirectory;
        // Another folder keeps a test away from his own things.
        var state = Environment.GetEnvironmentVariable("OTIUM_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Otium");
        string Mine(Environment.SpecialFolder folder) => Environment.GetEnvironmentVariable("OTIUM_HOME") is { } home ? Path.Combine(home, folder.ToString()) : Path.Combine(Environment.GetFolderPath(folder), "Otium");
        Open(Path.Combine(here, "shared"));
        var tools = new Tools(Path.Combine(here, "tools", "qjs.exe"), Path.Combine(here, "tools", "ffmpeg.exe"));
        var shared = new Shared(Path.Combine(here, "shared"));
        // One thing that went wrong never takes the music with it. What it was is written down beside his list.
        DispatcherUnhandledException += (_, wrong) =>
        {
            wrong.Handled = true;
            try { Directory.CreateDirectory(state); File.AppendAllText(Path.Combine(state, "problems.txt"), $"{DateTime.Now:s} {wrong.Exception}\n\n"); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        };
        var update = new EngineUpdate(Path.Combine(here, "tools", "yt-dlp", "yt-dlp.exe"), File.ReadAllText(Path.Combine(here, "tools", "yt-dlp", "VERSION")).Trim(), Path.Combine(state, "engines"));
        var store = new Store(state, shared, new(tools, shared, update), update, new(Mine(Environment.SpecialFolder.MyVideos), Mine(Environment.SpecialFolder.MyMusic)));
        Choose(store.Settings.Language);
        var backend = new VlcBackend();
        var player = new Player(store, backend, Path.Combine(state, "places.json"));
        // Any key or move of the mouse counts, also in another program.
        var touched = player.Quiet;
        player.Quiet = () => Math.Min(touched(), Untouched());
        var news = new AppUpdate(Path.Combine(here, "shared"), typeof(App).Assembly.GetName().Version!.ToString(3), Path.Combine(state, "update"));
        var isEnding = false;
        var window = new MainWindow(store, player, backend.Frames, new(Path.Combine(state, "covers"), tools.Ffmpeg), new(state, shared.Page), news);
        window.Closed += (_, _) => { player.KeepPlace(); backend.Dispose(); if (!isEnding) news.Finish(window.OpensAgain); Shutdown(); };
        // No time to install while Windows itself goes down.
        SessionEnding += (_, _) => { isEnding = true; player.KeepPlace(); };
        window.Show();
        window.Open(opened);
        _ = Listen(window);
        _ = store.Start();
        _ = news.Start();
        return (window, store, player);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct LastInput { public uint Size, Time; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput last);

    /// <summary>Seconds since he touched the computer.</summary>
    private static double Untouched()
    {
        var last = new LastInput { Size = 8 };
        return GetLastInputInfo(ref last) ? unchecked((uint)Environment.TickCount - last.Time) / 1000.0 : double.MaxValue;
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
            // Someone hung up in the middle, or an older copy still holds the door.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { await Task.Delay(1000); }
        }
    }
}
