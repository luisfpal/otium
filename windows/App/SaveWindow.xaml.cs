using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Otium;

/// <summary>Many at once: one format for all, and another for any of them.</summary>
public partial class SaveWindow : Window
{
    private readonly Store store;
    private readonly Covers covers;
    private readonly Rows rows = new();
    private List<Reading> shown = [];

    public event Action? SaveAsked;

    public SaveWindow(Store store, Covers covers)
    {
        (this.store, this.covers) = (store, covers);
        InitializeComponent();
        FirstPaste.Content = Look.Labelled("paste", "Paste");
        System.Windows.Automation.AutomationProperties.SetName(rows, "To save");
        Room.Child = rows;
        rows.Chosen += id => { if (store.Item(id) is { } item) Ask(item, rows); };
        rows.Asked += (id, at) => { if (store.Item(id) is { } item) Ask(item, at); };
        SourceInitialized += (_, _) => Look.Dress(this);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control) Paste(); };
        Closed += (_, _) => store.ForgetReadings();
        ShowReady();
    }

    public void ShowReady()
    {
        var ready = store.Ready.ToList();
        // A playlist that was read well speaks through its videos.
        var readings = store.Readings.Where(one => one.Outcome != Outcome.Found).ToList();
        var isEmpty = ready.Count == 0 && readings.Count == 0;
        (Empty.Visibility, Full.Visibility) = isEmpty ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
        Head.Visibility = ready.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = $"{ready.Count} to save";
        if (!readings.SequenceEqual(shown))
        {
            shown = readings;
            ReadingRoom.Children.Clear();
            foreach (var one in readings) ReadingRoom.Children.Add(Line(one));
        }
        (SaveButton.Content, SaveButton.IsEnabled) = (ready.Count > 1 ? $"Save {ready.Count}" : "Save", ready.Count > 0);
        (VideoHalf.IsChecked, SoundHalf.IsChecked) = (store.Format.Kind == Kind.Video, store.Format.Kind == Kind.Audio);
        QualityButton.Content = WithArrow(store.Format.Label);
        System.Windows.Automation.AutomationProperties.SetName(QualityButton, $"Quality, {store.Format.Label}");
        if (ready.Count > 0) Say("");
        rows.Show(ready, store, null, covers, item => at => { if (store.Item(item.Id) is { } now) Ask(now, at); });
    }

    private DockPanel Line(Reading one)
    {
        FrameworkElement sign = one.IsRunning ? new Ring { Width = 22, Height = 22 } : new Icon { Is = one.Outcome == Outcome.Had ? "done" : "close" };
        sign.Margin = new(0, 0, 16, 0);
        sign.VerticalAlignment = VerticalAlignment.Center;
        sign.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, one.Outcome == Outcome.Failed ? "Soft" : "Accent");
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = one.Title ?? "Playlist", Style = Look.Style("Title"), TextTrimming = TextTrimming.CharacterEllipsis });
        words.Children.Add(new TextBlock { Text = one.IsRunning ? "Finding its videos" : one.Why ?? "You already have all of it", Style = Look.Style("Detail"), TextWrapping = TextWrapping.Wrap });
        var line = new DockPanel { Margin = new(0, 8, 0, 8) };
        DockPanel.SetDock(sign, Dock.Left);
        line.Children.Add(sign);
        if (one.Outcome == Outcome.Failed)
        {
            var again = new Button { Content = "Try again", Style = Look.Style("Capsule"), Margin = new(12, 0, 0, 0) };
            again.Click += (_, _) => _ = store.Read(one.Link);
            DockPanel.SetDock(again, Dock.Right);
            line.Children.Add(again);
        }
        line.Children.Add(words);
        return line;
    }

    private static StackPanel WithArrow(string text)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(new Icon { Is = "expand", Size = 20 });
        return line;
    }

    public void Say(string text) => NoticeText.Text = text;

    public void Paste()
    {
        // Another program may be holding the clipboard at that moment.
        try { _ = store.Add(Clipboard.GetText()); }
        catch (COMException) { Say("Windows is busy with the clipboard. Paste again."); }
    }

    /// <summary>A link he has just copied is already there when the window opens.</summary>
    public void TakeCopied()
    {
        try
        {
            var fresh = Links.Find(Clipboard.GetText()).Where(link => store.Items.All(item => item.Link != link)).ToList();
            if (fresh.Count > 0) _ = store.Add(string.Join(' ', fresh));
        }
        catch (COMException) { } // Busy: the Paste button is still there.
    }

    private void Ask(Item item, UIElement at) => Look.Open(Look.Menu(
        [
            Look.Heading("Video"), .. Formats(Kind.Video, item.FormatId, format => store.Choose(format, item.Id)),
            Look.Heading("Only sound"), .. Formats(Kind.Audio, item.FormatId, format => store.Choose(format, item.Id)),
            new Separator(), Look.Do("Leave out", () => store.Remove([item.Id])),
        ]), at);

    private IEnumerable<MenuItem> Formats(Kind kind, string chosen, Action<Format> choose) =>
        store.Shared.Formats.Where(format => format.Kind == kind).Select(format => Look.Do(format.Label, () => choose(format), format.Id == chosen));

    private void AskQuality(object sender, RoutedEventArgs e) => Look.Open(Look.Menu(Formats(store.Format.Kind, store.Format.Id, store.Choose)), QualityButton);
    private void ChooseVideo(object sender, RoutedEventArgs e) => store.Choose(Kind.Video);
    private void ChooseSound(object sender, RoutedEventArgs e) => store.Choose(Kind.Audio);
    private void Paste(object sender, RoutedEventArgs e) => Paste();
    private void LeaveAll(object sender, RoutedEventArgs e) => store.Remove([.. store.Ready.Select(item => item.Id)]);
    private void Save(object sender, RoutedEventArgs e) { Close(); SaveAsked?.Invoke(); }
}
