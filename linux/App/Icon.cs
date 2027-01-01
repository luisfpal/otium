using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Otium;

/// <summary>An icon from the set all the apps share, in the colour of the text around it.</summary>
public sealed class Icon : Control
{
    private sealed record Drawing(double Side, List<(Geometry Shape, bool IsFilled, double Stroke)> Parts);
    private static readonly Dictionary<string, Drawing> Known = [];

    public static readonly StyledProperty<string> IsProperty = AvaloniaProperty.Register<Icon, string>(nameof(Is), "");
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<Icon, double>(nameof(Size), 20);
    /// <summary>Written inside the arrow that jumps so many seconds.</summary>
    public static readonly StyledProperty<int> NumberProperty = AvaloniaProperty.Register<Icon, int>(nameof(Number));

    static Icon()
    {
        AffectsRender<Icon>(IsProperty, NumberProperty, TextElement.ForegroundProperty);
        AffectsMeasure<Icon>(SizeProperty);
    }

    public string Is { get => GetValue(IsProperty); set => SetValue(IsProperty, value); }
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public int Number { get => GetValue(NumberProperty); set => SetValue(NumberProperty, value); }

    protected override Size MeasureOverride(Size room) => new(Size, Size);

    public override void Render(DrawingContext context)
    {
        if (Is.Length == 0) return;
        var drawing = Read(Is);
        var ink = GetValue(TextElement.ForegroundProperty);
        using (context.PushTransform(Matrix.CreateScale(Size / drawing.Side, Size / drawing.Side)))
            foreach (var (shape, isFilled, stroke) in drawing.Parts)
                context.DrawGeometry(isFilled ? ink : null, stroke > 0 ? new Pen(ink, stroke, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round) : null, shape);
        if (Number == 0) return;
        var text = new FormattedText($"{Number}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(GetValue(TextElement.FontFamilyProperty), weight: FontWeight.Bold), Size * 0.3, ink);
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
            Geometry shape = StreamGeometry.Parse((path.Attribute(android + "fillType")?.Value == "evenOdd" ? "F0 " : "F1 ") + path.Attribute(android + "pathData")!.Value);
            var fill = path.Attribute(android + "fillColor")?.Value;
            return (shape, fill is not null && !fill.EndsWith("transparent"), path.Attribute(android + "strokeColor") is null ? 0 : Number(path.Attribute(android + "strokeWidth")));
        }).ToList();
        return Known[name] = new(Number(root.Attribute(android + "viewportWidth")), parts);
    }
}
