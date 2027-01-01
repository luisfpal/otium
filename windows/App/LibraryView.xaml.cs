using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace Otium;

/// <summary>Everything he has, or one playlist of it.</summary>
public partial class LibraryView : UserControl
{
    private readonly Store store;
    private readonly Player player;
    private readonly Covers covers;
    private readonly Rows rows = new() { SelectionMode = SelectionMode.Extended };
    private string? listId;
    private List<Item> shown = [];

    public event Action? LinksAsked;

    public LibraryView(Store store, Player player, Covers covers)
    {
        (this.store, this.player, this.covers) = (store, player, covers);
        InitializeComponent();
        System.Windows.Automation.AutomationProperties.SetName(rows, tr("Songs and videos"));
        rows.Chosen += Choose;
        rows.Asked += (id, at) => { if (store.Item(id) is { } item) Look.Open(rows.Picked is { Count: > 1 } picked && picked.Contains(id) ? MenuOf(picked) : MenuOf(item), at); };
        rows.DeletePressed += ids => { if (List is { } list) store.Take(ids, list.Id); else Discard(ids, AreOurs(ids)); };
        Room.Children.Add(rows);
    }

    private Playlist? List => store.Playlists.FirstOrDefault(one => one.Id == listId);

    public void Open(string? list)
    {
        listId = list;
        rows.Unpick();
        CloseSearch();
        Show();
    }

    public void Show()
    {
        var list = List;
        var everything = (list is null ? store.Library : store.ItemsOf(list)).ToList();
        var search = SearchBox.Text.Trim();
        // With only songs, or only videos, there is nothing to choose.
        var isMixed = everything.Select(item => item.Kind).Distinct().Count() > 1;
        var (only, order) = (isMixed ? store.Settings.Only : Only.All, store.Settings.Order);
        var some = everything.Where(item => only == Only.All || (item.Kind == Kind.Audio) == (only == Only.Songs))
            .Where(item => search.Length == 0 || $"{item.Title} {item.Channel}".Contains(search, StringComparison.CurrentCultureIgnoreCase));
        if (list is null && order != Order.Newest) some = some.OrderBy(item => order == Order.Title ? item.Title ?? "" : item.Channel ?? "\uFFFF", StringComparer.CurrentCultureIgnoreCase).ThenBy(item => order == Order.Title ? "" : item.Title ?? "", StringComparer.CurrentCultureIgnoreCase);
        shown = [.. some];
        TitleText.Text = list?.Name ?? tr("Library");
        MoreButton.Visibility = list is null ? Visibility.Collapsed : Visibility.Visible;
        AddButton.Visibility = list is null ? Visibility.Visible : Visibility.Collapsed;
        SearchButton.Visibility = everything.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FilterButton.Visibility = list is null && everything.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Kinds.Visibility = isMixed ? Visibility.Visible : Visibility.Collapsed;
        (AllHalf.IsChecked, SongsHalf.IsChecked, VideosHalf.IsChecked) = (only == Only.All, only == Only.Songs, only == Only.Videos);
        ShowPlayAll(isSmall: isMixed);
        PlayAll.Visibility = shown.Count(item => item.File is not null) > 1 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = everything.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = list is null ? tr("Your songs and videos, offline") : tr("Add items from the library");
        EmptyButton.Visibility = list is null ? Visibility.Visible : Visibility.Collapsed;
        rows.Show(shown, store, player, covers, ButtonOf, byMaker: list is null && order == Order.Channel);
    }

    private bool? isSmallNow;

    /// <summary>In another language.</summary>
    public void Say() { isSmallNow = null; Show(); }

    /// <summary>Beside All, Songs and Videos there is room for icons only.</summary>
    private void ShowPlayAll(bool isSmall)
    {
        if (isSmall == isSmallNow) return;
        isSmallNow = isSmall;
        PlayAll.HorizontalAlignment = isSmall ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        PlayButton.Margin = new(0, 0, isSmall ? 0 : 8, 0);
        foreach (var (button, icon, name) in new[] { (PlayButton, "play", tr("Play")), (ShuffleButton, "shuffle", tr("Shuffle")) })
        {
            button.Style = Look.Style(isSmall ? "Round" : "Capsule");
            button.Content = isSmall ? new Icon { Is = icon } : Look.Labelled(icon, name);
        }
    }

