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
    private enum Only { All, Songs, Videos }
    private enum Order { Newest, Title, Channel }

    private readonly Store store;
    private readonly Player player;
    private readonly Covers covers;
    private readonly Rows rows = new();
    private Only only;
    private Order order;
    private string? listId;
    private List<Item> shown = [];

    public event Action? LinksAsked;

    public LibraryView(Store store, Player player, Covers covers)
    {
        (this.store, this.player, this.covers) = (store, player, covers);
        InitializeComponent();
        PlayButton.Content = Look.Labelled("play", "Play");
        ShuffleButton.Content = Look.Labelled("shuffle", "Shuffle");
        System.Windows.Automation.AutomationProperties.SetName(rows, "Songs and videos");
        rows.Chosen += Choose;
        rows.Asked += (id, at) => { if (store.Item(id) is { } item) Look.Open(MenuOf(item), at); };
        Room.Children.Add(rows);
    }

    private Playlist? List => store.Playlists.FirstOrDefault(one => one.Id == listId);

    public void Open(string? list)
    {
        listId = list;
        CloseSearch();
        Show();
    }

    public void Show()
    {
        var list = List;
        var everything = (list is null ? store.Library : store.ItemsOf(list)).ToList();
        var search = SearchBox.Text.Trim();
        var some = everything.Where(item => only == Only.All || (item.Kind == Kind.Audio) == (only == Only.Songs))
            .Where(item => search.Length == 0 || $"{item.Title} {item.Channel}".Contains(search, StringComparison.CurrentCultureIgnoreCase));
        if (list is null && order != Order.Newest) some = some.OrderBy(item => order == Order.Title ? item.Title ?? "" : item.Channel ?? "\uFFFF", StringComparer.CurrentCultureIgnoreCase);
        shown = [.. some];
        TitleText.Text = list?.Name ?? "Library";
        MoreButton.Visibility = list is null ? Visibility.Collapsed : Visibility.Visible;
        AddButton.Visibility = list is null ? Visibility.Visible : Visibility.Collapsed;
        SearchButton.Visibility = FilterButton.Visibility = everything.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FilterButton.Tag = only == Only.All ? null : "on";
        PlayAll.Visibility = shown.Count(item => item.File is not null) > 1 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = everything.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = list is null ? "Your songs and videos, offline" : "Add items from the library";
        EmptyButton.Visibility = list is null ? Visibility.Visible : Visibility.Collapsed;
        rows.Show(shown, store, player, covers, ButtonOf);
    }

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

    private ContextMenu MenuOf(Item item)
    {
        var list = List;
        var into = Look.Do("Add to playlist", () => { }, icon: "playlist");
        foreach (var one in store.Playlists.Where(one => one.Id != listId)) into.Items.Add(Look.Do(one.Name, () => store.Put([item.Id], one.Id)));
        if (into.Items.Count > 0) into.Items.Add(new Separator());
        into.Items.Add(Look.Do("New playlist", () => MakeList([item.Id]), icon: "add"));
        var delete = Look.Do("Move to Recycle Bin", () => Delete(item));
        delete.SetResourceReference(ForegroundProperty, "Bad");
        return Look.Menu(
            Look.Do("Rename", () => { if (NameWindow.Ask(Window.GetWindow(this)!, "Rename", item.Title ?? "", "Rename") is { } name) store.Rename(item.Id, name); }),
            into,
            item.Link is null ? null : Look.Do("Share link", () => Sharing.Link(Window.GetWindow(this)!, item.Link, item.Title, store.Say)),
            item.File is null ? null : Look.Do("Show in Explorer", () => Process.Start("explorer.exe", $"/select,\"{store.Item(item.Id)?.File ?? item.File}\"")),
            new Separator(),
            list is not null && list.Items.FirstOrDefault() != item.Id ? Look.Do("Move up", () => store.Move(item.Id, list.Id, -1)) : null,
            list is not null && list.Items.LastOrDefault() != item.Id ? Look.Do("Move down", () => store.Move(item.Id, list.Id, 1)) : null,
            list is not null ? Look.Do("Take out of playlist", () => store.Take(item.Id, list.Id)) : null,
            Look.Do("Remove from library", () => store.Remove([item.Id])),
            store.IsOurs(item) ? delete : null);
    }

    private void Delete(Item item)
    {
        if (player.Now?.Id == item.Id) player.Stop();
        if (store.Item(item.Id) is not { } now) return;
        store.Delete(now, file =>
        {
            try { FileSystem.DeleteFile(file, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing); return true; }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { store.Say("Windows did not let go of that file. Try again in a moment."); return false; }
        });
    }

    private void MakeList(IReadOnlyList<string> ids) { if (NameWindow.Ask(Window.GetWindow(this)!, "New playlist", "", "Create") is { } name) store.AddPlaylist(name, ids); }

    // The top

    private void Play(object sender, RoutedEventArgs e) => player.PlayAll(shown);
    private void Shuffle(object sender, RoutedEventArgs e) => player.PlayAll(shown, shuffled: true);
    private void AskLinks(object sender, RoutedEventArgs e) => LinksAsked?.Invoke();

    private void AskAdd(object sender, RoutedEventArgs e) => Look.Open(Look.Menu(
        Look.Do("YouTube links", () => LinksAsked?.Invoke(), icon: "youtube"),
        Look.Do("Files on this computer", PickFiles, icon: "song"),
        Look.Do("New playlist", () => MakeList([]), icon: "playlist")), AddButton);

    private void PickFiles()
    {
        var endings = string.Join(';', Shelf.Endings.Select(ending => $"*.{ending.TrimStart('.')}"));
        var dialog = new OpenFileDialog { Multiselect = true, Filter = $"Songs and videos|{endings}|All files|*.*" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) _ = store.AddFiles(dialog.FileNames);
    }

    private void AskFilter(object sender, RoutedEventArgs e)
    {
        List<object?> menu = [.. Enum.GetValues<Only>().Select(one => Look.Do(one.ToString(), () => { only = one; Show(); }, one == only))];
        if (List is null) menu.AddRange([new Separator(), .. Enum.GetValues<Order>().Select(one => Look.Do(one.ToString(), () => { order = one; Show(); }, one == order))]);
        Look.Open(Look.Menu(menu), FilterButton);
    }

    private void AskList(object sender, RoutedEventArgs e)
    {
        if (List is { } list) AskList(list, MoreButton);
    }

    /// <summary>What can be done with a playlist, here and on its name at the side.</summary>
    public void AskList(Playlist list, UIElement at)
    {
        var delete = Look.Do("Delete playlist", () => store.RemovePlaylist(list.Id));
        delete.SetResourceReference(ForegroundProperty, "Bad");
        Look.Open(Look.Menu(Look.Do("Rename playlist", () => { if (NameWindow.Ask(Window.GetWindow(this)!, "Rename playlist", list.Name, "Rename") is { } name) store.RenamePlaylist(list.Id, name); }), delete), at);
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
