using System.Windows;
using System.Windows.Controls;

namespace Otium;

public partial class RowView : UserControl
{
    public RowView() => InitializeComponent();
    private void Act(object sender, RoutedEventArgs e) => ((Row)DataContext).Act((UIElement)sender);
}
