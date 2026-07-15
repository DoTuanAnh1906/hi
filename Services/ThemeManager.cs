using System.Windows;
using Microsoft.Win32;

namespace ExacodeQuickRevise.Services;

/// <summary>Swaps the color ResourceDictionary for System / Light / Dark.</summary>
public static class ThemeManager
{
    public static bool IsDark(string theme) => theme switch
    {
        "dark" => true,
        "light" => false,
        _ => SystemUsesDark(),
    };

    public static void Apply(string theme)
    {
        var dark = IsDark(theme);
        var uri = new Uri($"Resources/Colors.{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative);
        var dict = new ResourceDictionary { Source = uri };

        var merged = Application.Current.Resources.MergedDictionaries;
        // Convention: slot 0 holds the active color dictionary.
        if (merged.Count > 0) merged[0] = dict;
        else merged.Insert(0, dict);
    }

    private static bool SystemUsesDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch
        {
            return false;
        }
    }
}
