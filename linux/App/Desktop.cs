using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace Otium;

/// <summary>What the desktop around the app does for it.</summary>
public static class Desktop
{
    private static bool Run(string program, params string[] with)
    {
        try
        {
            using var running = Process.Start(new ProcessStartInfo(program, with) { RedirectStandardError = true, RedirectStandardOutput = true })!;
            return running.WaitForExit(5000) && running.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception error) { Trace.WriteLine(error); return false; }
    }

    public static bool Trash(string file) => !File.Exists(file) || (Run("gio", "trash", "--", file) && !File.Exists(file));

    /// <summary>Opens the folder with the file marked, or only the folder where the file manager cannot do that.</summary>
    public static void Show(string file) => Task.Run(() =>
    {
        var address = new Uri(file).AbsoluteUri.Replace("'", "%27");
        if (!Run("gdbus", "call", "--session", "--dest", "org.freedesktop.FileManager1", "--object-path", "/org/freedesktop/FileManager1", "--method", "org.freedesktop.FileManager1.ShowItems", $"['{address}']", "")) Browse(Path.GetDirectoryName(file)!);
    });

    public static void Browse(string address) => Task.Run(() => Run("xdg-open", address));

    public static async Task<string> Copied(TopLevel window) => window.Clipboard is { } board ? await board.TryGetTextAsync() ?? "" : "";

    /// <summary>Linux has no panel for sending a link to another app, so it is copied.</summary>
    public static async void Share(TopLevel window, string link, Action<string> say)
    {
        if (window.Clipboard is not { } board) return;
        await board.SetTextAsync(link);
        say(tr("Link copied"));
    }

    public static async Task<IReadOnlyList<string>> Pick(TopLevel window, string name, IEnumerable<string> endings, bool many = false)
    {
        // Linux tells A.MP3 from a.mp3, and cameras write in capitals.
        var kinds = new FilePickerFileType(name) { Patterns = [.. endings.SelectMany(one => new[] { $"*.{one}", $"*.{one.ToUpperInvariant()}" })] };
        var files = await window.StorageProvider.OpenFilePickerAsync(new() { AllowMultiple = many, FileTypeFilter = [kinds, new(tr("All files")) { Patterns = ["*"] }] });
        return [.. files.Select(one => one.TryGetLocalPath()).OfType<string>()];
    }
}
