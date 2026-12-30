using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Otium;

/// <summary>The video is the screen, and the buttons leave while it plays.</summary>
public partial class PlayerView : UserControl
{
    private enum Line { Time, Speed, Sleep }

    private readonly Player player;
    private readonly Covers covers;
    private readonly DispatcherTimer rest = new() { Interval = TimeSpan.FromSeconds(4) }, hintEnds = new() { Interval = TimeSpan.FromSeconds(1) };
    private Line line;
    private bool isShowing = true, isDragging, isSetting, isReading, isFull;
    private Point mouse;
    private string? stillOf;

    public event Action? FullAsked, SmallAsked;

    public PlayerView(Player player, Frames frames, Covers covers)
    {
        (this.player, this.covers, Frames) = (player, covers, frames);
        InitializeComponent();
        // Over a picture it is always night.
        Look.Follow(Resources, dark: true);
        frames.Changed += () => { Picture.Source = frames.Picture; ShowStill(); };
        player.TimeChanged += ShowTime;
        rest.Tick += (_, _) => Rest();
        hintEnds.Tick += (_, _) => { Hint.Visibility = Visibility.Collapsed; hintEnds.Stop(); };

        TimeLine.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => isDragging = true));
        TimeLine.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { isDragging = false; player.Seek(TimeLine.Value * player.Length); }));
        TimeLine.ValueChanged += (_, _) => { if (isSetting) return; Touch(); if (isDragging) ShowClocks(TimeLine.Value * player.Length); else player.Seek(TimeLine.Value * player.Length); };
        ValueLine.ValueChanged += (_, _) => { if (!isSetting) Put(ValueLine.Value); };

        MouseMove += (_, e) => { var now = e.GetPosition(this); if (now != mouse) { mouse = now; Touch(); } };
        MouseWheel += (_, e) => ChangeVolume(Math.Sign(e.Delta) * 5);
        MouseLeftButtonDown += (_, e) =>
        {
            Focus();
            if (e.OriginalSource is not (Image or Border or Grid)) return;
            if (e.ClickCount == 2 && IsVideo) FullAsked?.Invoke(); else Touch();
        };
        IsVisibleChanged += (_, _) => { if (IsVisible) { Dispatcher.BeginInvoke(Focus); Touch(); } else { rest.Stop(); Cursor = null; line = Line.Time; } };
        SizeChanged += (_, _) => ShowWords();
        Show();
    }

    public Frames Frames { get; }
    private bool IsVideo => player.Now?.Kind == Kind.Video;

    public bool IsFull
    {
        get => isFull;
        set
        {
            isFull = value;
            var name = value ? "Leave full screen" : "Full screen";
            FullButton.ToolTip = name;
            AutomationProperties.SetName(FullButton, name);
        }
    }

    // The buttons come and go

    private void Touch()
    {
        rest.Stop();
        rest.Start();
        if (isShowing) return;
        isShowing = true;
        Cursor = null;
        Over.IsHitTestVisible = true;
        Over.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(0.15)));
        ShowWords();
    }

    private void Rest()
    {
        // While he reads a menu, or uses the keyboard to go from button to button, nothing leaves.
        if (isReading || isDragging || player.IsWaiting || !player.IsPlaying || !IsVideo) return;
        rest.Stop();
        line = Line.Time;
        ShowRows();
        isShowing = false;
        Over.IsHitTestVisible = false;
        if (IsMouseOver) Cursor = Cursors.None;
        Focus();
        Over.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromSeconds(0.3)));
        ShowWords();
    }

    private void Say(string text)
    {
        (HintText.Text, Hint.Visibility) = (text, Visibility.Visible);
        hintEnds.Stop();
        hintEnds.Start();
    }

    private void ChangeVolume(int by)
    {
        player.SetVolume((int)player.Volume + by);
        Say($"Volume {player.Volume:0}%");
    }

    public bool Press(Key key)
    {
        // A line that has the keyboard moves with the arrows, and a button takes the space bar.
        if (Keyboard.FocusedElement is Slider && (key is Key.Left or Key.Right)) { Touch(); return false; }
        if (Keyboard.FocusedElement is Button && key == Key.Space && isShowing) { Touch(); return false; }
        switch (key)
        {
            case Key.Space or Key.K: player.Toggle(); break;
            case Key.Left or Key.J: player.Skip(-1); break;
            case Key.Right or Key.L: player.Skip(1); break;
            case Key.Up: ChangeVolume(5); return true;
            case Key.Down: ChangeVolume(-5); return true;
            case Key.F or Key.F11: if (IsVideo) FullAsked?.Invoke(); break;
            case Key.C: TurnWords(); break;
            case Key.Escape: if (IsFull) FullAsked?.Invoke(); else player.IsOpen = false; return true;
            default: Touch(); return false;
        }
        Touch();
        return true;
    }

    // What is shown

    public void Show()
    {
        if (player.Now is not { } now) return;
        var isVideo = now.Kind == Kind.Video;
        (TitleText.Text, ChannelText.Text) = (now.Title, now.Channel ?? "");
        ChannelText.Visibility = string.IsNullOrEmpty(now.Channel) ? Visibility.Collapsed : Visibility.Visible;
        // A film has its name at the top, out of the picture; a song has it under its cover.
        var home = isVideo ? TopNames : Names;
        if (TitleText.Parent != home)
        {
            foreach (var text in new[] { TitleText, ChannelText }) { ((Panel)text.Parent).Children.Remove(text); home.Children.Add(text); }
        }
        TitleText.FontSize = isVideo ? 15 : 20;
        Shade.Visibility = Picture.Visibility = SmallButton.Visibility = FullButton.Visibility = isVideo ? Visibility.Visible : Visibility.Collapsed;
        if (!isVideo) Touch();

        var words = player.Choices.Where(one => one.Kind == ChoiceKind.Words).ToList();
        WordsButton.Visibility = isVideo && (words.Count > 0 || now.File is not null || player.Choices.Count > 1) ? Visibility.Visible : Visibility.Collapsed;
        WordsIcon.Is = words.Any(one => one.IsOn) ? "captions_on" : "captions";

        var name = player.IsPlaying ? "Pause" : "Play";
        (PlayIcon.Is, PlayButton.ToolTip) = (name.ToLowerInvariant(), name);
        AutomationProperties.SetName(PlayButton, name);
        NextButton.IsEnabled = player.HasNext;
        Waiting.Visibility = player.IsWaiting && player.Failure is null ? Visibility.Visible : Visibility.Collapsed;
        Problem.Visibility = player.Failure is null ? Visibility.Collapsed : Visibility.Visible;
        ProblemText.Text = player.Failure ?? "";
        AgainButton.Visibility = PageButton.Visibility = now.Id is null ? Visibility.Visible : Visibility.Collapsed;
        if (player.Failure is not null || player.IsWaiting || !player.IsPlaying) Touch();

        SpeedChip.Content = SpeedName(player.Speed);
        AutomationProperties.SetName(SpeedChip, $"Speed, {SpeedName(player.Speed)}");
        SpeedChip.Tag = player.Speed != 1 || line == Line.Speed ? "on" : null;
        var repeat = player.Queue.Repeat;
        RepeatIcon.Is = repeat == Repeat.One ? "repeat_one" : "repeat";
        RepeatChip.Tag = repeat == Repeat.Off ? null : "on";
        RepeatChip.ToolTip = repeat switch { Repeat.Off => "Repeat, off", Repeat.All => "Repeat all", _ => "Repeat this one" };
        AutomationProperties.SetName(RepeatChip, (string)RepeatChip.ToolTip);
        var hasQualities = player.Qualities.Count > 1;
        LastChip.Visibility = hasQualities || player.Queue.Items.Any(id => id != player.Queue.Now) ? Visibility.Visible : Visibility.Hidden;
        LastChip.Content = !hasQualities ? "Up next" : player.Quality == 0 ? "Auto" : Look.QualityName(player.Quality);
        LastChip.ToolTip = hasQualities ? "Quality" : "Up next";
        LastChip.Tag = hasQualities && player.Quality > 0 ? "on" : null;
        ShowRows();
        ShowStill();
        ShowSaving();
        ShowTime();
    }

    private void ShowRows()
    {
        TimeRow.Visibility = line == Line.Time ? Visibility.Visible : Visibility.Collapsed;
        ValueRow.Visibility = line == Line.Time ? Visibility.Collapsed : Visibility.Visible;
        TimeLine.Visibility = LeftText.Visibility = player.IsLive ? Visibility.Hidden : Visibility.Visible;
        var atEnd = player.Sleep is { At: null };
        EndButton.Visibility = line == Line.Sleep ? Visibility.Visible : Visibility.Collapsed;
        EndButton.SetResourceReference(BackgroundProperty, atEnd ? "Accent" : "Fill");
        EndButton.SetResourceReference(ForegroundProperty, atEnd ? "OnAccent" : "Ink");
        isSetting = true;
        if (line == Line.Speed) (ValueLine.Minimum, ValueLine.Maximum, ValueLine.Value, ValueText.Text) = (Player.Slowest, Player.Fastest, player.Speed, SpeedName(player.Speed));
        else if (line == Line.Sleep) (ValueLine.Minimum, ValueLine.Maximum, ValueLine.Value, ValueText.Text) = (0, Player.FarthestSleep, player.SleepMinutes, player.SleepMinutes == 0 ? "Off" : $"{player.SleepMinutes} min");
        AutomationProperties.SetName(ValueLine, line == Line.Speed ? "Speed" : "Sleep after");
        isSetting = false;
        SleepIcon.Is = player.Sleep is null ? "sleep" : "sleep_on";
        SleepChip.Tag = player.Sleep is not null || line == Line.Sleep ? "on" : null;
        SleepText.Text = player.Sleep is null ? "" : atEnd ? "End" : $"{player.SleepMinutes}";
    }

    private static string SpeedName(double speed) => speed.ToString("0.##", CultureInfo.InvariantCulture) + "×";

    private void ShowTime()
    {
        if (!IsVisible) return;
        ShowWords();
        if (!isShowing || isDragging) return;
        isSetting = true;
        TimeLine.Value = player.Length > 0 ? player.Time / player.Length : 0;
        isSetting = false;
        ShowClocks(player.Time);
        if (player.Sleep?.At is not null) SleepText.Text = $"{player.SleepMinutes}";
    }

    private void ShowClocks(double time) => (TimeText.Text, LeftText.Text) = (player.IsLive ? "Live" : Look.Clock(time), player.Length > 0 ? "-" + Look.Clock(player.Length - time) : "");

    /// <summary>The words being said step up while the buttons are there, and stay inside the picture.</summary>
    private void ShowWords()
    {
        Words.Visibility = IsVideo && player.Said is not null ? Visibility.Visible : Visibility.Collapsed;
        if (Words.Visibility != Visibility.Visible) return;
        var width = Picture.ActualWidth > 0 ? Picture.ActualWidth : ActualWidth;
        Words.Text = player.Said;
        Words.FontSize = Math.Clamp(width * 0.026, 15, 34);
        Words.MaxWidth = width * 0.86;
        Words.Margin = new(0, 0, 0, isShowing ? 220 : Math.Max(12, (ActualHeight - Picture.ActualHeight) / 2 + Picture.ActualHeight * 0.05));
    }

    /// <summary>The cover of a song, or the still that YouTube shows until the first picture arrives.</summary>
    private async void ShowStill()
    {
        if (player.Now is not { } now) return;
        Still.Visibility = !IsVideo || Frames.Picture is null ? Visibility.Visible : Visibility.Collapsed;
        (Still.Opacity, Still.Margin, Still.MaxWidth) = IsVideo ? (0.5, new Thickness(0), double.PositiveInfinity) : (1.0, new Thickness(24, 72, 24, 300), 720);
        Note.Visibility = !IsVideo && Still.Source is null ? Visibility.Visible : Visibility.Collapsed;
        var which = now.Id ?? now.Link;
        if (which == stillOf) return;
        stillOf = which;
        Still.Source = null;
        var file = await covers.Of(player.Store.Item(now.Id) ?? new() { Link = now.Link, Kind = now.Kind });
        if (stillOf != which || file is null) return;
        Still.Source = Row.Load(file, 960);
        Note.Visibility = Visibility.Collapsed;
    }

    /// <summary>Saving belongs to what is watched and not to what he already has.</summary>
    public void ShowSaving()
    {
        var link = player.IsLive ? null : player.Now?.Watched;
        ShowThoughts();
        OwnButton.Visibility = player.Now?.Id is null ? Visibility.Collapsed : Visibility.Visible;
        SaveButton.Visibility = link is null ? Visibility.Collapsed : Visibility.Visible;
        var saving = player.Store.Library.FirstOrDefault(item => item.Link == link);
        var isBusy = saving?.IsUnfinished == true;
        SaveIcon.Is = saving?.File is null ? "save" : "done";
        (SaveIcon.Visibility, SaveRing.Visibility) = isBusy ? (Visibility.Hidden, Visibility.Visible) : (Visibility.Visible, Visibility.Hidden);
        SaveButton.ToolTip = isBusy ? $"Saving, {player.Store.ProgressOf(saving!.Id):P0}" : "Save";
    }

    // Menus

    private void Ask(ContextMenu menu, UIElement under)
    {
        isReading = true;
        menu.Closed += (_, _) => { isReading = false; Touch(); };
        Look.Open(menu, under);
    }

    /// <summary>The menu that puts a video in his playlists on YouTube.</summary>
    public Func<string, string?, ContextMenu>? MarkMenu;

    private void AskMarks(object sender, RoutedEventArgs e) { if (player.Now is { Link: { } link } now && MarkMenu is not null) Ask(MarkMenu(link, now.Title), MarkButton); }

    private void AskWords(object sender, RoutedEventArgs e)
    {
        var words = player.Choices.Where(one => one.Kind == ChoiceKind.Words).ToList();
        var sounds = player.Choices.Where(one => one.Kind == ChoiceKind.Sound).ToList();
        MenuItem Pick(Choice one) => Look.Do(one.Name, () => player.Choose(one.Id, one.Kind), one.IsOn);
        List<object?> menu = [Look.Heading("Subtitles")];
        if (words.Count > 0) menu.Add(Look.Do("Off", () => player.Choose(null, ChoiceKind.Words), words.All(one => !one.IsOn)));
        menu.AddRange(words.Select(Pick));
        if (player.Now?.File is not null) menu.Add(Look.Do("From a file", PickWords));
        if (sounds.Count > 1) menu.AddRange([Look.Heading("Language"), .. sounds.Select(Pick)]);
        Ask(Look.Menu(menu), WordsButton);
    }

    private void TurnWords()
    {
        var words = player.Choices.Where(one => one.Kind == ChoiceKind.Words).ToList();
        if (words.Count == 0) return;
        var isOn = words.Any(one => one.IsOn);
        var language = player.Store.Settings.CaptionLanguage;
        player.Choose(isOn ? null : (words.FirstOrDefault(one => language is not null && one.Id.Contains($" {language}")) ?? words[0]).Id, ChoiceKind.Words);
        Say(isOn ? "Subtitles off" : "Subtitles on");
    }

    private void PickWords()
    {
        var dialog = new OpenFileDialog { Filter = "Subtitles|*.srt;*.vtt;*.ass;*.ssa;*.sub|All files|*.*" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) player.AddSubtitles(dialog.FileName);
    }

    /// <summary>What he thinks of the video that plays, from his YouTube.</summary>
    public YouTubeView? YouTube;

    /// <summary>What he can do with a video of YouTube's, as under the video there.</summary>
    public void ShowThoughts()
    {
        Thoughts.Visibility = player.Now?.Watched is null ? Visibility.Collapsed : Visibility.Visible;
        var about = YouTube?.What;
        void Lit(Button button, Icon icon, bool isOn, string name)
        {
            icon.Is = isOn ? "liked_on" : "liked";
            if (isOn) button.SetResourceReference(ForegroundProperty, "Accent"); else button.Foreground = Brushes.White;
            var says = isOn ? $"Take the {name.ToLowerInvariant()} back" : name;
            button.ToolTip = says;
            AutomationProperties.SetName(button, says);
        }
        Lit(LikeButton, LikeIcon, about?.Like == "LIKE", "Like");
        Lit(DislikeButton, DislikeIcon, about?.Like == "DISLIKE", "Dislike");
        FollowButton.Content = about?.Channel?.On == true ? "Subscribed" : "Subscribe";
        FollowButton.Visibility = YouTube?.IsSignedIn == true && about?.Channel is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Someone who is not signed in is offered that.</summary>
    private void Think(Button button, Action act) { if (YouTube?.IsSignedIn == true) act(); else if (player.Now is { Link: { } link } now && MarkMenu is not null) Ask(MarkMenu(link, now.Title), button); }
    private void Like(object sender, RoutedEventArgs e) => Think(LikeButton, () => YouTube!.Rate("LIKE"));
    private void Dislike(object sender, RoutedEventArgs e) => Think(DislikeButton, () => YouTube!.Rate("DISLIKE"));
    private void Follow(object sender, RoutedEventArgs e) => Think(FollowButton, () => YouTube!.Follow());

    private void Share(object sender, RoutedEventArgs e) { if (player.Now is { Link: { } link } now) Sharing.Link(Window.GetWindow(this)!, link, now.Title, Say); }

    private void AskSave(object sender, RoutedEventArgs e)
    {
        if (player.Now is not { Link: { } link } now) return;
        var store = player.Store;
        IEnumerable<object> Of(Kind kind) => store.Shared.Formats.Where(format => format.Kind == kind).Select(format => Look.Do(format.Label, () => store.Save(link, now.Title, now.Channel, format)));
        Ask(Look.Menu([Look.Heading("Video"), .. Of(Kind.Video), Look.Heading("Only sound"), .. Of(Kind.Audio)]), SaveButton);
    }

    /// <summary>What he can do with something of his own while it plays.</summary>
    private void AskOwn(object sender, RoutedEventArgs e)
    {
        var store = player.Store;
        if (store.Item(player.Now?.Id) is not { } item) return;
        var window = Window.GetWindow(this)!;
        Ask(Look.Menu([
            Look.Heading("Add to playlist"),
            .. store.Playlists.Select(list => { var isIn = list.Items.Contains(item.Id); return Look.Do(list.Name, () => { if (isIn) store.Take([item.Id], list.Id); else store.Put([item.Id], list.Id); }, isIn); }),
            Look.Do("New playlist", () => { if (NameWindow.Ask(window, "New playlist", "", "Create") is { } name) store.AddPlaylist(name, [item.Id]); }, icon: "add"),
            new Separator(),
            item.Link is null ? null : Look.Do("Share link", () => Sharing.Link(window, item.Link, item.Title, Say), icon: "share"),
            item.File is null ? null : Look.Do("Show in Explorer", () => System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{item.File}\"")),
        ]), OwnButton);
    }

    private void AskLast(object sender, RoutedEventArgs e)
    {
        if (player.Qualities.Count > 1)
        {
            var auto = player.Quality == 0 && player.Height > 0 ? $"Auto ({Look.QualityName(player.Height)})" : "Auto";
            Ask(Look.Menu([Look.Do(auto, () => player.SetQuality(0), player.Quality == 0), .. player.Qualities.Select(height => Look.Do(Look.QualityName(height), () => player.SetQuality(height), height == player.Quality))]), LastChip);
            return;
        }
        AskQueue();
    }

    /// <summary>What plays after this.</summary>
    private void AskQueue()
    {
        var rows = new Rows { MaxHeight = 420, Width = 460 };
        var shuffle = new Button { Style = Look.Style("Round"), Content = new Icon { Is = "shuffle" } };
        var top = new DockPanel { Margin = new(20, 8, 12, 4) };
        DockPanel.SetDock(shuffle, Dock.Right);
        top.Children.Add(shuffle);
        top.Children.Add(new TextBlock { Text = "Up next", Style = Look.Style("Headline") });
        var all = new StackPanel();
        all.Children.Add(top);
        all.Children.Add(rows);
        var panel = new Border { CornerRadius = new(16), Padding = new(0, 4, 0, 12), Child = all };
        panel.SetResourceReference(BackgroundProperty, "Side");
        var popup = new Popup { Child = panel, PlacementTarget = LastChip, Placement = PlacementMode.Top, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
        // Its colours are those of the night around it.
        Look.Follow(panel.Resources, dark: true);
        void Fill()
        {
            var isOn = player.Queue.IsShuffled;
            (shuffle.Tag, shuffle.ToolTip) = (isOn ? "on" : null, isOn ? "Shuffle, on" : "Shuffle, off");
            AutomationProperties.SetName(shuffle, (string)shuffle.ToolTip);
            var items = player.Queue.Items.Select(player.Store.Item).OfType<Item>().ToList();
            rows.Show(items, player.Store, player, covers, item => _ => player.PlayQueued(item.Id), buttons: false);
        }
        shuffle.Click += (_, _) => { player.Shuffle(!player.Queue.IsShuffled); Fill(); };
        rows.Chosen += id => player.PlayQueued(id);
        player.Changed += Fill;
        popup.Closed += (_, _) => { player.Changed -= Fill; isReading = false; Touch(); };
        Fill();
        isReading = popup.IsOpen = true;
    }

    // Lines

    private void Turn(Line to) { line = line == to ? Line.Time : to; Show(); Touch(); }

    private void Put(double value)
    {
        if (line == Line.Speed) player.SetSpeed(value); else player.SleepAfter(Math.Round(value / 5) * 5);
        Touch();
    }

    private void Less(object sender, RoutedEventArgs e) => Put(ValueLine.Value - (line == Line.Speed ? 0.05 : 5));
    private void More(object sender, RoutedEventArgs e) => Put(ValueLine.Value + (line == Line.Speed ? 0.05 : 5));
    private void TurnEnd(object sender, RoutedEventArgs e) => player.SetSleep(player.Sleep is { At: null } ? null : new(null));
    private void TurnSpeed(object sender, RoutedEventArgs e) => Turn(Line.Speed);
    private void TurnSleep(object sender, RoutedEventArgs e) => Turn(Line.Sleep);
    private void TurnRepeat(object sender, RoutedEventArgs e) => player.TurnRepeat();

    private void Close(object sender, RoutedEventArgs e) => player.IsOpen = false;
    private void Full(object sender, RoutedEventArgs e) => FullAsked?.Invoke();
    private void Small(object sender, RoutedEventArgs e) => SmallAsked?.Invoke();
    private void Toggle(object sender, RoutedEventArgs e) => player.Toggle();
    private void Again(object sender, RoutedEventArgs e) => player.Play();
    private void OnPage(object sender, RoutedEventArgs e) => player.WatchOnYouTube();
    private void Back(object sender, RoutedEventArgs e) => player.Skip(-1);
    private void Forward(object sender, RoutedEventArgs e) => player.Skip(1);
    private void Previous(object sender, RoutedEventArgs e) => player.Previous();
    private void Next(object sender, RoutedEventArgs e) => player.Next();
}
