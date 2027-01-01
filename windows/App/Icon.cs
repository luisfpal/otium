using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Xml.Linq;

namespace Otium;

/// <summary>An icon from the set all the apps share, in the colour of the text around it.</summary>
public sealed class Icon : FrameworkElement
{
    private sealed record Drawing(double Side, List<(Geometry Shape, bool IsFilled, double Stroke)> Parts);
    private static readonly Dictionary<string, Drawing> Known = [];

    public static readonly DependencyProperty NameOfProperty = DependencyProperty.Register(nameof(Is), typeof(string), typeof(Icon), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(nameof(Size), typeof(double), typeof(Icon), new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    static Icon() => TextElement.ForegroundProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Written inside the arrow that jumps so many seconds.</summary>
    public static readonly DependencyProperty NumberProperty = DependencyProperty.Register(nameof(Number), typeof(int), typeof(Icon), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
    public int Number { get => (int)GetValue(NumberProperty); set => SetValue(NumberProperty, value); }

    public string Is { get => (string)GetValue(NameOfProperty); set => SetValue(NameOfProperty, value); }
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    protected override Size MeasureOverride(Size room) => new(Size, Size);

    protected override void OnRender(DrawingContext context)
    {
        if (Is.Length == 0) return;
        var drawing = Read(Is);
        var ink = (Brush)GetValue(TextElement.ForegroundProperty);
        context.PushTransform(new ScaleTransform(Size / drawing.Side, Size / drawing.Side));
        foreach (var (shape, isFilled, stroke) in drawing.Parts)
        {
            var pen = stroke > 0 ? new Pen(ink, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round } : null;
            context.DrawGeometry(isFilled ? ink : null, pen, shape);
        }
        context.Pop();
        if (Number == 0) return;
        var text = new FormattedText($"{Number}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), Size * 0.3, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        context.DrawText(text, new(Size / 2 - text.Width / 2, Size * 520 / 960 - text.Height / 2));
    }

    private static Drawing Read(string name)
    {
        if (Known.TryGetValue(name, out var known)) return known;
        XNamespace android = "http://schemas.android.com/apk/res/android";
        using var file = typeof(Icon).Assembly.GetManifestResourceStream("ic_" + name) ?? throw new ArgumentException($"There is no icon ic_{name}.xml among the Android drawables");
        var root = XDocument.Load(file).Root!;
        static double Number(XAttribute? value) => value is null ? 0 : double.Parse(value.Value, CultureInfo.InvariantCulture);
        var parts = root.Descendants("path").Select(path =>
        {
            var shape = Geometry.Parse((path.Attribute(android + "fillType")?.Value == "evenOdd" ? "F0 " : "F1 ") + path.Attribute(android + "pathData")!.Value);
            shape.Freeze();
            var fill = path.Attribute(android + "fillColor")?.Value;
            return (shape, fill is not null && !fill.EndsWith("transparent"), path.Attribute(android + "strokeColor") is null ? 0 : Number(path.Attribute(android + "strokeWidth")));
        }).ToList();
        return Known[name] = new(Number(root.Attribute(android + "viewportWidth")), parts);
    }
}
