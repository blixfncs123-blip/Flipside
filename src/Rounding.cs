namespace Flipside;

/// <summary>
/// The corners of every app's windows. Windows 11 draws them itself and knows three kinds: square, a little round and round. Any program may ask for one of those for any window,
/// so they stay smooth and keep their shadow. Other sizes only exist by changing Windows' own drawing from the inside, and Flipside doesn't do that.
/// </summary>
public static class Rounding
{
    public static readonly string[] Kinds = { "Each app's own", "Square", "A little", "Round" }; static readonly HashSet<IntPtr> done = new(); static string was = "";
    public static bool Can => !Win.Ten;
    static int Code => Array.IndexOf(Kinds, Config.I.WindowCorners) switch { 1 => 1, 2 => 3, 3 => 2, _ => 0 };
    /// <summary>How round a window's corner is, for what's drawn on top of one. Someone who has another program that makes them rounder can say how much.</summary>
    public static float Size => !Can ? 0 : Config.I.CornerSize > 0 ? Config.I.CornerSize : Code switch { 1 => 0, 3 => 4, _ => Win.Corner };
    static void Set(IntPtr h, int code) => N.DwmSetWindowAttribute(h, 33, ref code, 4);

    /// <summary>Called with the open windows whenever one opens, closes or comes to the front.</summary>
    public static void Sync(List<IntPtr> wins)
    {
        if (!Can || Film.On) return; int code = Code; string now = Config.I.WindowCorners + Config.I.LeaveAlone.Count; if (code == 0 && done.Count == 0) { was = now; return; }
        if (now != was) { was = now; foreach (var h in done) if (code == 0 || Alone.Has(h)) Set(h, 0); done.Clear(); if (code == 0) return; }
        var front = N.GetForegroundWindow(); foreach (var h in wins) if ((done.Add(h) || h == front) && !Alone.Has(h)) Set(h, code); // some apps choose their own again when they come to the front
        done.RemoveWhere(h => !N.IsWindow(h));
    }
    /// <summary>When Flipside quits, every window goes back to the way Windows draws it.</summary>
    public static void Stop() { foreach (var h in done) if (N.IsWindow(h)) Set(h, 0); done.Clear(); was = ""; }
}
