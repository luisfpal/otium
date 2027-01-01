using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using LibVLCSharp.Shared;

namespace Otium;

/// <summary>VLC's own library, which plays everything. It draws into memory, so the picture is an ordinary part of the window and the buttons lie over it.</summary>
public sealed class VlcBackend : IBackend, IDisposable
{
    /// <summary>No screen needs more, and every row is copied once.</summary>
    private const uint Tallest = 2160;
    private readonly BlockingCollection<Action> work = [];
    private readonly Thread worker;
    private readonly LibVLC vlc;
    private readonly MediaPlayer player;
    // VLC keeps only the addresses of these, so they must stay alive here.
    private readonly MediaPlayer.LibVLCVideoFormatCb format;
    private readonly MediaPlayer.LibVLCVideoCleanupCb cleanup;
    private readonly MediaPlayer.LibVLCVideoLockCb fill;
    private readonly MediaPlayer.LibVLCVideoDisplayCb display;
    private volatile int turn;
    private string address = "";
    private double speed = 1, waitingSeek;
    private int quality;
    private bool hasEnded;
    private string? list;
    private Media? media;
    private volatile IReadOnlyList<(int, int)> sizes = [];
    private volatile IReadOnlyList<Choice> choices = [];

    public event Action<Report>? Reported;
    public Frames Frames { get; } = new();

    public VlcBackend()
    {
        // Linux names the library after its version, and only people who build with it have the plain name.
        NativeLibrary.SetDllImportResolver(typeof(LibVLC).Assembly, (name, _, _) => NativeLibrary.TryLoad(name == "libvlc" ? "libvlc.so.5" : name, out var found) ? found : 0);
        LibVLCSharp.Shared.Core.Initialize();
        vlc = new("--no-video-title-show", "--no-osd", "--no-lua", "--quiet", "--sub-autodetect-file");
        player = new(vlc) { EnableHardwareDecoding = true };
        (format, cleanup, fill, display) = (Format, (ref IntPtr _) => { }, Fill, (_, _) => Frames.Show());
        player.SetVideoFormatCallbacks(format, cleanup);
        player.SetVideoCallbacks(fill, null, display);
        player.TimeChanged += (_, now) => Tell(new Report.Time(now.Time / 1000.0));
        player.LengthChanged += (_, now) => Tell(new Report.Length(now.Length / 1000.0));
        player.Playing += (_, _) => { Tell(new Report.Playing(true)); LearnChoices(); };
        player.Paused += (_, _) => Tell(new Report.Playing(false));
        player.Buffering += (_, now) => Tell(new Report.Waiting(now.Cache < 100));
        player.EndReached += (_, _) => Tell(new Report.Ended());
        player.EncounteredError += (_, _) => Tell(new Report.Refused());
        player.ESAdded += (_, _) => LearnChoices();
        player.ESSelected += (_, _) => LearnChoices();
        worker = new(() => { foreach (var act in work.GetConsumingEnumerable()) act(); }) { IsBackground = true, Name = "VLC" };
        worker.Start();
    }

    /// <summary>VLC may take its time to let go of a stream, and must never be called from its own threads.</summary>
    private void Do(Action act) { if (!work.IsAddingCompleted) work.Add(act); }

    /// <summary>What an older video still had to say is left out.</summary>
    private void Tell(Report report)
    {
        var from = turn;
        Dispatcher.UIThread.Post(() =>
        {
            if (from != turn) return;
            if (report is Report.Ended) hasEnded = true;
            Reported?.Invoke(report);
        });
    }

