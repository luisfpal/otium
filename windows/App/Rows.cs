using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace Otium;

/// <summary>A list of items that keeps its rows while they change, so nothing jumps.</summary>
public sealed class Rows : ListBox
{
    private readonly ObservableCollection<Row> rows = [];
    private readonly Dictionary<string, Row> known = [];
    private readonly ListCollectionView view;
    private List<(string, string)> standing = [];
    private bool isPicking;

    /// <summary>A click, or Enter, on the row itself.</summary>
    public event Action<string>? Chosen;
    /// <summary>The right button, or the menu key.</summary>
    public event Action<string, UIElement>? Asked;

    public Rows()
    {
        Style = Look.Style("Rows");
        ItemTemplate = (DataTemplate)Application.Current.FindResource("Row");
        ItemsSource = view = new ListCollectionView(rows);
        GroupStyle.Add(new GroupStyle { HeaderTemplate = (DataTemplate)Application.Current.FindResource("Maker") });
        VirtualizingPanel.SetIsVirtualizingWhenGrouping(this, true);
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (IsInButton(e.OriginalSource) || BoxAt(e.OriginalSource) is not { DataContext: Row row }) return;
            // With Ctrl or Shift he picks several, as everywhere in Windows.
            isPicking = SelectionMode == SelectionMode.Extended && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
            ShowPicked();
            if (!isPicking) Chosen?.Invoke(row.Id);
        };
        SelectionChanged += (_, _) => ShowPicked();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && SelectedItem is Row row) Chosen?.Invoke(row.Id);
            else if (e.Key == Key.Delete && SelectedItem is not null && DeletePressed is not null) DeletePressed(Picked);
            else if (e.Key == Key.Escape && (isPicking || SelectedItems.Count > 1)) Unpick();
            else return;
            e.Handled = true;
        };
        ContextMenuOpening += (_, e) => { if (BoxAt(e.OriginalSource) is { DataContext: Row row } box) { Asked?.Invoke(row.Id, box); e.Handled = true; } };
    }

    /// <summary>The Delete key, with what is picked.</summary>
    public event Action<IReadOnlyList<string>>? DeletePressed;

    /// <summary>In the order of the list.</summary>
    public IReadOnlyList<string> Picked => [.. view.Cast<Row>().Where(SelectedItems.Contains).Select(row => row.Id)];

    public void Unpick() { isPicking = false; if (SelectionMode == SelectionMode.Extended) UnselectAll(); ShowPicked(); }

    private void ShowPicked()
    {
        if (SelectedItems.Count == 0) isPicking = false;
        foreach (var row in rows) row.IsPicked = (isPicking || SelectedItems.Count > 1) && SelectedItems.Contains(row);
    }

    public void Show(IReadOnlyList<Item> items, Store store, Player? player, Covers covers, Func<Item, Action<UIElement>> act, bool buttons = true, bool byMaker = false)
    {
        var wanted = items.Select(item => item.Id).ToHashSet();
        for (var at = rows.Count - 1; at >= 0; at--) if (!wanted.Contains(rows[at].Id)) { known.Remove(rows[at].Id); rows.RemoveAt(at); }
        for (var at = 0; at < items.Count; at++)
        {
            var item = items[at];
            if (!known.TryGetValue(item.Id, out var row)) rows.Insert(at, known[item.Id] = row = new(item.Id));
            else if (rows[at] != row) rows.Move(rows.IndexOf(row), at);
            row.Act = act(item);
            (row.HasButton, row.NamesChannel) = (buttons, !byMaker);
            row.Show(item, store, player, covers);
        }
        // Headings stand where their first row does, so they are made again when the rows move.
        List<(string, string)> now = byMaker ? [.. rows.Select(row => (row.Id, row.Maker))] : [];
        if (now.SequenceEqual(standing)) return;
        standing = now;
        using (view.DeferRefresh())
        {
            view.GroupDescriptions.Clear();
            if (byMaker) view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Row.Maker)));
        }
    }

    public void Show(Item item, Store store, Player? player, Covers covers) { if (known.TryGetValue(item.Id, out var row)) row.Show(item, store, player, covers); }

    private static DependencyObject? Above(DependencyObject at) => at is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at);

    private static ListBoxItem? BoxAt(object source)
    {
        for (var at = source as DependencyObject; at is not null; at = Above(at)) if (at is ListBoxItem box) return box;
        return null;
    }

    private static bool IsInButton(object source)
    {
        for (var at = source as DependencyObject; at is not null and not ListBoxItem; at = Above(at)) if (at is Button) return true;
        return false;
    }
}
