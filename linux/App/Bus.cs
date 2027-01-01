using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace Otium;

/// <summary>What the desktop knows of the player: the keys of the keyboard and headphones, its panel of what plays, and that the screen stays on during a film.</summary>
public sealed class Bus : IPathMethodHandler, IDisposable
{
    private const string Root = "org.mpris.MediaPlayer2", Playing = "org.mpris.MediaPlayer2.Player", Properties = "org.freedesktop.DBus.Properties";
    private readonly Window window;
    private readonly Player player;
    private DBusConnection? line;
    private (Now?, bool, bool, double) shown;
    private bool isAwake;
    private uint? awake;

    public Bus(Window window, Player player)
    {
        (this.window, this.player) = (window, player);
        _ = Start();
    }

    public string Path => "/org/mpris/MediaPlayer2";
    public bool HandlesChildPaths => false;

    private async Task Start()
    {
        try
        {
            if (DBusAddress.Session is not { } address) return;
            var made = new DBusConnection(address);
            await made.ConnectAsync();
            made.AddMethodHandler(this);
            // A second Otium, as in a test, has the name with its number.
            await made.RequestNameAsync($"{Root}.otium{(Environment.GetEnvironmentVariable("OTIUM_HOME") is null ? "" : $".instance{Environment.ProcessId}")}");
            line = made;
            if (isAwake) { isAwake = false; KeepAwake(true); }
            Show();
        }
        catch (Exception error) when (error is DBusExceptionBase or IOException or InvalidOperationException) { Trace.WriteLine(error); }
    }

    public void Dispose() => line?.Dispose();

    private string Status => player.Now is null ? "Stopped" : player.IsPlaying ? "Playing" : "Paused";
    private static VariantValue Micros(double seconds) => (long)(double.IsFinite(seconds) ? seconds * 1_000_000 : 0);

    private VariantValue About()
    {
        var about = new Dict<string, VariantValue> { ["mpris:trackid"] = new ObjectPath(player.Now is null ? "/org/mpris/MediaPlayer2/TrackList/NoTrack" : "/io/github/luisfpal/otium/now") };
        if (player.Now is { } now)
        {
            about["xesam:title"] = now.Title;
            if (!string.IsNullOrEmpty(now.Channel)) about["xesam:artist"] = VariantValue.Array(new[] { now.Channel! });
            if (player.Length > 0) about["mpris:length"] = Micros(player.Length);
        }
        return about.AsVariantValue();
    }

    private Dictionary<string, VariantValue> All(string of) => of == Root
        ? new() { ["CanQuit"] = true, ["CanRaise"] = true, ["HasTrackList"] = false, ["Identity"] = "Otium", ["DesktopEntry"] = "otium", ["SupportedUriSchemes"] = VariantValue.Array(Array.Empty<string>()), ["SupportedMimeTypes"] = VariantValue.Array(Array.Empty<string>()) }
        : new()
        {
            ["PlaybackStatus"] = Status, ["Rate"] = player.Speed, ["MinimumRate"] = Player.Slowest, ["MaximumRate"] = Player.Fastest, ["Volume"] = player.Volume / 100, ["Position"] = Micros(player.Time), ["Metadata"] = About(),
            ["CanGoNext"] = player.HasNext, ["CanGoPrevious"] = player.Now is not null, ["CanPlay"] = player.Now is not null, ["CanPause"] = player.Now is not null, ["CanSeek"] = player.Now is not null && !player.IsLive, ["CanControl"] = true,
        };

    /// <summary>Tells the desktop when something of it changed.</summary>
    public void Show()
    {
        var now = (player.Now, player.IsPlaying, player.HasNext, Math.Round(player.Length));
        if (line is null || now == shown) return;
        shown = now;
        var changed = All(Playing);
        changed.Remove("Position");
        using var writer = line.GetMessageWriter();
        writer.WriteSignalHeader(null, Path, Properties, "PropertiesChanged", "sa{sv}as");
        writer.WriteString(Playing);
        writer.WriteDictionary(changed);
        writer.WriteArray(Array.Empty<string>());
        line.TrySendMessage(writer.CreateMessage());
    }

    public async ValueTask HandleMethodAsync(MethodContext context)
    {
        if (!Dispatcher.UIThread.CheckAccess()) { await Dispatcher.UIThread.InvokeAsync(() => Answer(context)); return; }
        Answer(context);
    }

    private void Answer(MethodContext context)
    {
        var reader = context.Request.GetBodyReader();
        void Done() { using var writer = context.CreateReplyWriter(null); context.Reply(writer.CreateMessage()); }
        switch (context.Request.InterfaceAsString, context.Request.MemberAsString)
        {
            case (Properties, "GetAll"): { var all = All(reader.ReadString()); using var writer = context.CreateReplyWriter("a{sv}"); writer.WriteDictionary(all); context.Reply(writer.CreateMessage()); return; }
            case (Properties, "Get"):
            {
                if (!All(reader.ReadString()).TryGetValue(reader.ReadString(), out var one)) { context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", "There is no such property"); return; }
                using var writer = context.CreateReplyWriter("v");
                writer.WriteVariant(one);
                context.Reply(writer.CreateMessage());
                return;
            }
            case (Properties, "Set"):
            {
                reader.ReadString();
                var what = reader.ReadString();
                var to = reader.ReadVariantValue();
                if (what == "Volume") player.SetVolume((int)Math.Round(to.GetDouble() * 100)); else if (what == "Rate") player.SetSpeed(to.GetDouble());
                break;
            }
            case (Root, "Raise"): window.Activate(); break;
            case (Root, "Quit"): Done(); window.Close(); return;
            case (Playing, "PlayPause"): player.Toggle(); break;
            case (Playing, "Play"): player.Play(); break;
            case (Playing, "Pause"): player.Pause(); break;
            case (Playing, "Stop"): player.Stop(); break;
            case (Playing, "Next"): player.Next(); break;
            case (Playing, "Previous"): player.Previous(); break;
            case (Playing, "Seek"): player.Seek(player.Time + reader.ReadInt64() / 1e6); break;
            case (Playing, "SetPosition"): reader.ReadObjectPath(); player.Seek(reader.ReadInt64() / 1e6); break;
            default: context.ReplyUnknownMethodError(); return;
        }
        Done();
    }

    /// <summary>The screen does not go dark during a film.</summary>
    public async void KeepAwake(bool on)
    {
        if (on == isAwake) return;
        isAwake = on;
        if (line is null) return;
        const string saver = "org.freedesktop.ScreenSaver", at = "/org/freedesktop/ScreenSaver";
        try
        {
            if (on)
            {
                var number = await line.CallMethodAsync(Ask("Inhibit", "ss", (ref MessageWriter writer) => { writer.WriteString("Otium"); writer.WriteString("A film is playing"); }), (Message message, object? _) => message.GetBodyReader().ReadUInt32());
                if (isAwake) awake = number; else await Release(number);
            }
            else if (awake is { } held) { awake = null; await Release(held); }
        }
        // A desktop without a screen saver has nothing to hold back.
        catch (DBusExceptionBase error) { Trace.WriteLine(error); }

        Task Release(uint number) => line.CallMethodAsync(Ask("UnInhibit", "u", (ref MessageWriter writer) => writer.WriteUInt32(number)));
        MessageBuffer Ask(string member, string shape, Write write)
        {
            var writer = line.GetMessageWriter();
            writer.WriteMethodCallHeader(saver, at, saver, member, shape);
            write(ref writer);
            var message = writer.CreateMessage();
            writer.Dispose();
            return message;
        }
    }
    private delegate void Write(ref MessageWriter writer);
}