    private void ShowOnly(Only only) => store.Set(store.Settings with { Only = only });
    private void ShowAll(object sender, RoutedEventArgs e) => ShowOnly(Only.All);
    private void ShowSongs(object sender, RoutedEventArgs e) => ShowOnly(Only.Songs);
    private void ShowVideos(object sender, RoutedEventArgs e) => ShowOnly(Only.Videos);

    public void ShowPlaying() { foreach (var item in shown) if (item.Id == player.Now?.Id || item.Id == wasPlaying) rows.Show(item, store, player, covers); wasPlaying = player.Now?.Id; }
    private string? wasPlaying;

    public void Progress(string id) { if (store.Item(id) is { } item) rows.Show(item, store, player, covers); }

    // Rows

    private void Choose(string id)
    {
        if (store.Item(id) is not { } item) return;
        if (item.State == State.Failed) store.Download(id);
        else if (item.State != State.Saved) return;
        else if (player.Now?.Id == id) player.Show();
        else player.Play(item, shown);
    }

    private Action<UIElement> ButtonOf(Item item) => item.State switch
    {
        State.Failed => _ => store.Download(item.Id),
        State.Waiting or State.Saving => _ => store.Remove([item.Id]),
        _ => at => { if (store.Item(item.Id) is { } now) Look.Open(MenuOf(now), at); },
    };

    private MenuItem Into(IReadOnlyList<string> ids)
    {
        var into = Look.Do(tr("Add to playlist"), () => { }, icon: "list_add");
        foreach (var one in store.Playlists.Where(one => one.Id != listId)) into.Items.Add(Look.Do(one.Name, () => store.Put(ids, one.Id)));
        if (into.Items.Count > 0) into.Items.Add(new Separator());
        into.Items.Add(Look.Do(tr("New playlist"), () => MakeList(ids), icon: "add"));
        return into;
    }

    public static MenuItem Deleting(Action act)
    {
        var delete = Look.Do(tr("Move to Recycle Bin"), act);
        delete.SetResourceReference(ForegroundProperty, "Bad");
        return delete;
    }

    private bool AreOurs(IEnumerable<string> ids) => ids.All(id => store.Item(id) is { } item && store.IsOurs(item));

    /// <summary>For several at once.</summary>
    private ContextMenu MenuOf(IReadOnlyList<string> ids) => Look.Menu(
        Look.Heading(tr("{} items", ids.Count)),
        Look.Do(tr("Play next"), () => player.PlayNext(ids.Select(store.Item).OfType<Item>()), icon: "playlist"),
        Into(ids),
        new Separator(),
        List is { } list ? Look.Do(tr("Take out of playlist"), () => store.Take(ids, list.Id)) : null,
        Look.Do(tr("Remove from library"), () => Discard(ids, withFiles: false)),
        AreOurs(ids) ? Deleting(() => Discard(ids, withFiles: true)) : null);

    private ContextMenu MenuOf(Item item)
    {
        var list = List;
        return Look.Menu(
            item.File is null ? null : Look.Do(tr("Play next"), () => player.PlayNext([item]), icon: "playlist"),
            Look.Do(tr("Rename"), () => { if (NameWindow.Ask(Window.GetWindow(this)!, tr("Rename"), item.Title ?? "", tr("Rename")) is { } name) store.Rename(item.Id, name); }),
            Into([item.Id]),
            item.Link is null ? null : Look.Do(tr("Share link"), () => Sharing.Link(Window.GetWindow(this)!, item.Link, item.Title, store.Say)),
            item.File is null ? null : Look.Do(tr("Show in Explorer"), () => Process.Start("explorer.exe", $"/select,\"{store.Item(item.Id)?.File ?? item.File}\"")),
            new Separator(),
            list is not null && list.Items.FirstOrDefault() != item.Id ? Look.Do(tr("Move up"), () => store.Move(item.Id, list.Id, -1)) : null,
            list is not null && list.Items.LastOrDefault() != item.Id ? Look.Do(tr("Move down"), () => store.Move(item.Id, list.Id, 1)) : null,
            list is not null ? Look.Do(tr("Take out of playlist"), () => store.Take([item.Id], list.Id)) : null,
            Look.Do(tr("Remove from library"), () => Discard([item.Id], withFiles: false)),
            store.IsOurs(item) ? Deleting(() => Discard([item.Id], withFiles: true)) : null);
    }

