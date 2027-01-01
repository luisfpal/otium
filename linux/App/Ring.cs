using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Threading;

namespace Otium;

/// <summary>Something is on its way: it turns, or it fills when it is known how much is here.</summary>
public sealed class Ring : Control
{
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly System.Diagnostics.Stopwatch since = System.Diagnostics.Stopwatch.StartNew();
    private double? part;
    public double? Part { get => part; set { part = value; InvalidateVisual(); } }

    static Ring() => AffectsRender<Ring>(TextElement.ForegroundProperty);

    public Ring()
    {
        IsHitTestVisible = false;
        // It turns only while it is seen, so a quiet window costs nothing.
        clock.Tick += (_, _) => { if (!IsEffectivelyVisible) clock.Stop(); else if (part is null) InvalidateVisual(); };
        DetachedFromVisualTree += (_, _) => clock.Stop();
    }

    public override void Render(DrawingContext context)
    {
        if (part is null && !clock.IsEnabled) clock.Start();
        var (radius, middle) = (Bounds.Width / 2 - 1.5, new Point(Bounds.Width / 2, Bounds.Height / 2));
        if (radius <= 0 || GetValue(TextElement.ForegroundProperty) is not { } ink) return;
        var pen = new Pen(ink, 3, lineCap: PenLineCap.Round);
        if (part is not null) using (context.PushOpacity(0.15)) context.DrawEllipse(null, pen, middle, radius, radius);
        if (part is 0) return;
        if (part >= 1) { context.DrawEllipse(null, pen, middle, radius, radius); return; }
        var (share, start) = (part ?? 0.75, part is null ? since.Elapsed.TotalSeconds / 0.9 * 2 * Math.PI : 0);
        Point At(double angle) => new(middle.X + radius * Math.Sin(angle), middle.Y - radius * Math.Cos(angle));
        var arc = new StreamGeometry();
        using (var draw = arc.Open())
        {
            draw.BeginFigure(At(start), false);
            draw.ArcTo(At(start + share * 2 * Math.PI), new(radius, radius), 0, share > 0.5, SweepDirection.Clockwise);
            draw.EndFigure(false);
        }
        context.DrawGeometry(null, pen, arc);
    }
}
