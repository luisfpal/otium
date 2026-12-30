using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Otium;

/// <summary>Something is on its way: it turns, or it fills when it is known how much is here.</summary>
public sealed class Ring : FrameworkElement
{
    private readonly RotateTransform turn = new();
    private double? part;
    public double? Part { get => part; set { part = value; Turn(); InvalidateVisual(); } }

    public Ring()
    {
        (RenderTransform, RenderTransformOrigin, IsHitTestVisible) = (turn, new(0.5, 0.5), false);
        // It turns only while it is seen, so a quiet window costs nothing.
        IsVisibleChanged += (_, _) => Turn();
    }

    private void Turn() => turn.BeginAnimation(RotateTransform.AngleProperty, IsVisible && part is null ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever } : null);

    protected override void OnRender(DrawingContext context)
    {
        var (radius, middle) = (ActualWidth / 2 - 1.5, new Point(ActualWidth / 2, ActualHeight / 2));
        if (radius <= 0) return;
        var pen = new Pen((Brush)GetValue(TextElement.ForegroundProperty), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (part is not null) { var pale = pen.Brush.CloneCurrentValue(); pale.Opacity = 0.15; context.DrawEllipse(null, new(pale, 3), middle, radius, radius); }
        if (part is 0) return;
        if (part >= 1) { context.DrawEllipse(null, pen, middle, radius, radius); return; }
        var (share, angle) = (part ?? 0.75, (part ?? 0.75) * 2 * Math.PI);
        var arc = new StreamGeometry();
        using (var draw = arc.Open())
        {
            draw.BeginFigure(new(middle.X, middle.Y - radius), false, false);
            draw.ArcTo(new(middle.X + radius * Math.Sin(angle), middle.Y - radius * Math.Cos(angle)), new(radius, radius), 0, share > 0.5, SweepDirection.Clockwise, true, false);
        }
        context.DrawGeometry(null, pen, arc);
    }
}
