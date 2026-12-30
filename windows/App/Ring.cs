using System.Windows;
using System.Windows.Media;

namespace Otium;

/// <summary>A circle that fills as something arrives.</summary>
public sealed class Ring : FrameworkElement
{
    private const double Thick = 3;
    private double part;
    public double Part { get => part; set { part = Math.Clamp(value, 0, 1); InvalidateVisual(); } }

    protected override void OnRender(DrawingContext drawing)
    {
        var (centre, radius) = (new Point(ActualWidth / 2, ActualHeight / 2), (Math.Min(ActualWidth, ActualHeight) - Thick) / 2);
        if (radius <= 0) return;
        drawing.DrawEllipse(null, new Pen((Brush)FindResource("Fill"), Thick), centre, radius, radius);
        if (part <= 0) return;
        var pen = new Pen((Brush)FindResource("Accent"), Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (part >= 1) { drawing.DrawEllipse(null, pen, centre, radius, radius); return; }
        Point At(double turn) => new(centre.X + radius * Math.Sin(turn * 2 * Math.PI), centre.Y - radius * Math.Cos(turn * 2 * Math.PI));
        var arc = new StreamGeometry();
        using (var line = arc.Open()) { line.BeginFigure(At(0), false, false); line.ArcTo(At(part), new Size(radius, radius), 0, part > 0.5, SweepDirection.Clockwise, true, false); }
        drawing.DrawGeometry(null, pen, arc);
    }
}