    private void Discard(IReadOnlyList<string> ids, bool withFiles) => Discard(store, ids, withFiles);

    public static void Discard(Store store, IReadOnlyList<string> ids, bool withFiles) => store.Discard(ids, !withFiles ? null : file =>
    {
        LetGo(file);
        try { FileSystem.DeleteFile(file, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing); }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { store.Say(tr("Windows did not let go of “{}”. It is still in its folder.", System.IO.Path.GetFileName(file))); }
    });

    /// <summary>VLC closes the file that played a moment after it is told to, and Windows deletes no file that is open.</summary>
    private static void LetGo(string file)
    {
        for (var tries = 0; tries < 40 && System.IO.File.Exists(file); tries++)
            try { using (System.IO.File.Open(file, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None)) return; }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { Thread.Sleep(50); }
    }

    private void MakeList(IReadOnlyList<string> ids) { if (NameWindow.Ask(Window.GetWindow(this)!, tr("New playlist"), "", tr("Create")) is { } name) store.AddPlaylist(name, ids); }

    // The top

    private void Play(object sender, RoutedEventArgs e) => player.PlayAll(shown);
    private void Shuffle(object sender, RoutedEventArgs e) => player.PlayAll(shown, shuffled: true);
    private void AskLinks(object sender, RoutedEventArgs e) => LinksAsked?.Invoke();

    private void AskAdd(object sender, RoutedEventArgs e) => Look.Open(Look.Menu(
        Look.Do(tr("YouTube links"), () => LinksAsked?.Invoke(), icon: "youtube"),
        Look.Do(tr("Files on this computer"), PickFiles, icon: "song"),
        Look.Do(tr("New playlist"), () => MakeList([]), icon: "playlist")), AddButton);

    private void PickFiles()
    {
        var endings = string.Join(';', Shelf.Endings.Select(ending => $"*.{ending.TrimStart('.')}"));
        var dialog = new OpenFileDialog { Multiselect = true, Filter = $"{tr("Songs and videos")}|{endings}|{tr("All files")}|*.*" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) _ = store.AddFiles(dialog.FileNames);
    }

    private void AskFilter(object sender, RoutedEventArgs e)
    {
        Look.Open(Look.Menu(Enum.GetValues<Order>().Select(one => Look.Do(tr(one.ToString()), () => store.Set(store.Settings with { Order = one }), one == store.Settings.Order))), FilterButton);
    }

    private void AskList(object sender, RoutedEventArgs e)
    {
        if (List is { } list) AskList(list, MoreButton);
    }

    /// <summary>What can be done with a playlist, here and on its name at the side.</summary>
    public void AskList(Playlist list, UIElement at)
    {
        var delete = Look.Do(tr("Delete playlist"), () => store.RemovePlaylist(list.Id));
        delete.SetResourceReference(ForegroundProperty, "Bad");
        Look.Open(Look.Menu(Look.Do(tr("Rename playlist"), () => { if (NameWindow.Ask(Window.GetWindow(this)!, tr("Rename playlist"), list.Name, tr("Rename")) is { } name) store.RenamePlaylist(list.Id, name); }), delete), at);
    }

    public void Search()
    {
        if (SearchButton.Visibility != Visibility.Visible) return;
        (SearchBox.Visibility, TitleText.Visibility, SearchIcon.Is) = (Visibility.Visible, Visibility.Collapsed, "close");
        SearchBox.Focus();
    }

    private void CloseSearch()
    {
        SearchBox.Text = "";
        (SearchBox.Visibility, TitleText.Visibility, SearchIcon.Is) = (Visibility.Collapsed, Visibility.Visible, "search");
    }

    private void TurnSearch(object sender, RoutedEventArgs e) { if (SearchBox.Visibility == Visibility.Visible) CloseSearch(); else Search(); }
    private void Typed(object sender, TextChangedEventArgs e) => Show();
    private void SearchKey(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) CloseSearch(); }
}
