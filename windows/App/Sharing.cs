using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;

namespace Otium;

/// <summary>Windows' own panel for sending a link to another app. Where there is none, the link is copied.</summary>
public static class Sharing
{
    public static void Link(Window window, string link, string? title, Action<string> say)
    {
        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            var panel = DataTransferManagerInterop.GetForWindow(handle);
            TypedEventHandler<DataTransferManager, DataRequestedEventArgs>? answer = null;
            answer = (_, asked) =>
            {
                panel.DataRequested -= answer;
                asked.Request.Data.Properties.Title = string.IsNullOrWhiteSpace(title) ? "YouTube" : title;
                asked.Request.Data.SetWebLink(new Uri(link));
                asked.Request.Data.SetText(link);
            };
            panel.DataRequested += answer;
            DataTransferManagerInterop.ShowShareUIForWindow(handle);
        }
        catch (Exception error) when (error is COMException or TypeLoadException or InvalidCastException or TypeInitializationException or NotSupportedException)
        {
            try { System.Windows.Clipboard.SetText(link); say(tr("Link copied")); }
            catch (COMException) { say(tr("Windows did not let the link be copied. Try again.")); }
        }
    }
}
