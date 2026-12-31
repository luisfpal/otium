using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Otium;

/// <summary>The colours, in light and dark, and the small pieces every screen is made of.</summary>
public sealed class Look
{
    /// <summary>How round a button is: half its height, or it looks like a box.</summary>
    public static readonly DependencyProperty RoundnessProperty = DependencyProperty.RegisterAttached("Roundness", typeof(CornerRadius), typeof(Look), new(new CornerRadius(20)));
    public static CornerRadius GetRoundness(DependencyObject of) => (CornerRadius)of.GetValue(RoundnessProperty);
    public static void SetRoundness(DependencyObject of, CornerRadius to) => of.SetValue(RoundnessProperty, to);

    /// <summary>Warm paper, ink and clay.</summary>
    private static readonly Dictionary<string, (uint Light, uint Dark)> Colours = new()
    {
        ["Back"] = (0xFFFAF8F4, 0xFF121110), ["Side"] = (0xFFF3EFE7, 0xFF1C1B19), ["Ink"] = (0xFF171513, 0xFFEEE9DF), ["Soft"] = (0xFF615B52, 0xFFA69F93),
        ["Fill"] = (0xFFEBE6DC, 0xFF272522), ["High"] = (0xFFDFD8CB, 0xFF403C37), ["Accent"] = (0xFF94441F, 0xFFE5A076), ["OnAccent"] = (0xFFFFFFFF, 0xFF2A1408), ["Bad"] = (0xFFB3261E, 0xFFFF8A80),
    };

    public static bool IsDark { get; private set; }

    public static void Follow(ResourceDictionary resources, bool? dark = null)
    {
        var isDark = dark ?? Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
        if (dark is null) IsDark = isDark;
        foreach (var (name, (light, night)) in Colours)
        {
            var value = isDark ? night : light;
            var brush = new SolidColorBrush(Color.FromArgb((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value));
            brush.Freeze();
            resources[name] = brush;
        }
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);

    /// <summary>The bar with the window's buttons in the colours of the app.</summary>
    public static void Dress(Window window, bool? dark = null)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        int isDark = (dark ?? IsDark) ? 1 : 0, colour = dark == true ? 0 : IsDark ? 0x00101112 : 0x00F4F8FA;
        const int darkMode = 20, captionColour = 35;
        _ = DwmSetWindowAttribute(handle, darkMode, ref isDark, 4);
        _ = DwmSetWindowAttribute(handle, captionColour, ref colour, 4); // Windows 11 only; Windows 10 keeps its own.
    }

    public static Button Button(string icon, string name, Action act, double size = 20, bool isOn = false) =>
        Named(new Button { Style = Style("Round"), Content = new Icon { Is = icon, Size = size }, Tag = isOn ? "on" : null }, name, act);

    public static T Named<T>(T button, string name, Action act) where T : Button
    {
        AutomationProperties.SetName(button, name);
        button.ToolTip = name;
        button.Click += (_, _) => act();
        return button;
    }

    public static Style Style(string name) => (Style)Application.Current.FindResource(name);

    public static StackPanel Labelled(string icon, string text, double size = 18, double gap = 8)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new Icon { Is = icon, Size = size, VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(new TextBlock { Text = text, Margin = new(gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        return line;
    }

    /// <summary>A name beside a round picture from the web.</summary>
    public static StackPanel Faced(string? picture, string text)
    {
        var line = Labelled("person", text);
        if (picture is null) return line;
        var image = new System.Windows.Media.Imaging.BitmapImage();
        image.BeginInit();
        image.UriSource = new(picture);
        image.DecodePixelWidth = 48;
        image.EndInit();
        line.Children.RemoveAt(0);
        line.Children.Insert(0, new System.Windows.Shapes.Ellipse { Width = 22, Height = 22, Margin = new(-2, 0, -2, 0), Fill = new ImageBrush(image) { Stretch = Stretch.UniformToFill } });
        return line;
    }

    // Menus

    public static ContextMenu Menu(params IEnumerable<object?> rows)
    {
        var menu = new ContextMenu { FontFamily = (FontFamily)Application.Current.FindResource("Face"), FontSize = 14 };
        foreach (var row in rows) if (row is not null) menu.Items.Add(row);
        return menu;
    }

    public static void Open(ContextMenu menu, UIElement under)
    {
        menu.PlacementTarget = under;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    public static MenuItem Do(string text, Action act, bool isChosen = false, string? icon = null)
    {
        // A lone line under a letter is how Windows marks a shortcut, so one in a title is doubled.
        var row = new MenuItem { Header = text.Replace("_", "__"), IsChecked = isChosen };
        if (icon is not null) row.Icon = new Icon { Is = icon, Size = 16 };
        row.Click += (_, _) => act();
        return row;
    }

    public static MenuItem Heading(string text) => new() { Header = text, IsEnabled = false, FontSize = 12 };

    /// <summary>What is chosen, with the sign that it opens a menu.</summary>
    public static StackPanel WithArrow(string text)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(new Icon { Is = "expand", Size = 20 });
        return line;
    }

    public static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Floor(double.IsFinite(seconds) ? Math.Max(0, seconds) : 0));
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time:mm\\:ss}" : $"{time.Minutes}:{time:ss}";
    }

    public static string QualityName(int height) => height == 2160 ? "4K" : $"{height}p";
}
