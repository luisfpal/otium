using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Otium;

/// <summary>One item as the list shows it.</summary>
public sealed class Row(string id) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private bool isPictureAsked;
    private ImageSource? cover;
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
    /// <summary>Fetched when the row first comes into sight, so a long list asks for little.</summary>
    public ImageSource? Cover { get { if (!isPictureAsked) { isPictureAsked = true; askPicture?.Invoke(); } return cover; } }
    public Visibility NowShows { get; private set; } = Visibility.Collapsed;
    public Visibility LengthShows => Length.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SongShows { get; private set; } = Visibility.Collapsed;
    public Visibility ProgressShows { get; private set; } = Visibility.Collapsed;
    public Visibility DetailShows => Detail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ButtonTextShows => ButtonText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public bool HasButton { get; set; } = true;
    /// <summary>Under a heading with the channel's name it is not said again.</summary>
    public bool NamesChannel { get; set; } = true;
    /// <summary>What it stands under when the list is by channel.</summary>
    public string Maker { get; private set; } = "";
    private bool isPicked;
    /// <summary>One of several he does something with.</summary>
    public bool IsPicked { get => isPicked; set { if (isPicked != value) { isPicked = value; PropertyChanged?.Invoke(this, new(nameof(IsPicked))); } } }
    public Visibility ButtonShows => HasButton ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>What the button at the end does.</summary>
    public Action<UIElement> Act { get; set; } = _ => { };
    /// <summary>What a screen reader says.</summary>
    public override string ToString() => $"{Title}, {Detail}";

    public void Show(Item item, Store store, Player? player, Covers covers)
    {
        var format = item.FormatId.Length == 0 ? null : store.Shared.Format(item.FormatId);
        var isNow = player?.Now?.Id == id;
        Title = item.Title ?? item.Link?.Replace("https://www.", "") ?? "";
        Length = item.Seconds is { } seconds ? Look.Clock(seconds) : "";
        KindIcon = item.Kind == Kind.Video ? "film" : "song";
        SongShows = item.Kind == Kind.Audio ? Visibility.Visible : Visibility.Collapsed;
        NowShows = isNow ? Visibility.Visible : Visibility.Collapsed;
        NowIcon = player?.IsPlaying == true ? "wave" : "pause";
        Progress = item.IsUnfinished ? store.ProgressOf(id) : item is { Position: > 0, Seconds: > 0 } ? Math.Min(1, item.Position / 1000.0 / item.Seconds.Value) : 0;
        ProgressShows = item.State == State.Saving || (item.State == State.Saved && Progress > 0) ? Visibility.Visible : Visibility.Collapsed;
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
        PropertyChanged?.Invoke(this, new(null));
    }

    private async Task LearnCover(Item item, Covers covers)
    {
        if (await covers.Of(item) is not { } file) return;
        cover = Load(file, 224);
        PropertyChanged?.Invoke(this, new(nameof(Cover)));
    }

    public static ImageSource? Load(string file, int width)
    {
        try
        {
            var picture = new BitmapImage();
            picture.BeginInit();
            // Read at once, so the file is free again.
            (picture.CacheOption, picture.DecodePixelWidth, picture.UriSource) = (BitmapCacheOption.OnLoad, width, new(file));
            picture.EndInit();
            picture.Freeze();
            return picture;
        }
        catch (Exception error) when (error is NotSupportedException or IOException or FileFormatException) { return null; }
    }
}
