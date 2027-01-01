using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Otium;

/// <summary>Pictures on their way from VLC to the window. VLC writes one while the window reads another.</summary>
public sealed class Frames
{
    private readonly object gate = new();
    private readonly IntPtr[] rooms = new IntPtr[3];
    private int width, height, writing, newest = -1, reading = -1;
    private double point = 1;
    private bool isAsked;

    /// <summary>The picture now, or null before the first one.</summary>
    public WriteableBitmap? Picture { get; private set; }
    /// <summary>There is another bitmap to show, or none.</summary>
    public event Action? Changed;
    /// <summary>The bitmap has new contents.</summary>
    public event Action? Drawn;

    /// <param name="point">How wide one point of the picture is for its height.</param>
    public void Prepare(int width, int height, double point)
    {
        lock (gate)
        {
            // The window may still be reading one of the old ones.
            while (reading >= 0) Monitor.Wait(gate);
            for (var at = 0; at < rooms.Length; at++)
            {
                Marshal.FreeHGlobal(rooms[at]);
                rooms[at] = Marshal.AllocHGlobal(width * height * 4);
            }
            (this.width, this.height, this.point, writing, newest) = (width, height, point, 0, -1);
        }
    }

    /// <summary>Where the next picture goes.</summary>
    public IntPtr Next()
    {
        lock (gate)
        {
            writing = Enumerable.Range(0, rooms.Length).First(at => at != newest && at != reading);
            return rooms[writing];
        }
    }

    public void Show()
    {
        lock (gate)
        {
            newest = writing;
            if (isAsked) return;
            isAsked = true;
        }
        Dispatcher.UIThread.Post(Draw, DispatcherPriority.Render);
    }

    private unsafe void Draw()
    {
        int wide, tall; double shape;
        lock (gate)
        {
            isAsked = false;
            if (newest < 0) return;
            (reading, wide, tall, shape) = (newest, width, height, point);
        }
        var dots = new Vector(96 / shape, 96);
        var isNew = Picture is null || Picture.PixelSize != new PixelSize(wide, tall) || Math.Abs(Picture.Dpi.X - dots.X) > 0.5;
        if (isNew) Picture = new(new(wide, tall), dots, PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var to = Picture!.Lock())
            for (var row = 0; row < tall; row++) Buffer.MemoryCopy((byte*)rooms[reading] + row * (long)wide * 4, (byte*)to.Address + row * (long)to.RowBytes, to.RowBytes, wide * 4L);
        lock (gate) { reading = -1; Monitor.PulseAll(gate); }
        if (isNew) Changed?.Invoke();
        Drawn?.Invoke();
    }

    public void Clear()
    {
        lock (gate) newest = -1;
        Picture = null;
        Changed?.Invoke();
    }

    /// <summary>Shows the film in an image for as long as that is on a screen.</summary>
    public void Fill(Image image)
    {
        void Fresh() => image.Source = Picture;
        void Again() => image.InvalidateVisual();
        image.AttachedToVisualTree += (_, _) => { Changed += Fresh; Drawn += Again; Fresh(); };
        image.DetachedFromVisualTree += (_, _) => { Changed -= Fresh; Drawn -= Again; };
    }
}
