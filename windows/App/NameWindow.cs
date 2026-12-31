using System.Windows;
using System.Windows.Controls;

namespace Otium;

/// <summary>Asks for one name.</summary>
public sealed class NameWindow : Window
{
    private readonly TextBox box = new() { FontSize = 14, Padding = new(8), MinWidth = 340 };

    private NameWindow(Window owner, string title, string name, string button)
    {
        (Owner, Title, WindowStartupLocation, SizeToContent, ResizeMode, ShowInTaskbar) = (owner, title, WindowStartupLocation.CenterOwner, SizeToContent.WidthAndHeight, ResizeMode.NoResize, false);
        SetResourceReference(BackgroundProperty, "Back");
        box.Text = name;
        System.Windows.Automation.AutomationProperties.SetName(box, title);
        var done = new Button { Content = button, Style = Look.Style("Main"), IsDefault = true };
        done.Click += (_, _) => DialogResult = true;
        var leave = new Button { Content = tr("Cancel"), Style = Look.Style("Capsule"), IsCancel = true, Margin = new(0, 0, 8, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 20, 0, 0) };
        buttons.Children.Add(leave);
        buttons.Children.Add(done);
        var all = new StackPanel { Margin = new(24) };
        all.Children.Add(box);
        all.Children.Add(buttons);
        Content = all;
        SourceInitialized += (_, _) => Look.Dress(this);
        Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
    }

    public static string? Ask(Window owner, string title, string name, string button)
    {
        var window = new NameWindow(owner, title, name, button);
        return window.ShowDialog() == true && window.box.Text.Trim().Length > 0 ? window.box.Text : null;
    }
}
