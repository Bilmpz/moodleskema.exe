using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using Moodleskema.Core;

namespace Moodleskema;

/// <summary>Follows Windows' light or dark app mode, with colours close to Windows 11's own.</summary>
internal static class Theme
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const int DwmUseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static bool IsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public static void Apply(ResourceDictionary resources, bool dark)
    {
        resources["Surface"] = Brush(dark ? "#FF202020" : "#FFF3F3F3");
        resources["Card"] = Brush(dark ? "#FF2B2B2B" : "#FFFFFFFF");
        resources["Stroke"] = Brush(dark ? "#1FFFFFFF" : "#14000000");
        resources["Hover"] = Brush(dark ? "#0FFFFFFF" : "#0A000000");
        resources["TextPrimary"] = Brush(dark ? "#FFFFFFFF" : "#E4000000");
        resources["TextSecondary"] = Brush(dark ? "#C5FFFFFF" : "#9E000000");
        resources["Accent"] = Brush(dark ? "#FF60CDFF" : "#FF005FB8");
        resources["OnAccent"] = Brush(dark ? "#FF000000" : "#FFFFFFFF");
    }

    public static Color StatusColor(IconStatus status, bool dark) => status switch
    {
        IconStatus.Now => Hex(dark ? "#FF6CCB5F" : "#FF0F7B0F"),
        IconStatus.Soon => Hex(dark ? "#FFFCE100" : "#FF9D5D00"),
        IconStatus.Deadline => Hex(dark ? "#FFFF99A4" : "#FFC42B1C"),
        IconStatus.Today => Hex(dark ? "#FFA9AAF2" : "#FF4F52B2"),
        _ => Hex("#FF8A8A8A"),
    };

    /// <summary>Red under 24 hours, amber under 3 days, otherwise grey.</summary>
    public static Color DeadlineColor(TimeSpan left, bool dark) =>
        left <= TimeSpan.FromHours(24) ? StatusColor(IconStatus.Deadline, dark)
        : left <= TimeSpan.FromDays(3) ? StatusColor(IconStatus.Soon, dark)
        : Hex(dark ? "#C5FFFFFF" : "#9E000000");

    public static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>Sets the status colour and its faint background on a window's own resources.</summary>
    public static void ApplyStatus(ResourceDictionary resources, IconStatus status, bool dark)
    {
        var color = StatusColor(status, dark);
        resources["StatusBrush"] = Frozen(color);
        resources["StatusBack"] = Frozen(Color.FromArgb(0x1F, color.R, color.G, color.B));
    }

    /// <summary>Gives a normal window a dark title bar when Windows is in dark mode.</summary>
    public static void ApplyTitleBar(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            var useDark = IsDark() ? 1 : 0;
            try
            {
                DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, DwmUseImmersiveDarkMode, ref useDark, sizeof(int));
            }
            catch (Exception)
            {
                // older Windows: keep the default title bar
            }
        };
    }
}
