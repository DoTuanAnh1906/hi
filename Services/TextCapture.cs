using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace ExacodeQuickRevise.Services;

/// <summary>
/// Captures the current selection from ANY app via the clipboard trick, and pastes
/// a replacement back over it.
/// Call from the UI (STA) thread — WPF Clipboard requires STA.
/// </summary>
public static class TextCapture
{
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    private const byte VK_CONTROL = 0x11, VK_MENU = 0x12, VK_SHIFT = 0x10, VK_C = 0x43, VK_V = 0x56;
    private const uint KEYUP = 0x0002;

    public static (int X, int Y) CursorPos()
    {
        GetCursorPos(out var p);
        return (p.X, p.Y);
    }

    public static (string text, int x, int y) CaptureSelection()
    {
        var cursor = CursorPos();
        var saved = GetClipboard();

        ReleaseModifiers();
        SetClipboard("");                 // sentinel so we can tell if a copy happened
        Send(VK_C);                       // Ctrl+C
        Thread.Sleep(150);                // let the foreground app update the clipboard

        var selected = GetClipboard();
        SetClipboard(saved);              // restore (text only — MVP limitation)
        return (selected, cursor.X, cursor.Y);
    }

    public static void ReplaceSelection(string text)
    {
        ReleaseModifiers();
        SetClipboard(text);
        Thread.Sleep(50);
        Send(VK_V);                       // Ctrl+V over the still-highlighted selection
    }

    // --- helpers ----------------------------------------------------------
    private static void Send(byte key)
    {
        keybd_event(VK_CONTROL, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, KEYUP, UIntPtr.Zero);
        keybd_event(VK_CONTROL, 0, KEYUP, UIntPtr.Zero);
    }

    private static void ReleaseModifiers()
    {
        keybd_event(VK_CONTROL, 0, KEYUP, UIntPtr.Zero);
        keybd_event(VK_MENU, 0, KEYUP, UIntPtr.Zero);
        keybd_event(VK_SHIFT, 0, KEYUP, UIntPtr.Zero);
        Thread.Sleep(40);
    }

    private static string GetClipboard()
    {
        for (int i = 0; i < 10; i++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch { Thread.Sleep(20); }
        }
        return "";
    }

    private static void SetClipboard(string text)
    {
        for (int i = 0; i < 10; i++)
        {
            try
            {
                if (string.IsNullOrEmpty(text)) Clipboard.Clear();
                else Clipboard.SetText(text);
                return;
            }
            catch { Thread.Sleep(20); }
        }
    }
}
