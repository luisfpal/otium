using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Otium;

/// <summary>Pictures on their way from VLC to the window. VLC writes one while the window reads another.</summary>
public sealed class Frames
{
    private readonly Dispatcher home = Dispatcher.CurrentDispatcher;
    private readonly Lock gate = new();
    private readonly IntPtr[] rooms = new IntPtr[3];
    private int width, height, writing, newest = -1, reading = -1;
    private double point = 1;
    private bool isAsked;

    /// <summary>The picture now, or null before the first one.</summary>
    public WriteableBitmap? Picture { get; private set; }
    /// <summary>There is another bitmap to show, or none.</summary>
    public event Action? Changed;

    /// <param name="point">How wide one point of the picture is for its height.</param>
    public void Prepare(int width, int height, double point)
    {
        lock (gate)
        {
            // The window may still be reading one of the old ones.
            while (reading >= 0) Monitor_Wait();
            for (var at = 0; at < rooms.Length; at++)
            {
                Marshal.FreeHGlobal(rooms[at]);
                rooms[at] = Marshal.AllocHGlobal(width * height * 4);
            }
            (this.width, this.height, this.point, writing, newest) = (width, height, point, 0, -1);
        }
    }

    private void Monitor_Wait() { gate.Exit(); Thread.Sleep(1); gate.Enter(); }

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
        home.BeginInvoke(DispatcherPriority.Render, Draw);
    }

    private void Draw()
    {
        lock (gate)
        {
            isAsked = false;
            if (newest < 0) return;
            reading = newest;
        }
        var isNew = Picture is null || Picture.PixelWidth != width || Picture.PixelHeight != height || Math.Abs(Picture.DpiX - 96 / point) > 0.5;
        if (isNew) Picture = new(width, height, 96 / point, 96, PixelFormats.Bgr32, null);
        Picture!.WritePixels(new Int32Rect(0, 0, width, height), rooms[reading], width * height * 4, width * 4);
        lock (gate) reading = -1;
        if (isNew) Changed?.Invoke();
    }

    public void Clear()
    {
        lock (gate) newest = -1;
        Picture = null;
        Changed?.Invoke();
    }
}
