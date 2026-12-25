using System.Windows;
using System.Windows.Interop;
using Windows.Media;

namespace Otium;

/// <summary>The keys of the keyboard and headphones, and Windows' own panel of what plays.</summary>
public sealed class SystemControls
{
    private readonly Player player;
    private SystemMediaTransportControls? controls;
    private Now? shown;

    public SystemControls(Window window, Player player)
    {
        this.player = player;
        window.SourceInitialized += (_, _) => Start(window);
    }

    private void Start(Window window)
    {
        // Editions of Windows without media features have no such panel.
        try { controls = SystemMediaTransportControlsInterop.GetForWindow(new WindowInteropHelper(window).Handle); }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or TypeLoadException or InvalidCastException or TypeInitializationException) { return; }
        controls.IsPlayEnabled = controls.IsPauseEnabled = true;
        controls.ButtonPressed += (_, e) => window.Dispatcher.BeginInvoke(() => Pressed(e.Button));
        player.Changed += Show;
        Show();
    }

    private void Pressed(SystemMediaTransportControlsButton button)
    {
        switch (button)
        {
            case SystemMediaTransportControlsButton.Play: player.Play(); break;
            case SystemMediaTransportControlsButton.Pause: player.Pause(); break;
            case SystemMediaTransportControlsButton.Next: player.Next(); break;
            case SystemMediaTransportControlsButton.Previous: player.Previous(); break;
        }
    }

    private void Show()
    {
        controls!.IsEnabled = player.Now is not null;
        controls.PlaybackStatus = player.Now is null ? MediaPlaybackStatus.Closed : player.IsPlaying ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused;
        controls.IsNextEnabled = player.HasNext;
        controls.IsPreviousEnabled = player.Now is not null;
        if (player.Now is not { } now || now == shown) return;
        shown = now;
        var display = controls.DisplayUpdater;
        display.Type = MediaPlaybackType.Music;
        (display.MusicProperties.Title, display.MusicProperties.Artist) = (now.Title, now.Channel ?? "");
        display.Update();
    }
}
