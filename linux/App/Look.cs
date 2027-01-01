using Avalonia.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Otium;

/// <summary>The small pieces every screen is made of. The colours and measures are in Look.axaml.</summary>
public static class Look
{
    /// <summary>Out of sight and still alive. A web page that is hidden is never made, and the player asks it what he thinks of a video.</summary>
    public static void Aside(Control what, bool isAside)
    {
        what.Margin = isAside ? new(-9000, 0, 9000, 0) : default;
        KeyboardNavigation.SetTabNavigation(what, isAside ? KeyboardNavigationMode.None : KeyboardNavigationMode.Continue);
    }

    /// <summary>Some desktops leave the keyboard with the window below, and then the first letter typed is lost.</summary>
    public static void Front(Window window) => window.Opened += (_, _) => Avalonia.Threading.DispatcherTimer.RunOnce(window.Activate, TimeSpan.FromMilliseconds(100));

    public static bool IsDark => Application.Current!.ActualThemeVariant == ThemeVariant.Dark;

    /// <summary>A colour of the app, which follows light and dark.</summary>
    public static void Paint(Control of, AvaloniaProperty<IBrush?> what, string colour) => of.Bind(what, of.GetResourceObservable(colour, value => value as IBrush));

    public static T Of<T>(T control, string classes) where T : Control { control.Classes.AddRange(classes.Split(' ')); return control; }

    public static T Named<T>(T button, string name, Action? act = null) where T : Control
    {
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        if (act is not null && button is Button press) press.Click += (_, _) => act();
        return button;
    }

    public static Button Button(string icon, string name, Action act, double size = 20) => Named(Of(new Button { Content = new Icon { Is = icon, Size = size } }, "Press Round"), name, act);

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
        var face = new ImageBrush { Stretch = Stretch.UniformToFill };
        async void Fetch()
        {
            if (await Faces.Of(picture) is not { } image) return;
            face.Source = image;
            line.Children[0] = new Ellipse { Width = 22, Height = 22, Margin = new(-2, 0), Fill = face };
        }
        Fetch();
        return line;
    }

    // Menus

    public static ContextMenu Menu(params IEnumerable<object?> rows)
    {
        var menu = new ContextMenu();
        foreach (var row in rows) if (row is not null) menu.Items.Add(row);
        return menu;
    }

    public static void Open(ContextMenu menu, Control under, PlacementMode where = PlacementMode.Bottom)
    {
        menu.Placement = where;
        menu.PlacementTarget = under;
        menu.Open(under);
    }

    public static MenuItem Do(string text, Action act, bool isChosen = false, string? icon = null)
    {
        // A lone line under a letter marks a shortcut, so one in a title is doubled.
        var row = new MenuItem { IsChecked = isChosen, Header = text.Replace("_", "__") };
        if (isChosen) row.Icon = new Icon { Is = "done", Size = 16 };
        else if (icon is not null) row.Icon = new Icon { Is = icon, Size = 16 };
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

/// <summary>The pictures of channels, each asked for once.</summary>
public static class Faces
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly Dictionary<string, Task<Avalonia.Media.Imaging.Bitmap?>> Known = [];

    public static Task<Avalonia.Media.Imaging.Bitmap?> Of(string address)
    {
        if (!Known.TryGetValue(address, out var found) || found is { IsCompletedSuccessfully: true, Result: null }) Known[address] = found = Get(address);
        return found;
    }

    private static async Task<Avalonia.Media.Imaging.Bitmap?> Get(string address)
    {
        try { return Avalonia.Media.Imaging.Bitmap.DecodeToWidth(new MemoryStream(await Client.GetByteArrayAsync(address)), 48); }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or ArgumentException or InvalidOperationException) { return null; }
    }
}
