using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;

namespace Otium;

public partial class RowView : UserControl
{
    public RowView() => InitializeComponent();
    private void Act(object? sender, RoutedEventArgs e) => ((Row)DataContext!).Act((Control)sender!);
}

/// <summary>One item as the list shows it.</summary>
public sealed class Row(string id) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool isPictureAsked, isPicked;
    private string heading = "";
    private Bitmap? cover;
    private Action? askPicture;

    public string Id => id;
    public string Title { get; private set; } = "";
    public string Detail { get; private set; } = "";
    public string Length { get; private set; } = "";
    public string KindIcon { get; private set; } = "song";
    public string NowIcon { get; private set; } = "wave";
    public string ButtonIcon { get; private set; } = "more";
    public string ButtonName { get; private set; } = "";
    public string ButtonText { get; private set; } = "";
    public double Progress { get; private set; }
    public TransformOperations Part => TransformOperations.Parse(FormattableString.Invariant($"scaleX({Progress:F4})"));
    /// <summary>Fetched when the row first comes into sight, so a long list asks for little.</summary>
    public Bitmap? Cover { get { if (!isPictureAsked) { isPictureAsked = true; askPicture?.Invoke(); } return cover; } }
    public bool IsNow { get; private set; }
    public bool IsSong { get; private set; }
    public bool HasProgress { get; private set; }
    public bool HasButton { get; set; } = true;
    /// <summary>Under a heading with the channel's name it is not said again.</summary>
    public bool NamesChannel { get; set; } = true;
    /// <summary>What it stands under when the list is by channel.</summary>
    public string Maker { get; private set; } = "";
    /// <summary>The channel's name, above its first one.</summary>
    public string Heading { get => heading; set { if (heading != value) { heading = value; Tell(nameof(Heading)); } } }
    /// <summary>One of several he does something with.</summary>
    public bool IsPicked { get => isPicked; set { if (isPicked != value) { isPicked = value; Tell(nameof(IsPicked)); } } }
    /// <summary>What the button at the end does.</summary>
    public Action<Control> Act { get; set; } = _ => { };
    /// <summary>What a screen reader says.</summary>
    public override string ToString() => $"{Title}, {Detail}";
    private void Tell(string? what) => PropertyChanged?.Invoke(this, new(what));

    public void Show(Item item, Store store, Player? player, Covers covers)
    {
        var format = item.FormatId.Length == 0 ? null : store.Shared.Format(item.FormatId);
        Title = item.Title ?? item.Link?.Replace("https://www.", "") ?? "";
        Length = item.Seconds is { } seconds ? Look.Clock(seconds) : "";
        KindIcon = item.Kind == Kind.Video ? "film" : "song";
        IsSong = item.Kind == Kind.Audio;
        IsNow = player?.Now?.Id == id;
        NowIcon = player?.IsPlaying == true ? "wave" : "pause";
        Progress = item.IsUnfinished ? store.ProgressOf(id) : item is { Position: > 0, Seconds: > 0 } ? Math.Min(1, item.Position / 1000.0 / item.Seconds.Value) : 0;
        HasProgress = item.State == State.Saving || (item.State == State.Saved && Progress > 0);
        Detail = item.State switch
        {
            State.Failed => tr(item.Problem ?? ""),
            State.Waiting => store.IsOffline ? tr("No connection.") : $"{tr("Waiting")} · {format?.Label}",
            State.Saving => (Progress > 0 ? $"{Progress:P0}" : tr("Starting")) + $" · {format?.Label}",
            State.Saved => !NamesChannel ? "" : item.Channel ?? Path.GetExtension(item.File)?.TrimStart('.').ToUpperInvariant() ?? "",
            _ => item.Channel ?? "",
        };
        (ButtonIcon, ButtonName, ButtonText) = item.State switch
        {
            State.Ready => (KindIcon, tr("Format of this one"), format?.Label ?? ""),
            State.Waiting or State.Saving => ("close", tr("Stop"), ""),
            State.Failed => ("retry", tr("Try again"), ""),
            _ => ("more", tr("More"), ""),
        };
        Maker = item.Channel ?? tr("Others");
        askPicture = () => _ = LearnCover(item, covers);
        Tell(null);
    }

    private async Task LearnCover(Item item, Covers covers)
    {
        if (await covers.Of(item) is not { } file) return;
        cover = Load(file, 224);
        Tell(nameof(Cover));
    }

    public static Bitmap? Load(string file, int width)
    {
        try { using var from = File.OpenRead(file); return Bitmap.DecodeToWidth(from, width); }
        catch (Exception error) when (error is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException) { return null; }
    }
}
