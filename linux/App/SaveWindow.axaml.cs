using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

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
        FirstPaste.Content = Look.Labelled("paste", tr("Paste"));
        AutomationProperties.SetName(rows, tr("Save"));
        Room.Child = rows;
        rows.Chosen += id => { if (store.Item(id) is { } item) Ask(item, rows); };
        rows.Asked += (id, at) => { if (store.Item(id) is { } item) Ask(item, at); };
        Look.Front(this);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); else if (e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control) Paste(); };
        Closed += (_, _) => store.EndChoosing();
        ShowReady();
    }

    public void ShowReady()
    {
        var ready = store.Ready.ToList();
        // A playlist that was read well speaks through its videos.
        var readings = store.Readings.Where(one => one.Outcome != Outcome.Found).ToList();
        var isEmpty = ready.Count == 0 && readings.Count == 0;
        (Empty.IsVisible, Full.IsVisible) = (isEmpty, !isEmpty);
        Head.IsVisible = ready.Count > 1;
        CountText.Text = tr("{} to save", ready.Count);
        if (!readings.SequenceEqual(shown))
        {
            shown = readings;
            ReadingRoom.Children.Clear();
            foreach (var one in readings) ReadingRoom.Children.Add(Line(one));
        }
        (SaveButton.Content, SaveButton.IsEnabled) = (ready.Count > 1 ? tr("Save {}", ready.Count) : tr("Save"), ready.Count > 0 && !readings.Any(one => one.IsRunning));
        (VideoHalf.IsChecked, SoundHalf.IsChecked) = (store.Format.Kind == Kind.Video, store.Format.Kind == Kind.Audio);
        QualityButton.Content = Look.WithArrow(store.Format.Label);
        AutomationProperties.SetName(QualityButton, $"{tr("Quality")}, {store.Format.Label}");
        if (ready.Count > 0) Say("");
        rows.Show(ready, store, null, covers, item => at => { if (store.Item(item.Id) is { } now) Ask(now, at); });
    }

    private DockPanel Line(Reading one)
    {
        Control sign = one.IsRunning ? new Ring { Width = 22, Height = 22 } : new Icon { Is = one.Outcome == Outcome.Had ? "done" : "close" };
        sign.Margin = new(0, 0, 16, 0);
        sign.VerticalAlignment = VerticalAlignment.Center;
        Look.Paint(sign, Avalonia.Controls.Documents.TextElement.ForegroundProperty, one.Outcome == Outcome.Failed ? "Soft" : "Accent");
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Look.Of(new TextBlock { Text = one.Title ?? tr("Playlist") }, "Text Title"));
        words.Children.Add(Look.Of(new TextBlock { Text = one.IsRunning ? tr("Finding its videos") : tr(one.Why ?? "You already have all of it"), TextWrapping = TextWrapping.Wrap }, "Text Detail"));
        var line = new DockPanel { Margin = new(0, 8, 0, 8) };
        DockPanel.SetDock(sign, Dock.Left);
        line.Children.Add(sign);
        if (one.Outcome == Outcome.Failed)
        {
            var again = Look.Of(new Button { Content = tr("Try again"), Margin = new(12, 0, 0, 0) }, "Press Capsule");
            again.Click += (_, _) => _ = store.Read(one.Link);
            DockPanel.SetDock(again, Dock.Right);
            line.Children.Add(again);
        }
        line.Children.Add(words);
        return line;
    }

    public void Say(string text) => NoticeText.Text = text;

    public async void Paste() => _ = store.Add(await Desktop.Copied(this));

    /// <summary>A link he has just copied is already there when the window opens.</summary>
    public async void TakeCopied()
    {
        var fresh = Links.Find(await Desktop.Copied(this)).Where(link => store.Items.All(item => item.Link != link)).ToList();
        if (fresh.Count > 0) _ = store.Add(string.Join(' ', fresh), isHis: false);
    }

    private void Ask(Item item, Control at) => Look.Open(Look.Menu(
        [
            Look.Heading(tr("Video")), .. Formats(Kind.Video, item.FormatId, format => store.Choose(format, item.Id)),
            Look.Heading(tr("Only sound")), .. Formats(Kind.Audio, item.FormatId, format => store.Choose(format, item.Id)),
            new Separator(), Look.Do(tr("Leave out"), () => store.Remove([item.Id])),
        ]), at);

    private IEnumerable<MenuItem> Formats(Kind kind, string chosen, Action<Format> choose) =>
        store.Shared.Formats.Where(format => format.Kind == kind).Select(format => Look.Do(format.Label, () => choose(format), format.Id == chosen));

    private void AskQuality(object? sender, RoutedEventArgs e) => Look.Open(Look.Menu(Formats(store.Format.Kind, store.Format.Id, store.Choose)), QualityButton);
    private void ChooseVideo(object? sender, RoutedEventArgs e) => store.Choose(Kind.Video);
    private void ChooseSound(object? sender, RoutedEventArgs e) => store.Choose(Kind.Audio);
    private void Paste(object? sender, RoutedEventArgs e) => Paste();
    private void LeaveAll(object? sender, RoutedEventArgs e) => store.Remove([.. store.Ready.Select(item => item.Id)]);
    private void Save(object? sender, RoutedEventArgs e) { Close(); SaveAsked?.Invoke(); }
}
