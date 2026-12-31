using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace Otium;

/// <summary>The video in a corner, over the other programs.</summary>
public sealed class SmallWindow : Window
{
    private readonly Icon play = new() { Is = "pause", Size = 32 };
    private readonly Button toggle;

    public SmallWindow(Player player, Frames frames)
    {
        (Title, WindowStyle, Topmost, ShowInTaskbar, ResizeMode, Background) = ("Otium", WindowStyle.None, true, false, ResizeMode.CanResize, Brushes.Black);
        (Width, Height, MinWidth, MinHeight) = (400, 225, 240, 135);
        var room = SystemParameters.WorkArea;
        (Left, Top) = (room.Right - Width - 24, room.Bottom - Height - 24);
        WindowChrome.SetWindowChrome(this, new() { CaptionHeight = 0, ResizeBorderThickness = new(6), GlassFrameThickness = new(0), CornerRadius = new(0) });

        var picture = new Image { Source = frames.Picture, Stretch = Stretch.Uniform };
        void Fresh() => picture.Source = frames.Picture;
        frames.Changed += Fresh;
        var words = new TextBlock { Style = Look.Style("Text"), FontSize = 13, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromArgb(0xB3, 0, 0, 0)), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(12, 0, 12, 8), IsHitTestVisible = false };
        void Say() => (words.Text, words.Visibility) = (player.Said ?? "", player.Said is null ? Visibility.Collapsed : Visibility.Visible);
        player.TimeChanged += Say;
        Closed += (_, _) => { frames.Changed -= Fresh; player.TimeChanged -= Say; };

        toggle = Look.Named(new Button { Style = Look.Style("Round"), Width = 56, Height = 56, Content = play, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, tr("Pause"), player.Toggle);
        Look.SetRoundness(toggle, new(28));
        var back = Look.Button("expand", tr("Back to the window"), () => { player.IsOpen = true; Application.Current.MainWindow?.Activate(); });
        back.HorizontalAlignment = HorizontalAlignment.Left;
        // Its arrow points down in the menus; here it points up, to the window.
        ((Icon)back.Content).RenderTransform = new RotateTransform(180, 10, 10);
        var close = Look.Button("close", tr("Close"), () => { player.Pause(); Close(); });
        close.HorizontalAlignment = HorizontalAlignment.Right;
        var over = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x73, 0, 0, 0)), Opacity = 0 };
        foreach (var button in new[] { back, toggle, close }) { button.Foreground = Brushes.White; if (button != toggle) button.VerticalAlignment = VerticalAlignment.Top; over.Children.Add(button); }
        TextElement.SetForeground(over, Brushes.White);
        MouseEnter += (_, _) => over.Opacity = 1;
        MouseLeave += (_, _) => over.Opacity = 0;
        MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) player.IsOpen = true; else DragMove(); };
        KeyDown += (_, e) => { if (e.Key == Key.Space) player.Toggle(); };

        var all = new Grid();
        foreach (var one in new UIElement[] { picture, words, over }) all.Children.Add(one);
        Content = all;
        Show(player);
    }

    public void Show(Player player)
    {
        var name = player.IsPlaying ? tr("Pause") : tr("Play");
        play.Is = player.IsPlaying ? "pause" : "play";
        toggle.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(toggle, name);
    }
}
