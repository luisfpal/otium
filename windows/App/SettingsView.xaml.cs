using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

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
        var now = Chosen is { } chosen ? Tongue.Names[chosen] : tr("As on this device");
        LanguageButton.Content = Otium.Look.WithArrow(now);
        AutomationProperties.SetName(LanguageButton, $"{tr("Language")}, {now}");
        (VersionText.Text, VersionSays.Text) = ($"Otium {update.Installed}", update.Coming is { } coming ? tr("Getting {}", coming.Version) : update.Says);
        LookButton.IsEnabled = update.Coming is null;
    }

    private void TurnGoesOn(object sender, RoutedEventArgs e) => store.Set(store.Settings with { GoesOn = !store.Settings.GoesOn });
    private void TurnMinds(object sender, RoutedEventArgs e) => store.Set(store.Settings with { Minds = !store.Settings.Minds });
    private void Look(object sender, RoutedEventArgs e) => _ = update.TryLook();

    private void AskLanguage(object sender, RoutedEventArgs e)
    {
        void Pick(string? language) { store.Set(store.Settings with { Language = language }); Choose(language); }
        Otium.Look.Open(Otium.Look.Menu([Otium.Look.Do(tr("As on this device"), () => Pick(null), Chosen is null), new Separator(),
            .. Tongue.Names.OrderBy(one => one.Value).Select(one => Otium.Look.Do(one.Value, () => Pick(one.Key), one.Key == Chosen))]), LanguageButton);
    }
}
