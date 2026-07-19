using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace ExacodePowerToys.Services;

/// <summary>
/// Reads the current selection from ANY app and pastes a replacement back over it.
///
/// The blocking work (synthetic Ctrl+C/Ctrl+V, clipboard I/O, UI Automation) runs on a
/// dedicated STA background thread — never the UI/Dispatcher thread. That is deliberate:
/// clipboard hand-off between apps is driven by synchronous cross-process SendMessage
/// traffic, so if the thread that owns our windows blocks here, the SOURCE app blocks
/// waiting on it and Windows flags it "Not Responding". Keeping the UI thread free to pump
/// messages lets that hand-off complete instantly.
/// </summary>
public static class TextCapture
{
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    private const ushort VK_CONTROL = 0x11, VK_MENU = 0x12, VK_SHIFT = 0x10, VK_C = 0x43, VK_V = 0x56;
    private const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x0002;

    public static (int X, int Y) CursorPos()
    {
        GetCursorPos(out var p);
        return (p.X, p.Y);
    }

    /// <summary>Read the selected text without freezing the caller's thread. Empty string means "nothing was selected".</summary>
    public static Task<(string text, int x, int y)> CaptureSelectionAsync() => RunStaAsync(CaptureSelectionCore);

    /// <summary>Paste <paramref name="text"/> over the current selection without freezing the caller's thread.</summary>
    public static Task ReplaceSelectionAsync(string text) => RunStaAsync(() => { ReplaceSelectionCore(text); return true; });

    // --- capture ----------------------------------------------------------
    private static (string text, int x, int y) CaptureSelectionCore()
    {
        var cursor = CursorPos();

        // Fast path: read the selection directly via UI Automation — no clipboard, no
        // synthetic keystrokes, so nothing to race or restore. Many native apps support it;
        // web content (Chrome) usually doesn't, and falls through to the clipboard path.
        var direct = TryReadSelectionViaUia();
        if (!string.IsNullOrWhiteSpace(direct)) return (direct, cursor.X, cursor.Y);

        var saved = GetClipboard();
        uint seqBefore = GetClipboardSequenceNumber();

        ReleaseModifiers();          // drop the physically-held hotkey modifiers first
        SendCombo(VK_CONTROL, VK_C); // Ctrl+C

        // Wait for the copy to actually land instead of a fixed guess: the clipboard
        // sequence number bumps on every change. If it never bumps, nothing was selected.
        if (!WaitForClipboardChange(seqBefore, TimeSpan.FromMilliseconds(600)))
            return ("", cursor.X, cursor.Y);

        var selected = GetClipboard();
        SetClipboard(saved);         // restore (text only — MVP limitation)
        return (selected, cursor.X, cursor.Y);
    }

    private static string? TryReadSelectionViaUia()
    {
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused is null) return null;
            if (!focused.TryGetCurrentPattern(TextPattern.Pattern, out var pattern)) return null;

            var sb = new StringBuilder();
            foreach (var range in ((TextPattern)pattern).GetSelection())
                sb.Append(range.GetText(-1));
            return sb.ToString();
        }
        catch
        {
            return null;  // element went away, pattern unsupported, timeout — fall back to clipboard
        }
    }

    // --- replace ----------------------------------------------------------
    private static void ReplaceSelectionCore(string text)
    {
        ReleaseModifiers();
        SetClipboard(text);
        Thread.Sleep(40);            // let the clipboard settle before pasting (off the UI thread)
        SendCombo(VK_CONTROL, VK_V); // Ctrl+V over the still-highlighted selection
    }

    // --- input (SendInput) ------------------------------------------------
    private static void SendCombo(ushort modifier, ushort key) => SendKeys(
        Key(modifier, up: false), Key(key, up: false), Key(key, up: true), Key(modifier, up: true));

    private static void ReleaseModifiers()
    {
        // Release whatever the user is physically holding so the synthetic combo is clean.
        SendKeys(Key(VK_CONTROL, up: true), Key(VK_MENU, up: true), Key(VK_SHIFT, up: true));
        Thread.Sleep(40);
    }

    private static INPUT Key(ushort vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 } },
    };

    private static void SendKeys(params INPUT[] inputs) =>
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());

    // --- clipboard --------------------------------------------------------
    private static bool WaitForClipboardChange(uint seqBefore, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (GetClipboardSequenceNumber() != seqBefore)
            {
                Thread.Sleep(10);  // small settle so the data is fully rendered before we read
                return true;
            }
            Thread.Sleep(15);
        }
        return false;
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
                else Clipboard.SetText(text);  // copy: true → OLE-flushed, so it survives this thread exiting
                return;
            }
            catch { Thread.Sleep(20); }
        }
    }

    // --- STA runner -------------------------------------------------------
    /// <summary>Run <paramref name="work"/> on a short-lived STA thread (WPF Clipboard/UIA require STA) and await the result.</summary>
    private static Task<T> RunStaAsync<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.SetResult(work()); }
            catch (Exception ex) { tcs.SetException(ex); }
        })
        {
            IsBackground = true,
            Name = "EPT_TextCapture",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }

    // --- SendInput interop types -----------------------------------------
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion u; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT { public uint uMsg; public ushort wParamL, wParamH; }
}
