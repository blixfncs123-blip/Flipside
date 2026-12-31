using System.Runtime.InteropServices;

namespace Flipside;

/// <summary>
/// Hot corners: push the mouse into a corner of the screen, hold it there for a moment, and something happens.
/// Off until a corner is given something to do. It only looks at where the mouse is, and never while a button is down,
/// a game or video fills that screen, or a game has hidden the mouse.
/// </summary>
public static class Corners
{
    public static readonly string[] Names = { "Top left", "Top right", "Bottom left", "Bottom right" };
    public static readonly string[] Choices = { "Nothing", "Search", "All apps", "Control Centre", "Show the desktop", "All open windows", "Notifications", "Lock the PC" };
    const int Look = 40, Hold = 160, Near = 2, Away = 60; // milliseconds between looks, how long to stay, how close counts, how far to go before it can happen again

    static Thread thread; static readonly AutoResetEvent kick = new(false); static volatile bool on;
    public static string Of(int i) => Config.I.Corners is { } c && i < c.Length && Array.IndexOf(Choices, c[i]) > 0 ? c[i] : Choices[0];
    public static void Set(int i, string what) { var c = new string[4]; for (int k = 0; k < 4; k++) c[k] = Of(k); c[i] = what; Config.I.Corners = c; Config.Changed(); }

    public static void Apply()
    {
        on = !Film.On && (lesson != null || Enumerable.Range(0, 4).Any(i => Of(i) != Choices[0])); if (on && thread == null) { thread = new Thread(Loop) { IsBackground = true, Name = "corners" }; thread.Start(); } kick.Set();
    }

    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int Size, Flags; public IntPtr Cursor; public POINT At; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO c);
    static bool Mouse(out POINT p)
    {
        if (pretend is { } q) { p = q; return true; } var c = new CURSORINFO { Size = Marshal.SizeOf<CURSORINFO>() }; bool ok = GetCursorInfo(ref c) && (c.Flags & 1) != 0; p = c.At; return ok && ((N.GetAsyncKeyState(1) | N.GetAsyncKeyState(2) | N.GetAsyncKeyState(4)) & 0x8000) == 0;
    }

    static void Loop()
    {
        int at = -1, since = 0; POINT fired = default; bool wait = false;
        while (true)
        {
            if (!on) { at = -1; wait = false; kick.WaitOne(); continue; }
            Thread.Sleep(Look);
            try
            {
                if (!Mouse(out var p)) { at = -1; continue; }
                if (wait) { if (Math.Abs(p.X - fired.X) < Away && Math.Abs(p.Y - fired.Y) < Away) continue; wait = false; }
                var (d, i) = Find(p); var learn = lesson; if (i < 0 || learn == null && Of(i) == Choices[0]) { at = -1; continue; }
                if (at != i) { at = i; since = Environment.TickCount; continue; } if (Environment.TickCount - since < Hold) continue;
                at = -1; wait = true; fired = p; if (learn != null) { if (d.Main) learn(i); continue; } var what = Of(i); Ui.Post(() => Go(what, d));
            }
            catch (Exception e) { Log.Write("corners: " + e.Message); Thread.Sleep(1000); }
        }
    }

    /// <summary>Which corner this is, or -1. Corners that lead on to another screen don't count, so moving between screens never sets one off.</summary>
    public static (Display d, int i) Find(POINT p)
    {
        foreach (var d in Gpu.Displays)
        {
            var m = d.Mon; if (p.X < m.L || p.X >= m.R || p.Y < m.T || p.Y >= m.B) continue;
            bool l = p.X - m.L < Near, r = m.R - 1 - p.X < Near, t = p.Y - m.T < Near, b = m.B - 1 - p.Y < Near; if (!(l || r) || !(t || b)) return (d, -1);
            int x = l ? m.L : m.R - 1, y = t ? m.T : m.B - 1; if (Any(l ? m.L - 1 : m.R, y) || Any(x, t ? m.T - 1 : m.B)) return (d, -1); return (d, (t ? 0 : 2) + (l ? 0 : 1));
        }
        return (null, -1);
    }
    static volatile Action<int> lesson;
    /// <summary>While the tutorial is open, corners tell it which one was found instead of doing their job.</summary>
    public static void Learn(Action<int> a) { lesson = a; Apply(); }
    /// <summary>A corner of this screen that doesn't lead on to another one, or -1.</summary>
    public static int Free(Display d) => new[] { 3, 1, 2, 0 }.FirstOrDefault(i => Find(new POINT { X = i % 2 == 0 ? d.Mon.L : d.Mon.R - 1, Y = i < 2 ? d.Mon.T : d.Mon.B - 1 }).i == i, -1);
    static bool Any(int x, int y) => Gpu.Displays.Any(o => x >= o.Mon.L && x < o.Mon.R && y >= o.Mon.T && y < o.Mon.B);

    static void Go(string what, Display d)
    {
        if (App.Welcoming != 0 || !Config.I.CornersFull && Apps.Filled(true).Contains(d)) { if (dry) Log.Write($"corner {what} skipped, busy screen"); return; }
        if (dry) { Log.Write($"corner {what} on the screen at {d.Mon.L}"); return; }
        switch (what)
        {
            case "Search": if (!App.Search.Visible) { App.ClosePopovers(); App.Search.Toggle(null, d); } break;
            case "All apps": if (!App.Search.Visible) { App.ClosePopovers(); App.Search.Toggle("Apps", d); } break;
            case "Control Centre": bool was = App.Control.Visible; App.ClosePopovers(); if (!was) { App.OpenedAt = Environment.TickCount64; App.Control.Open("main", "cc", d.Mon.R - (int)(10 * d.Scale), d); } break;
            case "Show the desktop": Actions.Desktop(); break;
            case "All open windows": Actions.TaskView(); break;
            case "Notifications": Actions.Notifications(); break;
            case "Lock the PC": Actions.Lock(); break;
        }
    }

    // ---------- only for the test script ----------

    static POINT? pretend; static bool dry;
    /// <summary>"set a|b|c|d" (not saved), "dry on", "dry off", "mouse x y" or "mouse real": the real mouse is never moved.</summary>
    public static void Test(string s)
    {
        var a = s.Split(' '); if (a[0] == "set") { Config.I.Corners = s[4..].Split('|'); Apply(); } else if (a[0] == "dry") dry = a[1] == "on"; else if (a[1] == "real") pretend = null; else pretend = new POINT { X = int.Parse(a[1]), Y = int.Parse(a[2]) };
    }
}
