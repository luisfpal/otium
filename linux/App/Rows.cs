using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Otium;

/// <summary>A list of items that keeps its rows while they change, so nothing jumps.</summary>
public sealed class Rows : ListBox
{
    private readonly ObservableCollection<Row> rows = [];
    private readonly Dictionary<string, Row> known = [];
    private bool isPicking;
    private Row? pressed;

    /// <summary>A click, or Enter, on the row itself.</summary>
    public event Action<string>? Chosen;
    /// <summary>The right button, or the menu key.</summary>
    public event Action<string, Control>? Asked;
    /// <summary>The Delete key, with what is picked.</summary>
    public event Action<IReadOnlyList<string>>? DeletePressed;

    public Rows()
    {
        ItemTemplate = new FuncDataTemplate<Row>((_, _) => new RowView(), supportsRecycling: true);
        ItemsSource = rows;
        Classes.Add("Rows");
        AddHandler(PointerPressedEvent, (_, e) => pressed = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && !IsInButton(e.Source) ? BoxAt(e.Source)?.DataContext as Row : null, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left || BoxAt(e.Source)?.DataContext is not Row row || row != pressed) return;
            // With Ctrl or Shift he picks several, as everywhere.
            isPicking = IsMany && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift)) != 0;
            ShowPicked();
            if (!isPicking) Chosen?.Invoke(row.Id);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        SelectionChanged += (_, _) => ShowPicked();
        ContextRequested += (_, e) => { if (BoxAt(e.Source) is { DataContext: Row row } box) { Asked?.Invoke(row.Id, box); e.Handled = true; } };
    }

    protected override Type StyleKeyOverride => typeof(ListBox);
    private bool IsMany => SelectionMode.HasFlag(SelectionMode.Multiple);
    private IEnumerable<Row> Selected => SelectedItems?.OfType<Row>() ?? [];

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SelectedItem is Row row) Chosen?.Invoke(row.Id);
        else if (e.Key == Key.Delete && SelectedItem is not null && DeletePressed is not null) DeletePressed(Picked);
        else if (e.Key == Key.Escape && (isPicking || SelectedItems?.Count > 1)) Unpick();
        else { base.OnKeyDown(e); return; }
        e.Handled = true;
    }

    /// <summary>In the order of the list.</summary>
    public IReadOnlyList<string> Picked { get { var chosen = Selected.ToHashSet(); return [.. rows.Where(chosen.Contains).Select(row => row.Id)]; } }

    public void Unpick() { isPicking = false; if (IsMany) UnselectAll(); ShowPicked(); }

    private void ShowPicked()
    {
        var chosen = Selected.ToHashSet();
        if (chosen.Count == 0) isPicking = false;
        foreach (var row in rows) row.IsPicked = (isPicking || chosen.Count > 1) && chosen.Contains(row);
    }

    public void Show(IReadOnlyList<Item> items, Store store, Player? player, Covers covers, Func<Item, Action<Control>> act, bool buttons = true, bool byMaker = false)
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
        for (var at = 0; at < rows.Count; at++) rows[at].Heading = byMaker && (at == 0 || rows[at - 1].Maker != rows[at].Maker) ? rows[at].Maker : "";
    }

    public void Show(Item item, Store store, Player? player, Covers covers) { if (known.TryGetValue(item.Id, out var row)) row.Show(item, store, player, covers); }

    private static ListBoxItem? BoxAt(object? source) => (source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
    private static bool IsInButton(object? source) => (source as Control)?.FindAncestorOfType<Button>(includeSelf: true) is not null;
}
