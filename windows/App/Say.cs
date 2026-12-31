using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace Otium;

/// <summary>A text of the interface in his language, which changes the moment he chooses another: ToolTip="{o:Say Close}".</summary>
public sealed class Say(string text) : MarkupExtension, IValueConverter
{
    /// <summary>What the screens listen to.</summary>
    public sealed class Speaker : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public Speaker() => Changed += () => PropertyChanged?.Invoke(this, new(nameof(Now)));
        public string Now => Language;
    }
    private static readonly Speaker One = new();

    public override object ProvideValue(IServiceProvider services) => new Binding(nameof(Speaker.Now)) { Source = One, Mode = BindingMode.OneWay, Converter = this }.ProvideValue(services);
    public object Convert(object value, Type type, object parameter, CultureInfo culture) => tr(text);
    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