    private uint Format(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
    {
        var shapes = (media?.Tracks ?? []).Where(track => track.TrackType == TrackType.Video).Select(track => track.Data.Video).ToList();
        var (wide, tall) = Master.RealSize(((int)width, (int)height), [.. shapes.Select(shape => ((int)shape.Width, (int)shape.Height)), .. sizes]);
        (width, height) = ((uint)wide, (uint)tall);
        Tell(new Report.Picture(tall));
        // Old films have points that are not square.
        var point = shapes.Where(shape => shape.SarNum > 0 && shape.SarDen > 0).Select(shape => (double)shape.SarNum / shape.SarDen).FirstOrDefault(1);
        if (height > Tallest) (width, height) = (width * Tallest / height & ~1u, Tallest);
        Marshal.Copy("RV32"u8.ToArray(), 0, chroma, 4);
        (pitches, lines) = (width * 4, height);
        Frames.Prepare((int)width, (int)height, point);
        return 1;
    }

    private IntPtr Fill(IntPtr opaque, IntPtr planes)
    {
        Marshal.WriteIntPtr(planes, Frames.Next());
        return IntPtr.Zero;
    }

    public void Open(string where, double at, double speed, int quality)
    {
        (address, this.speed, this.quality, hasEnded) = (where, speed, quality, false);
        var mine = ++turn;
        choices = [];
        Do(() =>
        {
            if (mine != turn) return;
            ForgetList();
            sizes = [];
            var from = where.Contains("/hls_") ? list = Fit(where, quality) ?? where : where;
            media?.Dispose();
            media = new Media(vlc, from, from.StartsWith("http") ? FromType.FromLocation : FromType.FromPath);
            if (at > 0) media.AddOption(FormattableString.Invariant($":start-time={at:F2}"));
            media.AddOption(":network-caching=1500");
            player.Play(media);
            player.SetRate((float)speed);
        });
    }

    /// <summary>YouTube's list of streams in a file that VLC understands, or null when it did not come.</summary>
    private string? Fit(string address, int quality)
    {
        try
        {
            var file = Path.Combine(Path.GetTempPath(), $"otium-{Guid.NewGuid():N}.m3u8");
            var master = Net.Client.GetStringAsync(address).GetAwaiter().GetResult();
            sizes = Master.Sizes(master);
            File.WriteAllText(file, Master.Fit(master, quality));
            return file;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException) { return null; }
    }

    private void ForgetList()
    {
        if (list is not null && !list.StartsWith("http")) File.Delete(list);
        list = null;
    }

    public void Close()
    {
        turn++;
        choices = [];
        Frames.Clear();
        Do(() => { player.Stop(); ForgetList(); });
    }

    public void Play()
    {
        // VLC forgets a file at its end.
        if (hasEnded) Open(address, waitingSeek, speed, quality); else Do(() => player.SetPause(false));
    }

    public void Pause() { if (!hasEnded) Do(() => player.SetPause(true)); }

    public void Seek(double seconds)
    {
        waitingSeek = seconds;
        if (!hasEnded) Do(() => player.Time = (long)(seconds * 1000));
    }

    public void SetSpeed(double speed)
    {
        this.speed = speed;
        Do(() => player.SetRate((float)speed));
    }

    public void SetVolume(double volume) => Do(() => player.Volume = (int)Math.Round(volume));

    public IReadOnlyList<Choice> Choices() => choices;

    private void LearnChoices() => Do(() =>
    {
        var (sound, words) = (player.AudioTrack, player.Spu);
        List<Choice> found =
        [
            .. player.AudioTrackDescription.Where(one => one.Id >= 0).Select(one => new Choice(ChoiceKind.Sound, $"{one.Id}", one.Name, one.Id == sound)),
            .. player.SpuDescription.Where(one => one.Id >= 0).Select(one => new Choice(ChoiceKind.Words, $"{one.Id}", one.Name, one.Id == words)),
        ];
        if (found.SequenceEqual(choices)) return;
        choices = found;
        Tell(new Report.Choices());
    });

    public void Choose(string? id, ChoiceKind kind)
    {
        Do(() =>
        {
            var track = id is null ? -1 : int.Parse(id);
            if (kind == ChoiceKind.Sound) player.SetAudioTrack(track); else player.SetSpu(track);
        });
        LearnChoices();
    }

    public void AddSubtitles(string file) => Do(() => player.AddSlave(MediaSlaveType.Subtitle, new Uri(file).AbsoluteUri, true));

    public void Dispose()
    {
        turn++;
        Do(() => { player.Stop(); ForgetList(); player.Dispose(); media?.Dispose(); vlc.Dispose(); });
        work.CompleteAdding();
        worker.Join(TimeSpan.FromSeconds(3));
    }
}
