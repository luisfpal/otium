using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Otium;

/// <summary>The video in a corner, over the other programs.</summary>
public sealed class SmallWindow : Window
{
    private readonly Icon play = new() { Is = "pause", Size = 32 };
    private readonly Button toggle;

    public SmallWindow(Player player, Frames frames, Window home)
    {
        (Title, WindowDecorations, Topmost, ShowInTaskbar, Background) = ("Otium", WindowDecorations.None, true, false, Brushes.Black);
        (Width, Height, MinWidth, MinHeight, WindowStartupLocation) = (400, 225, 240, 135, WindowStartupLocation.Manual);
        if ((home.Screens.ScreenFromWindow(home) ?? home.Screens.Primary) is { } screen)
            Position = new(screen.WorkingArea.Right - (int)((Width + 24) * screen.Scaling), screen.WorkingArea.Bottom - (int)((Height + 24) * screen.Scaling));

        var picture = new Image { Stretch = Stretch.Uniform };
        frames.Fill(picture);
        var words = Look.Of(new TextBlock { FontSize = 13, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromArgb(0xB3, 0, 0, 0)), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(12, 0, 12, 8), IsHitTestVisible = false }, "Text");
        void Say() => (words.Text, words.IsVisible) = (player.Said ?? "", player.Said is not null);
        player.TimeChanged += Say;
        Closed += (_, _) => player.TimeChanged -= Say;

        toggle = Look.Named(Look.Of(new Button { Width = 56, Height = 56, CornerRadius = new(28), Content = play, HorizontalAlignment = HorizontalAlignment.Center }, "Press Round"), tr("Pause"), player.Toggle);
        // Its arrow points down in the menus; here it points up, to the window.
        var back = Look.Button("expand", tr("Back to the window"), () => { player.IsOpen = true; home.Activate(); });
        ((Icon)back.Content!).RenderTransform = new RotateTransform(180);
        var close = Look.Button("close", tr("Close"), () => { player.Pause(); Close(); });
        (back.HorizontalAlignment, close.HorizontalAlignment) = (HorizontalAlignment.Left, HorizontalAlignment.Right);
        // The corner he pulls to make it larger.
        var corner = new Border { Width = 24, Height = 24, Background = Brushes.Transparent, Cursor = new(StandardCursorType.BottomRightCorner), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        corner.PointerPressed += (_, e) => { BeginResizeDrag(WindowEdge.SouthEast, e); e.Handled = true; };
        var over = new Panel { Background = new SolidColorBrush(Color.FromArgb(0x73, 0, 0, 0)), Opacity = 0 };
        foreach (var button in new[] { back, toggle, close }) { button.Foreground = Brushes.White; if (button != toggle) button.VerticalAlignment = VerticalAlignment.Top; over.Children.Add(button); }
        over.Children.Add(corner);
        over.SetValue(TextElement.ForegroundProperty, Brushes.White);
        PointerEntered += (_, _) => over.Opacity = 1;
        PointerExited += (_, _) => over.Opacity = 0;
        PointerPressed += (_, e) => { if (e.ClickCount == 2) { player.IsOpen = true; home.Activate(); } else if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
        KeyDown += (_, e) => { if (e.Key == Key.Space) player.Toggle(); };
        Content = new Panel { Children = { picture, words, over } };
        Show(player);
    }

    public void Show(Player player)
    {
        play.Is = player.IsPlaying ? "pause" : "play";
        Look.Named(toggle, player.IsPlaying ? tr("Pause") : tr("Play"));
    }
}
