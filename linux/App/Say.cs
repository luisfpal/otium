using Avalonia;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace Otium;

/// <summary>A text of the interface in his language, which changes the moment he chooses another: ToolTip.Tip="{o:Say Close}".</summary>
public sealed class Say(string text) : MarkupExtension
{
    private sealed class Spoken(string text) : IObservable<string>
    {
        private sealed class End(Action act) : IDisposable { public void Dispose() => act(); }

        public IDisposable Subscribe(IObserver<string> who)
        {
            void Tell() => who.OnNext(tr(text));
            Changed += Tell;
            Tell();
            return new End(() => Changed -= Tell);
        }
    }

    public override object ProvideValue(IServiceProvider services) => new Spoken(text).ToBinding();
}
