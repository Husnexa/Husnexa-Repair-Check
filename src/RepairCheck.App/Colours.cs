using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace RepairCheck.App;

/// <summary>Light, dark, or the user's own colours when Windows runs with a contrast theme.</summary>
public static partial class Colours
{
    private static readonly string[] Backgrounds = ["Page", "Surface", "GreenBg", "RedBg", "GreyBg", "AmberBg", "Hover", "Veil", "Track"];
    private static readonly string[] Inks = ["Line", "Ink", "Ink2", "Accent", "Green", "Red", "Grey", "Amber", "Edge", "PillEdge"];

    /// <summary>What Windows uses for apps, until the user picks a theme here.</summary>
    public static bool WindowsIsDark =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    public static void Use(ResourceDictionary target, bool dark)
    {
        if (SystemParameters.HighContrast)
            Contrast(target, SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor);
        else Theme(target, dark);
    }

    internal static ResourceDictionary Load(bool dark) => new() { Source = new Uri($"/RepairCheck;component/{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative) };

    internal static void Theme(ResourceDictionary target, bool dark)
    {
        var colours = Load(dark);
        foreach (string name in colours.Keys) target[name] = colours[name];
    }

    internal static void Contrast(ResourceDictionary target, Color back, Color ink, Color button, Color buttonInk)
    {
        void Set(IEnumerable<string> names, Color colour)
        {
            var brush = new SolidColorBrush(colour);
            brush.Freeze();
            foreach (var name in names) target[name] = brush;
        }
        Set(Backgrounds, back);
        Set(Inks, ink);
        Set(["Blue", "BlueDown"], button);
        Set(["OnBlue", "OnBlue2"], buttonInk);
    }

    /// <summary>The title bar belongs to Windows, which has to be told.</summary>
    public static void TitleBar(Window window, bool dark)
    {
        if (new WindowInteropHelper(window).Handle is var handle && handle == 0) return;
        int on = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, 20, ref on, 4); // older Windows 10 does not know this and keeps a light bar
    }

    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(nint window, int what, ref int value, int size);
}

/// <summary>A picture beside words that already say the same, so screen readers skip it.</summary>
public sealed class Icon : TextBlock
{
    protected override AutomationPeer? OnCreateAutomationPeer() => null;
}
