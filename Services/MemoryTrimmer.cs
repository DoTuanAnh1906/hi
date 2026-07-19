using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace ExacodePowerToys.Services;

/// <summary>
/// Returns idle memory to the OS once the app goes back to sitting in the tray.
///
/// .NET frees garbage into its own heap but keeps the pages committed, so after a burst
/// (HTTP + JSON parse + building the popup) the working set stays high even though the
/// managed memory is free. On a mostly-idle tray app — especially on old hardware — we'd
/// rather give that RAM back. This does a compacting collect and then trims the working
/// set; the few MB it pages out are faulted back in on the next popup, which is a fine
/// trade for a tool that's idle most of the time.
/// </summary>
public static class MemoryTrimmer
{
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

    private static DispatcherTimer? _debounce;

    /// <summary>Ask for a trim soon. Coalesces bursts (loading → suggestions → close) into one pass.</summary>
    public static void RequestTrim()
    {
        _debounce ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _debounce.Stop();
        _debounce.Tick -= OnTick;
        _debounce.Tick += OnTick;
        _debounce.Start();
    }

    private static void OnTick(object? sender, EventArgs e)
    {
        _debounce!.Stop();
        // Off the UI thread: the collect can block briefly and there's no rush while idle.
        _ = Task.Run(Trim);
    }

    private static void Trim()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

        // min = max = -1 tells Windows to trim the working set down to what's actually in use.
        try { SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1)); }
        catch { /* best-effort; never let a trim crash the app */ }
    }
}
