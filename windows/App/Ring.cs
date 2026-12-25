using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Otium;

/// <summary>Something is on its way.</summary>
public sealed class Ring : FrameworkElement
{
    private readonly RotateTransform turn = new();

    public Ring()
    {
        (RenderTransform, RenderTransformOrigin, IsHitTestVisible) = (turn, new(0.5, 0.5), false);
        // It turns only while it is seen, so a quiet window costs nothing.
        IsVisibleChanged += (_, _) => turn.BeginAnimation(RotateTransform.AngleProperty, IsVisible ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever } : null);
    }

    protected override void OnRender(DrawingContext context)
    {
        var (radius, middle) = (ActualWidth / 2 - 1.5, new Point(ActualWidth / 2, ActualHeight / 2));
        if (radius <= 0) return;
        var arc = new StreamGeometry();
        using (var draw = arc.Open())
        {
            draw.BeginFigure(new(middle.X, middle.Y - radius), false, false);
            draw.ArcTo(new(middle.X - radius, middle.Y), new(radius, radius), 0, true, SweepDirection.Clockwise, true, false);
        }
        context.DrawGeometry(null, new((Brush)GetValue(TextElement.ForegroundProperty), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc);
    }
}
