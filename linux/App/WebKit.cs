using System.Runtime.InteropServices;

namespace Otium;

/// <summary>The few things only the web view of Linux itself can do.</summary>
internal static partial class WebKit
{
    private const string Web = "libwebkit2gtk-4.1.so.0", Gtk = "libgtk-3.so.0", Objects = "libgobject-2.0.so.0";
    [StructLayout(LayoutKind.Sequential)] private struct Colour { public double Red, Green, Blue, Alpha; }
    [LibraryImport(Web)] private static partial IntPtr webkit_web_view_get_user_content_manager(IntPtr view);
    [LibraryImport(Web, StringMarshalling = StringMarshalling.Utf8)] private static partial IntPtr webkit_user_script_new(string source, int frames, int when, IntPtr allowed, IntPtr blocked);
    [LibraryImport(Web)] private static partial void webkit_user_content_manager_add_script(IntPtr manager, IntPtr script);
    [LibraryImport(Web)] private static partial void webkit_user_script_unref(IntPtr script);
    [LibraryImport(Web)] private static partial void webkit_web_view_set_background_color(IntPtr view, in Colour colour);
    [LibraryImport(Gtk)] private static partial IntPtr gtk_settings_get_default();
    [LibraryImport(Objects, StringMarshalling = StringMarshalling.Utf8)] private static partial void g_object_set_property(IntPtr thing, string name, in Value value);
    [LibraryImport(Objects)] private static partial IntPtr g_value_init(ref Value value, nint type);
    [LibraryImport(Objects)] private static partial void g_value_set_boolean(ref Value value, int isTrue);
    [StructLayout(LayoutKind.Sequential)] private struct Value { public nint Type; public long First, Second; }
    [LibraryImport(Web)] private static partial IntPtr webkit_web_view_get_uri(IntPtr view);
    [LibraryImport(Web)] private static partial IntPtr webkit_web_view_get_title(IntPtr view);
    [LibraryImport(Web)] private static partial int webkit_web_view_can_go_back(IntPtr view);
    [LibraryImport(Objects, StringMarshalling = StringMarshalling.Utf8)] private static partial nuint g_signal_connect_data(IntPtr thing, string signal, Heard heard, IntPtr data, IntPtr ends, int how);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Heard(IntPtr view, IntPtr what, IntPtr data);
    /// <summary>Kept, or it would be thrown away while the web view still calls it.</summary>
    private static readonly List<Heard> Listeners = [];

    public static Uri? Address(IntPtr view) => Uri.TryCreate(Marshal.PtrToStringUTF8(webkit_web_view_get_uri(view)), UriKind.Absolute, out var address) ? address : null;
    public static string? Title(IntPtr view) => Marshal.PtrToStringUTF8(webkit_web_view_get_title(view));
    public static bool CanGoBack(IntPtr view) => webkit_web_view_can_go_back(view) != 0;
    public static void Watch(IntPtr view, Action moved)
    {
        Heard heard = (_, _, _) => moved();
        Listeners.Add(heard);
        g_signal_connect_data(view, "notify::uri", heard, 0, 0, 0);
    }

    private const nint Boolean = 5 << 2;
    private const int TopFrame = 1, AtStart = 0;

    /// <summary>Runs the script in every page before the page's own, and lets pages know whether the app is dark.</summary>
    public static void Prepare(IntPtr view, string script, bool isDark)
    {
        var own = webkit_user_script_new(script, TopFrame, AtStart, 0, 0);
        webkit_user_content_manager_add_script(webkit_web_view_get_user_content_manager(view), own);
        webkit_user_script_unref(own);
        Dress(isDark);
        webkit_web_view_set_background_color(view, isDark ? new() { Red = 18 / 255.0, Green = 17 / 255.0, Blue = 16 / 255.0, Alpha = 1 } : new() { Red = 250 / 255.0, Green = 248 / 255.0, Blue = 244 / 255.0, Alpha = 1 });
    }

    public static void Dress(bool isDark)
    {
        // Nothing is there before the first page.
        if (gtk_settings_get_default() is var settings && settings == 0) return;
        Value value = default;
        g_value_init(ref value, Boolean);
        g_value_set_boolean(ref value, isDark ? 1 : 0);
        g_object_set_property(settings, "gtk-application-prefer-dark-theme", value);
    }
}
