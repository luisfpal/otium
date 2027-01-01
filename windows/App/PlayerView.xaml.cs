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
            var name = value ? tr("Leave full screen") : tr("Full screen");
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
        Say(tr("Volume {}%", $"{player.Volume:0}"));
    }

    public bool Press(Key key)
    {
        // A line that has the keyboard moves with the arrows, and a button takes the space bar.
        if (Keyboard.FocusedElement is Slider && (key is Key.Left or Key.Right)) { Touch(); return false; }
        if (Keyboard.FocusedElement is Button && key == Key.Space && isShowing) { Touch(); return false; }
        switch (key)
        {
            case Key.Space or Key.K: player.Toggle(); break;
            case Key.Left or Key.J: player.SkipBack(); break;
            case Key.Right or Key.L: player.SkipAhead(); break;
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

    private static void ShowJump(Button button, Icon icon, string name, int seconds)
    {
        icon.Number = seconds;
        button.ToolTip = tr(name, seconds);
        AutomationProperties.SetName(button, tr(name, seconds));
    }

    public void Show()
    {
        if (player.Now is not { } now) return;
        ShowJump(BackButton, BackIcon, "Back {} seconds", player.Store.Settings.Back);
        ShowJump(ForwardButton, ForwardIcon, "Forward {} seconds", player.Store.Settings.Ahead);
        // The next one started under an open menu: a click meant for the one before must not delete it.
        if (ownMenu is { IsOpen: true } menu && !Equals(menu.Tag, now.Id)) menu.IsOpen = false;
        var isVideo = now.Kind == Kind.Video;
        (TitleText.Text, ChannelText.Text) = (now.Title, now.Channel ?? "");
        ChannelLink.Visibility = string.IsNullOrEmpty(now.Channel) ? Visibility.Collapsed : Visibility.Visible;
        // Whose video this is leads to the rest of theirs. What is saved has nothing to do with YouTube.
        ChannelLink.IsHitTestVisible = ChannelLink.Focusable = Maker is not null;
        ChannelArrow.Visibility = Maker is null ? Visibility.Collapsed : Visibility.Visible;
        ChannelLink.ToolTip = tr("More from {}", now.Channel ?? "");
        AutomationProperties.SetName(ChannelLink, Maker is null ? now.Channel ?? "" : (string)ChannelLink.ToolTip);
        // A film has its name at the top, out of the picture; a song has it under its cover.
        var home = isVideo ? TopNames : Names;
        if (TitleText.Parent != home)
        {
            foreach (var text in new FrameworkElement[] { TitleText, ChannelLink }) { ((Panel)text.Parent).Children.Remove(text); home.Children.Add(text); }
        }
        TitleText.FontSize = isVideo ? 15 : 20;
        Shade.Visibility = Picture.Visibility = SmallButton.Visibility = FullButton.Visibility = isVideo ? Visibility.Visible : Visibility.Collapsed;
        if (!isVideo) Touch();

        var words = player.Choices.Where(one => one.Kind == ChoiceKind.Words).ToList();
        WordsButton.Visibility = isVideo && (words.Count > 0 || now.File is not null || player.Choices.Count > 1) ? Visibility.Visible : Visibility.Collapsed;
        WordsIcon.Is = words.Any(one => one.IsOn) ? "captions_on" : "captions";

        var name = player.IsPlaying ? tr("Pause") : tr("Play");
        (PlayIcon.Is, PlayButton.ToolTip) = (player.IsPlaying ? "pause" : "play", name);
        AutomationProperties.SetName(PlayButton, name);
        NextButton.IsEnabled = player.HasNext;
        Waiting.Visibility = player.IsWaiting && player.Failure is null ? Visibility.Visible : Visibility.Collapsed;
        Problem.Visibility = player.Failure is null ? Visibility.Collapsed : Visibility.Visible;
        ProblemText.Text = tr(player.Failure ?? "");
        Question.Visibility = player.Asks ? Visibility.Visible : Visibility.Collapsed;
        AgainButton.Visibility = PageButton.Visibility = now.Id is null ? Visibility.Visible : Visibility.Collapsed;
        if (player.Failure is not null || player.IsWaiting || !player.IsPlaying) Touch();

        SpeedChip.Content = SpeedName(player.Speed);
        AutomationProperties.SetName(SpeedChip, $"{tr("Speed")}, {SpeedName(player.Speed)}");
        SpeedChip.Tag = player.Speed != 1 || line == Line.Speed ? "on" : null;
        var repeat = player.Queue.Repeat;
        RepeatIcon.Is = repeat == Repeat.One ? "repeat_one" : "repeat";
        RepeatChip.Tag = repeat == Repeat.Off ? null : "on";
        RepeatChip.ToolTip = repeat switch { Repeat.Off => tr("Repeat, off"), Repeat.All => tr("Repeat all"), _ => tr("Repeat this one") };
        AutomationProperties.SetName(RepeatChip, (string)RepeatChip.ToolTip);
        var hasQualities = player.Qualities.Count > 1;
        QualityChip.Visibility = hasQualities ? Visibility.Visible : Visibility.Collapsed;
        QualityChip.Content = player.Quality == 0 ? tr("Auto") : Look.QualityName(player.Quality);
        QualityChip.ToolTip = tr("Quality");
        QualityChip.Tag = player.Quality > 0 ? "on" : null;
        QueueChip.Visibility = player.Films.Count > 1 || player.Queue.Items.Any(id => id != player.Queue.Now) ? Visibility.Visible : Visibility.Collapsed;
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
        else if (line == Line.Sleep) (ValueLine.Minimum, ValueLine.Maximum, ValueLine.Value, ValueText.Text) = (0, Player.FarthestSleep, player.SleepMinutes, player.SleepMinutes == 0 ? tr("Off") : tr("{} min", player.SleepMinutes));
        AutomationProperties.SetName(ValueLine, line == Line.Speed ? tr("Speed") : tr("Sleep after"));
        isSetting = false;
        SleepIcon.Is = player.Sleep is null ? "sleep" : "sleep_on";
        SleepChip.Tag = player.Sleep is not null || line == Line.Sleep ? "on" : null;
        SleepText.Text = player.Sleep is null ? "" : atEnd ? tr("End") : $"{player.SleepMinutes}";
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

    private void ShowClocks(double time) => (TimeText.Text, LeftText.Text) = (player.IsLive ? tr("Live") : Look.Clock(time), player.Length > 0 ? "-" + Look.Clock(player.Length - time) : "");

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
        SaveButton.ToolTip = isBusy ? $"{tr("Saving")}, {player.Store.ProgressOf(saving!.Id):P0}" : tr("Save");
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
        List<object?> menu = [Look.Heading(tr("Subtitles"))];
        if (words.Count > 0) menu.Add(Look.Do(tr("Off"), () => player.Choose(null, ChoiceKind.Words), words.All(one => !one.IsOn)));
        menu.AddRange(words.Select(Pick));
        if (player.Now?.File is not null) menu.Add(Look.Do(tr("From a file"), PickWords));
        if (sounds.Count > 1) menu.AddRange([Look.Heading(tr("Language")), .. sounds.Select(Pick)]);
        Ask(Look.Menu(menu), WordsButton);
    }

    private void TurnWords()
    {
        var words = player.Choices.Where(one => one.Kind == ChoiceKind.Words).ToList();
        if (words.Count == 0) return;
        var isOn = words.Any(one => one.IsOn);
        var language = player.Store.Settings.CaptionLanguage;
        player.Choose(isOn ? null : (words.FirstOrDefault(one => language is not null && one.Id.Contains($" {language}")) ?? words[0]).Id, ChoiceKind.Words);
        Say(isOn ? tr("Subtitles off") : tr("Subtitles on"));
    }

    private void PickWords()
    {
        var dialog = new OpenFileDialog { Filter = $"{tr("Subtitles")}|*.srt;*.vtt;*.ass;*.ssa;*.sub|{tr("All files")}|*.*" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) player.AddSubtitles(dialog.FileName);
    }

    /// <summary>What he thinks of the video that plays, from his YouTube.</summary>
    public YouTubeView? YouTube;

    /// <summary>What he can do with a video of YouTube's, as under the video there.</summary>
    public void ShowThoughts()
    {
        Thoughts.Visibility = player.Now?.Watched is null ? Visibility.Collapsed : Visibility.Visible;
        var about = YouTube?.What;
        void Lit(Button button, Icon icon, bool isOn, string name, string back)
        {
            icon.Is = isOn ? "liked_on" : "liked";
            if (isOn) button.SetResourceReference(ForegroundProperty, "Accent"); else button.Foreground = Brushes.White;
            var says = isOn ? back : name;
            button.ToolTip = says;
            AutomationProperties.SetName(button, says);
        }
        Lit(LikeButton, LikeIcon, YouTube?.Liking == "LIKE", tr("Like"), tr("Take the like back"));
        Lit(DislikeButton, DislikeIcon, YouTube?.Liking == "DISLIKE", tr("Dislike"), tr("Take the dislike back"));
        FollowButton.Content = about?.Channel?.On == true ? tr("Subscribed") : tr("Subscribe");
        FollowButton.Visibility = YouTube?.IsSignedIn == true && about?.Channel is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Someone who is not signed in is offered that.</summary>
    private void Think(Button button, Action act) { if (YouTube?.IsSignedIn == true) act(); else if (player.Now is { Link: { } link } now && MarkMenu is not null) Ask(MarkMenu(link, now.Title), button); }
    private void Like(object sender, RoutedEventArgs e) => Think(LikeButton, () => YouTube!.Rate("LIKE"));
    private void Dislike(object sender, RoutedEventArgs e) => Think(DislikeButton, () => YouTube!.Rate("DISLIKE"));
    private void Follow(object sender, RoutedEventArgs e) => Think(FollowButton, () =>
    {
        var was = YouTube!.What?.Channel;
        YouTube.Follow();
        if (was is { On: true }) player.Store.Offer(tr("Unsubscribed from {}", was.Title ?? player.Now?.Channel ?? ""), () => { if (YouTube.What is { Channel: { On: false } now } && now.Id == was.Id) YouTube.Follow(); else YouTube.Follow(new("https://www.youtube.com/channel/" + was.Id, was.Title ?? "", null), true); });
    });

    /// <summary>The page of who made the video that plays.</summary>
    private string? Maker => player.Now?.Watched is null ? null : YouTube?.What?.Channel is { } one ? "https://www.youtube.com/channel/" + one.Id : player.Now.Maker;
    public event Action<string>? MakerAsked;
    private void VisitMaker(object sender, RoutedEventArgs e) { if (Maker is { } maker) MakerAsked?.Invoke(maker); }

    private void Share(object sender, RoutedEventArgs e) { if (player.Now is { Link: { } link } now) Sharing.Link(Window.GetWindow(this)!, link, now.Title, Say); }

    private void AskSave(object sender, RoutedEventArgs e)
    {
        if (player.Now is not { Link: { } link } now) return;
        var store = player.Store;
        IEnumerable<object> Of(Kind kind) => store.Shared.Formats.Where(format => format.Kind == kind).Select(format => Look.Do(format.Label, () => store.Save(link, now.Title, now.Channel, format)));
        Ask(Look.Menu([Look.Heading(tr("Video")), .. Of(Kind.Video), Look.Heading(tr("Only sound")), .. Of(Kind.Audio)]), SaveButton);
    }

    /// <summary>What he can do with something of his own while it plays.</summary>
    private void AskOwn(object sender, RoutedEventArgs e)
    {
        var store = player.Store;
        if (store.Item(player.Now?.Id) is not { } item) return;
        var window = Window.GetWindow(this)!;
        ownMenu = Look.Menu([
            Look.Heading(tr("Add to playlist")),
            .. store.Playlists.Select(list => { var isIn = list.Items.Contains(item.Id); return Look.Do(list.Name, () => { if (isIn) store.Take([item.Id], list.Id); else store.Put([item.Id], list.Id); }, isIn); }),
            Look.Do(tr("New playlist"), () => { if (NameWindow.Ask(window, tr("New playlist"), "", tr("Create")) is { } name) store.AddPlaylist(name, [item.Id]); }, icon: "add"),
            new Separator(),
            item.Link is null ? null : Look.Do(tr("Share link"), () => Sharing.Link(window, item.Link, item.Title, Say), icon: "share"),
            item.File is null ? null : Look.Do(tr("Show in Explorer"), () => System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{item.File}\"")),
            new Separator(),
            Look.Do(tr("Remove from library"), () => Discard(item, withFile: false)),
            store.IsOurs(item) ? LibraryView.Deleting(() => Discard(item, withFile: true)) : null,
        ]);
        ownMenu.Tag = item.Id;
        Ask(ownMenu, OwnButton);
    }

    private ContextMenu? ownMenu;

    /// <summary>Stopped first: Windows deletes no file that plays.</summary>
    private void Discard(Item item, bool withFile)
    {
        player.Stop();
        LibraryView.Discard(player.Store, [item.Id], withFile);
    }

    private void AskQuality(object sender, RoutedEventArgs e)
    {
        var auto = player.Quality == 0 && player.Height > 0 ? $"{tr("Auto")} ({Look.QualityName(player.Height)})" : tr("Auto");
        Ask(Look.Menu([Look.Do(auto, () => player.SetQuality(0), player.Quality == 0), .. player.Qualities.Select(height => Look.Do(Look.QualityName(height), () => player.SetQuality(height), height == player.Quality))]), QualityChip);
    }

    /// <summary>What plays after this.</summary>
    private void AskQueue(object sender, RoutedEventArgs e)
    {
        var rows = new Rows { MaxHeight = 420, Width = 460 };
        var shuffle = new Button { Style = Look.Style("Round"), Content = new Icon { Is = "shuffle" } };
        var top = new DockPanel { Margin = new(20, 8, 12, 4) };
        DockPanel.SetDock(shuffle, Dock.Right);
        top.Children.Add(shuffle);
        top.Children.Add(new TextBlock { Text = tr("Up next"), Style = Look.Style("Headline") });
        var all = new StackPanel();
        all.Children.Add(top);
        // The videos that stood below the one he picked have no row in his library.
        var films = new StackPanel();
        var goesOn = new CheckBox { Style = Look.Style("Switch"), Content = tr("Play the next video by itself"), Margin = new(20, 0, 20, 4) };
        goesOn.Click += (_, _) => player.Store.Set(player.Store.Settings with { GoesOn = !player.Store.Settings.GoesOn });
        var isFilms = player.Films.Count > 1;
        if (isFilms) { all.Children.Add(goesOn); all.Children.Add(new ScrollViewer { Content = films, MaxHeight = 380, Width = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); shuffle.Visibility = Visibility.Collapsed; }
        else all.Children.Add(rows);
        var panel = new Border { CornerRadius = new(16), Padding = new(0, 4, 0, 12), Child = all };
        panel.SetResourceReference(BackgroundProperty, "Side");
        var popup = new Popup { Child = panel, PlacementTarget = QueueChip, Placement = PlacementMode.Top, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
        // Its colours are those of the night around it.
        Look.Follow(panel.Resources, dark: true);
        int? filmsAt = null;
        void Fill()
        {
            if (isFilms)
            {
                goesOn.IsChecked = player.Store.Settings.GoesOn;
                if (filmsAt == player.At) return;
                filmsAt = player.At;
                films.Children.Clear();
                for (var at = player.At; at < player.Films.Count; at++) films.Children.Add(FilmRow(at, popup));
                return;
            }
            var isOn = player.Queue.IsShuffled;
            (shuffle.Tag, shuffle.ToolTip) = (isOn ? "on" : null, isOn ? tr("Shuffle, on") : tr("Shuffle, off"));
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

    private Button FilmRow(int at, Popup popup)
    {
        var film = player.Films[at];
        var cover = new ImageBrush { Stretch = Stretch.UniformToFill };
        var picture = new Border { Width = 96, Height = 54, CornerRadius = new(8), Background = cover };
        var name = new TextBlock { Text = film.Title.Length > 0 ? film.Title : "YouTube", Style = Look.Style("Title"), TextWrapping = TextWrapping.Wrap, MaxHeight = 38, Margin = new(12, 0, 0, 0) };
        if (at == player.At) name.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        var line = new DockPanel();
        line.Children.Add(picture);
        line.Children.Add(name);
        var row = Look.Named(new Button { Style = Look.Style("Press"), Content = line, HorizontalContentAlignment = HorizontalAlignment.Left, Height = 66, Padding = new(20, 0, 20, 0) }, name.Text, () => { popup.IsOpen = false; _ = player.See(at, opens: true); });
        Look.SetRoundness(row, new(12));
        // Asked for as it comes into sight, or a long row asks for a hundred pictures.
        row.Loaded += async (_, _) => { if (at - player.At < 30 && await covers.Of(new() { Link = film.Link, Kind = Kind.Video }) is { } file) cover.ImageSource = Row.Load(file, 192); };
        return row;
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
    private void Back(object sender, RoutedEventArgs e) => player.SkipBack();
    private void Forward(object sender, RoutedEventArgs e) => player.SkipAhead();
    private void Previous(object sender, RoutedEventArgs e) => player.Previous();
    private void Next(object sender, RoutedEventArgs e) => player.Next();
}
