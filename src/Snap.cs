namespace Flipside;

/// <summary>
/// Lets screenshots see Flipside. Normally the glass is left out of every picture of the screen, because it has to look at
/// the screen behind itself. When a screenshot is about to be taken it holds its last picture for a few seconds and shows itself.
/// </summary>
public static class Snap
{
    static readonly HashSet<string> tools = new(StringComparer.OrdinalIgnoreCase) { "SnippingTool", "ScreenClippingHost", "ScreenSketch", "ShareX", "Greenshot", "Lightshot", "Flameshot", "PicPick" };
    static readonly object gate = new(); static volatile bool on; static bool tool; public static bool On => on; static long until; static IntPtr front;

    public static void Start() => Ui.Every(400, Look);

    /// <summary>Called from the keyboard's thread too, just before Windows hears about the key, so it only comes back once Flipside can be seen.</summary>
    public static void Show(int ms = 4000)
    {
        lock (gate)
        {
            until = Math.Max(until, Environment.TickCount64 + ms); if (on || App.InScreenshots) return;
            var all = Surface.All.ToArray(); if (!all.Any(s => s.OnScreen && s is not WinAnim)) return; // nothing to show, such as in a full-screen game
            on = true; foreach (var d in Gpu.Displays) d.Paused = true; // first, so the glass never sees itself
            foreach (var s in all) if (s is not WinAnim) s.ApplyAffinity(false);
        }
        Task.Run(() => { N.DwmFlush(); N.DwmFlush(); }).Wait(90); // until Windows has drawn it that way
    }
    static void Look()
    {
        var h = N.GetForegroundWindow();
        if (h != front) { front = h; try { N.GetWindowThreadProcessId(h, out uint pid); using var p = System.Diagnostics.Process.GetProcessById((int)pid); tool = tools.Contains(p.ProcessName); } catch { tool = false; } }
        if (tool) Show(1500);
        lock (gate)
        {
            if (!on || Environment.TickCount64 < until) return; on = false; if (App.InScreenshots) return;
            foreach (var s in Surface.All) s.ApplyAffinity(true);
        }
        Ui.After(80, () => { lock (gate) if (!on && !App.InScreenshots) foreach (var d in Gpu.Displays) d.Paused = false; });
    }
}
