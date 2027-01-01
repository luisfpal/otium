using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Otium;

/// <summary>Asks for one name.</summary>
public sealed class NameWindow : Window
{
    private NameWindow(string title, string name, string button)
    {
        (Title, WindowStartupLocation, SizeToContent, CanResize, ShowInTaskbar) = (title, WindowStartupLocation.CenterOwner, SizeToContent.WidthAndHeight, false, false);
        Look.Paint(this, BackgroundProperty, "Back");
        var box = new TextBox { FontSize = 14, Padding = new(8), MinWidth = 340, Text = name };
        AutomationProperties.SetName(box, title);
        var done = Look.Of(new Button { Content = button, IsDefault = true }, "Press Capsule Main");
        done.Click += (_, _) => Close(box.Text);
        var leave = Look.Of(new Button { Content = tr("Cancel"), IsCancel = true }, "Press Capsule");
        leave.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new(24),
            Spacing = 20,
            Children = { box, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { leave, done } } },
        };
        Look.Front(this);
        Opened += (_, _) => { box.Focus(); box.SelectAll(); };
    }

    public static async Task<string?> Ask(Window owner, string title, string name, string button) =>
        await new NameWindow(title, name, button).ShowDialog<string?>(owner) is { } said && said.Trim().Length > 0 ? said : null;
}
