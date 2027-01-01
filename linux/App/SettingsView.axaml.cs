using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Otium;

/// <summary>The few things he may want otherwise, and which Otium this is.</summary>
public partial class SettingsView : UserControl
{
    private readonly Store store;
    private readonly AppUpdate update;

    public SettingsView(Store store, AppUpdate update)
    {
        (this.store, this.update) = (store, update);
        InitializeComponent();
        store.Changed += Show;
        update.Changed += Show;
        Changed += Show;
        Show();
    }

    private void Show()
    {
        (GoesOn.IsChecked, Minds.IsChecked) = (store.Settings.GoesOn, store.Settings.Minds);
        ShowSeconds(BackButton, "Skip back", store.Settings.Back);
        ShowSeconds(AheadButton, "Skip forward", store.Settings.Ahead);
        var now = Chosen is { } chosen ? Tongue.Names[chosen] : tr("As on this device");
        LanguageButton.Content = Otium.Look.WithArrow(now);
        AutomationProperties.SetName(LanguageButton, $"{tr("Language")}, {now}");
        (VersionText.Text, VersionSays.Text) = ($"Otium {update.Installed}", update.Coming is { } coming ? tr("Getting {}", coming.Version) : update.Says);
        LookButton.IsEnabled = update.Coming is null;
    }

    private static void ShowSeconds(Button button, string name, int seconds)
    {
        button.Content = Otium.Look.WithArrow(tr("{} seconds", seconds));
        AutomationProperties.SetName(button, $"{tr(name)}, {tr("{} seconds", seconds)}");
    }

    private static void AskSeconds(Button button, int now, Action<int> choose) =>
        Otium.Look.Open(Otium.Look.Menu(Player.Jumps.Select(one => Otium.Look.Do(tr("{} seconds", one), () => choose(one), one == now))), button);

    private void AskBack(object? sender, RoutedEventArgs e) => AskSeconds(BackButton, store.Settings.Back, seconds => store.Set(store.Settings with { Back = seconds }));
    private void AskAhead(object? sender, RoutedEventArgs e) => AskSeconds(AheadButton, store.Settings.Ahead, seconds => store.Set(store.Settings with { Ahead = seconds }));

    private void TurnGoesOn(object? sender, RoutedEventArgs e) => store.Set(store.Settings with { GoesOn = !store.Settings.GoesOn });
    private void TurnMinds(object? sender, RoutedEventArgs e) => store.Set(store.Settings with { Minds = !store.Settings.Minds });
    private void Look(object? sender, RoutedEventArgs e) => _ = update.TryLook();

    private void AskLanguage(object? sender, RoutedEventArgs e)
    {
        void Pick(string? language) { store.Set(store.Settings with { Language = language }); Choose(language); }
        Otium.Look.Open(Otium.Look.Menu([Otium.Look.Do(tr("As on this device"), () => Pick(null), Chosen is null), new Separator(),
            .. Tongue.Names.OrderBy(one => one.Value).Select(one => Otium.Look.Do(one.Value, () => Pick(one.Key), one.Key == Chosen))]), LanguageButton);
    }
}
