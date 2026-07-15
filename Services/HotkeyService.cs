using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace ExacodeQuickRevise.Services;

/// <summary>
/// Registers a global hotkey (e.g. "ctrl+alt+c") on a hidden message window and
/// raises <see cref="Pressed"/> on the UI thread when it fires.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const int WM_HOTKEY = 0x0312, HotkeyId = 0xB001;
    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8;

    private readonly HwndSource _source;
    private bool _registered;

    public event Action? Pressed;

    public HotkeyService()
    {
        _source = new HwndSource(new HwndSourceParameters("EQR_HotkeyWindow")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
        });
        _source.AddHook(WndProc);
    }

    public bool Register(string hotkey)
    {
        Unregister();
        if (!TryParse(hotkey, out var mods, out var vk)) return false;
        _registered = RegisterHotKey(_source.Handle, HotkeyId, mods, vk);
        return _registered;
    }

    public void Unregister()
    {
        if (_registered)
        {
            UnregisterHotKey(_source.Handle, HotkeyId);
            _registered = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            Pressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    /// <summary>Parse "ctrl+alt+c" into Win32 modifier flags + virtual-key code.</summary>
    public static bool TryParse(string hotkey, out uint mods, out uint vk)
    {
        mods = 0; vk = 0;
        var parts = hotkey.ToLowerInvariant().Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? keyPart = null;
        foreach (var p in parts)
        {
            switch (p)
            {
                case "ctrl" or "control": mods |= MOD_CONTROL; break;
                case "alt": mods |= MOD_ALT; break;
                case "shift": mods |= MOD_SHIFT; break;
                case "win" or "windows" or "meta": mods |= MOD_WIN; break;
                default: keyPart = p; break;
            }
        }
        if (keyPart is null) return false;

        if (keyPart.Length == 1 && char.IsLetterOrDigit(keyPart[0]))
        {
            vk = char.ToUpperInvariant(keyPart[0]);  // 'A'..'Z' / '0'..'9' == VK codes
            return true;
        }
        if (keyPart.StartsWith('f') && int.TryParse(keyPart[1..], out var n) && n is >= 1 and <= 24)
        {
            vk = (uint)(0x70 + (n - 1));  // VK_F1..VK_F24
            return true;
        }
        return false;
    }

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }
}
