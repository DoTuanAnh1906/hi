using Microsoft.Win32;

namespace ExacodeQuickRevise.Services;

/// <summary>Enables/disables "launch at Windows startup" via the current-user Run key.</summary>
public static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(RunKey);
        if (key is null) return;
        if (enabled)
            key.SetValue(AppInfo.Name, $"\"{Environment.ProcessPath}\"");
        else if (key.GetValue(AppInfo.Name) is not null)
            key.DeleteValue(AppInfo.Name, throwOnMissingValue: false);
    }

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(AppInfo.Name) is not null;
    }
}
