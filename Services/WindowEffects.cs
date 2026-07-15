using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ExacodeQuickRevise.Services;

/// <summary>
/// Win11 DWM helpers so a frameless (WindowStyle=None) window gets native rounded
/// corners and a real drop shadow. This replaces the old AllowsTransparency + manual
/// DropShadowEffect approach, whose transparent margin flattened to an opaque white
/// box in screenshots (the captured rect didn't match the rounded card on screen).
/// </summary>
public static class WindowEffects
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;  // Win11 build 22000+
    private const int DWMWCP_ROUND = 2;

    /// <summary>Ask DWM to round this window's corners. No-op on pre-Win11 (stays square).</summary>
    public static void EnableRoundedCorners(Window window)
        => EnableRoundedCorners(new WindowInteropHelper(window).EnsureHandle());

    /// <summary>Round the corners of any HWND (e.g. a WinForms tray-menu popup).</summary>
    public static void EnableRoundedCorners(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        int pref = DWMWCP_ROUND;
        try { DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)); }
        catch { /* older Windows: attribute unsupported, leave square */ }
    }
}
