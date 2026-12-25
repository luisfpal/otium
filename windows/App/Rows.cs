using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Otium;

/// <summary>A list of items that keeps its rows while they change, so nothing jumps.</summary>
public sealed class Rows : ListBox
{
    private readonly ObservableCollection<Row> rows = [];
    private readonly Dictionary<string, Row> known = [];

    /// <summary>A click, or Enter, on the row itself.</summary>
    public event Action<string>? Chosen;
    /// <summary>The right button, or the menu key.</summary>
    public event Action<string, UIElement>? Asked;

    public Rows()
    {
        Style = Look.Style("Rows");
        ItemTemplate = (DataTemplate)Application.Current.FindResource("Row");
        ItemsSource = rows;
        PreviewMouseLeftButtonUp += (_, e) => { if (RowAt(e.OriginalSource) is { } row && !IsInButton(e.OriginalSource)) Chosen?.Invoke(row.Id); };
        KeyDown += (_, e) => { if (e.Key == Key.Enter && SelectedItem is Row row) { Chosen?.Invoke(row.Id); e.Handled = true; } };
        ContextMenuOpening += (_, e) => { if (RowAt(e.OriginalSource) is { } row) { Asked?.Invoke(row.Id, (UIElement)ItemContainerGenerator.ContainerFromItem(row)); e.Handled = true; } };
    }

    public void Show(IReadOnlyList<Item> items, Store store, Player? player, Covers covers, Func<Item, Action<UIElement>> act, bool buttons = true)
    {
        var wanted = items.Select(item => item.Id).ToHashSet();
        for (var at = rows.Count - 1; at >= 0; at--) if (!wanted.Contains(rows[at].Id)) { known.Remove(rows[at].Id); rows.RemoveAt(at); }
        for (var at = 0; at < items.Count; at++)
        {
            var item = items[at];
            if (!known.TryGetValue(item.Id, out var row)) rows.Insert(at, known[item.Id] = row = new(item.Id));
            else if (rows[at] != row) rows.Move(rows.IndexOf(row), at);
            row.Act = act(item);
            row.HasButton = buttons;
            row.Show(item, store, player, covers);
        }
    }

    public void Show(Item item, Store store, Player? player, Covers covers) { if (known.TryGetValue(item.Id, out var row)) row.Show(item, store, player, covers); }

    private Row? RowAt(object source) => (source as DependencyObject) is { } element && ContainerFromElement(this, element) is ListBoxItem { DataContext: Row row } ? row : null;

    private static bool IsInButton(object source)
    {
        for (var at = source as DependencyObject; at is not null and not ListBoxItem; at = at is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at)) if (at is Button) return true;
        return false;
    }
}
