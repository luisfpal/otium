using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace Otium;

/// <summary>A few places on the left, a bar for what plays, and the player over everything.</summary>
public partial class MainWindow : Window
{
    private readonly Store store;
    private readonly Player player;
    private readonly Covers covers;
    private readonly LibraryView library;
    private readonly YouTubeView youTube;
    private readonly SettingsView settings;
    private readonly PlayerView screen;
    private readonly DispatcherTimer noticeEnds = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Bus bus;
    private SaveWindow? saving;
    private readonly AppUpdate update;
    /// <summary>He asked for the new version now.</summary>
    public bool OpensAgain { get; private set; }
    private SmallWindow? small;
    private WindowState before = WindowState.Normal;
    private string? list, coverOf, listsShown;

    public MainWindow(Store store, Player player, Frames frames, Covers covers, YouTubeView youTube, AppUpdate update)
    {
        (this.store, this.player, this.covers, this.youTube, this.update) = (store, player, covers, youTube, update);
        InitializeComponent();
        YouTubePlace.Content = Look.Labelled("youtube", "YouTube");
        library = new(store, player, covers);
        Look.Aside(youTube, true);
        PlaceRoom.Children.Add(library);
        PlaceRoom.Children.Add(youTube);
        settings = new(store, update) { IsVisible = false };
        PlaceRoom.Children.Add(settings);
        screen = new(player, frames, covers) { IsVisible = false };
        All.Children.Insert(1, screen);
        bus = new(this, player);
        ActualThemeVariantChanged += (_, _) => WebKit.Dress(Look.IsDark);

        store.Changed += ShowStore;
        store.Said += text => Say(text, store.Undo is not null);
        Closed += (_, _) => { store.Settle(); bus.Dispose(); };
        store.Progressed += (id, _) => { library.Progress(id); screen.ShowSaving(); };
        store.ReadSignedIn = youTube.Read;
        player.Changed += ShowPlaying;
        player.PageAsked += (link, at) => { TurnToYouTube(); _ = youTube.Watch(link, at); };
        player.TimeChanged += () => BarLine.Width = player.Length > 0 ? Bar.Bounds.Width * Math.Min(1, player.Time / player.Length) : 0;

        library.LinksAsked += () => { OpenSaving(); saving!.TakeCopied(); };
        youTube.SaveAsked += OpenSaving;
        youTube.VideoChosen += (link, title, after) => _ = player.Watch(link, title, after);
        player.Suggest = link => youTube.What is { Next: { } next } what && what.Id == Links.VideoId(link) ? Links.Find(next).FirstOrDefault() : null;
        screen.MakerAsked += maker => { player.IsOpen = false; TurnToYouTube(); youTube.Show(maker + "/videos"); };
        youTube.Kept += store.Turn;
        youTube.AccountChanged += ShowHis;
        youTube.ListChosen += (link, title) => { OpenSaving(); _ = store.Add(link, title); };
        screen.FullAsked += TurnFull;
        // The desktop makes the window full a moment after it is asked, and may do so without being asked.
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) screen.IsFull = WindowState == WindowState.FullScreen; };
        screen.SmallAsked += OpenSmall;
        noticeEnds.Tick += (_, _) => { EndNotice(); store.Settle(); };
        Notice.PlacementTarget = All;

        AddHandler(KeyDownEvent, Pressed, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, (_, e) => { e.DragEffects = e.DataTransfer.Contains(DataFormat.File) || e.DataTransfer.Contains(DataFormat.Text) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; });
        AddHandler(DragDrop.DropEvent, Dropped);
        Activated += (_, _) => update.Came();
        update.Changed += ShowVersion;
        youTube.Said += store.Say;
        screen.MarkMenu = youTube.MarkMenu;
        screen.YouTube = youTube;
        youTube.WhatChanged += screen.Show;
        youTube.AccountChanged += () => { if (player.IsOpen) youTube.LookAt(player.Now?.Watched); screen.ShowThoughts(); };
        Changed += Speak;
        Speak();
    }

    /// <summary>What is not in the pages' own text says itself again in his language.</summary>
    private void Speak()
    {
        LibraryPlace.Content = Look.Labelled("library", tr("Library"));
        SettingsPlace.Content = Look.Labelled("settings", tr("Settings"));
        ShowVersion();
        library.Say();
        ShowStore();
        ShowPlaying();
        ShowHis();
        youTube.Speak();
    }

    // Opened with something

    public async void Open(IReadOnlyList<string> what)
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (what.Count == 0) return;
        if (Links.Find(string.Join(' ', what)).FirstOrDefault() is { } link) { _ = player.Watch(link, null); return; }
        var added = await store.AddFiles(what);
        if (added.FirstOrDefault() is { } first) player.Play(first, added);
    }

    private async void Dropped(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetFiles()?.Select(one => one.TryGetLocalPath()).OfType<string>().ToList() is { Count: > 0 } files)
        {
            var added = await store.AddFiles(files);
            if (list is not null) store.Put(added.Select(item => item.Id), list);
        }
        else if (e.DataTransfer.TryGetText() is { } text) { OpenSaving(); _ = store.Add(text); }
    }

    /// <summary>Which Otium this is, and whether there is a newer one.</summary>
    private void ShowVersion()
    {
        ComingVersion.IsVisible = update.Coming is not null;
        NewVersion.IsVisible = update.Coming is null && update.Ready is not null;
        if (update.Coming is { } coming) (ComingRing.Part, ComingText.Text, ComingPart.Text) = (coming.Part, tr("Getting {}", coming.Version), $"{(int)(coming.Part * 100)}%");
        if (update.Ready is { } ready)
        {
            NewVersion.Content = Look.Labelled("save", tr("Update to {}", ready));
            AutomationProperties.SetName(NewVersion, tr("Update to {}", ready));
        }
    }

    private void Restart(object? sender, RoutedEventArgs e) { OpensAgain = true; Close(); }

    // Places

    private void GoLibrary(object? sender, RoutedEventArgs e) => Go(null);

    private void GoYouTube(object? sender, RoutedEventArgs e)
    {
        TurnToYouTube();
        _ = youTube.Start();
    }

    private void Turn(Control to)
    {
        (library.IsVisible, settings.IsVisible) = (to == library, to == settings);
        Look.Aside(youTube, to != youTube);
    }

    private void GoSettings(object? sender, RoutedEventArgs e) => Turn(settings);

    private void TurnToYouTube()
    {
        Turn(youTube);
        YouTubePlace.IsChecked = true;
    }

    private static readonly (string Icon, string Name, string Address)[] HisPlaces =
    [
        ("subscriptions", "Subscriptions", "feed/subscriptions"), ("playlist", "Playlists", "feed/playlists"), ("later", "Watch later", "playlist?list=WL"),
        ("liked", "Liked videos", "playlist?list=LL"), ("history", "History", "feed/history"),
    ];

    /// <summary>His places on YouTube and the channels he follows.</summary>
    private void ShowHis()
    {
        RadioButton Add(string name, object content, Action go)
        {
            var row = Look.Of(new RadioButton { GroupName = "Places", Content = content }, "Place");
            AutomationProperties.SetName(row, name);
            // He leaves the page he chose as soon as he clicks in it, so the mark goes to YouTube itself.
            row.Click += (_, _) => { TurnToYouTube(); go(); };
            His.Children.Add(row);
            return row;
        }
        void Head(string text) => His.Children.Add(Look.Of(new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, Margin = new(12, 20, 0, 6) }, "Text Detail"));

        His.Children.Clear();
        if (!youTube.IsSignedIn && youTube.Channels.Count == 0)
        {
            Add(tr("Sign in to YouTube"), Look.Labelled("person", tr("Sign in to YouTube")), youTube.SignIn);
            return;
        }
        Head(tr("Your YouTube"));
        foreach (var (icon, name, address) in HisPlaces) Add(tr(name), Look.Labelled(icon, tr(name)), () => youTube.Show("https://www.youtube.com/" + address));
        if (youTube.Channels.Count > 0)
        {
            var isShown = store.Settings.ShowsChannels;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(Look.Of(new TextBlock { Text = tr("Channels"), FontWeight = FontWeight.SemiBold }, "Text Detail"));
            line.Children.Add(new Icon { Is = "expand", Size = 18, Margin = new(4, 0, 0, 0), RenderTransform = new RotateTransform(isShown ? 0 : -90) });
            var head = Look.Of(new Button { Content = line, HorizontalAlignment = HorizontalAlignment.Left, Padding = new(12, 6), Margin = new(0, 12, 0, 0) }, "Press");
            AutomationProperties.SetName(head, $"{tr("Channels")}, {tr(isShown ? "Open" : "Closed")}");
            head.Click += (_, _) => { store.Set(store.Settings with { ShowsChannels = !isShown }); ShowHis(); };
            His.Children.Add(head);
        }
        if (store.Settings.ShowsChannels) foreach (var one in youTube.Channels)
        {
            var row = Add(one.Title, Look.Faced(one.Picture, one.Title), () => youTube.Show(one.Link + "/videos"));
            row.ContextRequested += (_, _) => Look.Open(Look.Menu(Look.Do(tr("Unsubscribe"), () =>
            {
                youTube.Follow(one, false);
                store.Offer(tr("Unsubscribed from {}", one.Title), () => youTube.Follow(one, true));
            }, icon: "minus")), row);
        }
        Add(tr("Sign out"), Look.Labelled("leave", tr("Sign out")), youTube.SignOut);
    }

    private void Go(string? list)
    {
        this.list = list;
        Turn(library);
        library.Open(list);
    }

    private void ShowStore()
    {
        library.Show();
        saving?.ShowReady();
        screen.ShowSaving();
        youTube.ShowWaiting(store.Picked.Count(), store.Picked.Select(item => item.Link!), store.Readings.Where(one => one.IsRunning).Select(one => one.Link),
            store.Library.Where(item => item.Link is not null && (item.File is not null || item.IsUnfinished)).Select(item => item.Link!));
        if (list is not null && store.Playlists.All(one => one.Id != list)) { LibraryPlace.IsChecked = true; Go(null); }
        var now = string.Join('\n', store.Playlists.Select(one => one.Id + one.Name));
        if (now == listsShown) return;
        listsShown = now;
        ListsTitle.IsVisible = store.Playlists.Count > 0;
        Lists.Children.Clear();
        foreach (var one in store.Playlists)
        {
            var place = Look.Of(new RadioButton { GroupName = "Places", Content = Look.Labelled("playlist", one.Name), IsChecked = one.Id == list }, "Place");
            AutomationProperties.SetName(place, one.Name);
            place.Click += (_, _) => Go(one.Id);
            place.ContextRequested += (_, _) => library.AskList(one, place);
            Lists.Children.Add(place);
        }
    }

    // What plays

    private void ShowPlaying()
    {
        var now = player.Now;
        var isOpen = player.IsOpen && now is not null;
        if (isOpen && small is not null) small.Close();
        screen.IsVisible = isOpen;
        // The web page would lie over the player otherwise.
        Look.Aside(Shell, isOpen);
        if (!isOpen && WindowState == WindowState.FullScreen) TurnFull();
        Title = isOpen && now!.Title.Length > 0 ? now.Title : "Otium";
        screen.Show();
        if (isOpen || player.IsPlaying) youTube.LookAt(now?.Watched);
        library.ShowPlaying();
        small?.Show(player);
        bus.KeepAwake(player.IsPlaying && now?.Kind == Kind.Video);
        bus.Show();

        Bar.IsVisible = !(now is null);
        if (now is null) { small?.Close(); return; }
        (BarTitle.Text, BarChannel.Text) = (now.Title.Length > 0 ? now.Title : "YouTube", player.Asks ? tr("Are you still there?") : now.Channel ?? "");
        BarChannel.IsVisible = !(string.IsNullOrEmpty(BarChannel.Text));
        BarKind.Is = now.Kind == Kind.Video ? "film" : "song";
        var name = player.IsPlaying ? tr("Pause") : tr("Play");
        BarPlayIcon.Is = player.IsPlaying ? "pause" : "play";
        Look.Named(BarPlay, name);
        (BarPlayIcon.Opacity, BarRing.IsVisible) = (player.IsWaiting ? 0 : 1, player.IsWaiting);
        BarNext.IsVisible = player.HasNext;
        _ = ShowCover(now);
    }

    private async Task ShowCover(Now now)
    {
        var which = now.Id ?? now.Link;
        if (which == coverOf) return;
        coverOf = which;
        BarCover.Source = null;
        var file = await covers.Of(store.Item(now.Id) ?? new() { Link = now.Link, Kind = now.Kind });
        if (coverOf == which && file is not null) BarCover.Source = Row.Load(file, 160);
    }

    private void OpenPlayer(object? sender, RoutedEventArgs e) => player.Show();
    private void Toggle(object? sender, RoutedEventArgs e) => player.Toggle();
    private void Next(object? sender, RoutedEventArgs e) => player.Next();
    private void CloseWhatPlays(object? sender, RoutedEventArgs e) => player.Stop();

    private void TurnFull()
    {
        if (WindowState == WindowState.FullScreen) WindowState = before;
        else (before, WindowState) = (WindowState, WindowState.FullScreen);
    }

    private void OpenSmall()
    {
        small = new(player, screen.Frames, this);
        small.Closed += (_, _) => { small = null; if (!player.IsOpen && WindowState == WindowState.Minimized) WindowState = WindowState.Normal; };
        small.Show();
        player.IsOpen = false;
    }

    // Saving

    private void OpenSaving()
    {
        if (saving is not null) { saving.Activate(); return; }
        saving = new(store, covers);
        saving.Closed += (_, _) => saving = null;
        saving.SaveAsked += () =>
        {
            store.DownloadReady();
            store.Say(tr("Saving to the library"));
        };
        saving.Show(this);
    }

    private void EndNotice() { Notice.IsOpen = false; noticeEnds.Stop(); }

    private void TakeBack(object? sender, RoutedEventArgs e) { EndNotice(); store.Undo?.Invoke(); }

    private void Say(string text, bool canUndo)
    {
        if (saving is not null && saving.IsActive) { saving.Say(text); return; }
        UndoButton.IsVisible = canUndo;
        noticeEnds.Interval = TimeSpan.FromSeconds(canUndo ? 7 : 4);
        (NoticeText.Text, Notice.IsOpen) = (text, true);
        Place();
        noticeEnds.Stop();
        noticeEnds.Start();
    }

    /// <summary>Low, where it covers no button; over a film those are at the bottom too.</summary>
    private void Place()
    {
        (Notice.PlacementAnchor, Notice.PlacementGravity) = player.IsOpen ? (PopupAnchor.Top, PopupGravity.Bottom) : (PopupAnchor.Bottom, PopupGravity.Top);
        Notice.VerticalOffset = player.IsOpen ? 56 : Bar.IsVisible ? -72 : -12;
    }

    // Keys

    private void Pressed(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox || youTube.IsKeyboardFocusWithin) return;
        var isControl = e.KeyModifiers == KeyModifiers.Control;
        if (isControl && e.Key == Key.V) { OpenSaving(); saving!.Paste(); }
        else if (isControl && e.Key == Key.F && !player.IsOpen) library.Search();
        else if (e.KeyModifiers != KeyModifiers.None || player.Now is null) return;
        else if (player.IsOpen && screen.Press(e.Key)) { }
        else if (!player.IsOpen && e.Key == Key.Space && e.Source is not Button and not RadioButton) player.Toggle();
        else return;
        e.Handled = true;
    }
}
