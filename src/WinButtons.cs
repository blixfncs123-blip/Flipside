using System.Runtime.InteropServices;

namespace Flipside;

/// <summary>
/// Red, yellow and green buttons on other programs' windows. Each set is a tiny window of Flipside's own that sits exactly over the
/// original buttons and sends the normal minimise, maximise or close request. Nothing is loaded into the other program.
/// Windows whose buttons can't be found (or that run as administrator) simply keep their own.
/// </summary>
public static class WinButtons
{
    sealed class Set
    {
        public IntPtr Target, Hwnd; public int W, H; public bool CanMin, CanMax, Known, Zoomed, Active, Shown, Dirty = true, Inside, Moved; public uint Dpi; public int Hot = -1, Down = -1, Tries; public long ShowAt, SampleAt;
        public byte[] Column; public RECT Frame; public int X, Y;
    }
    static readonly Dictionary<IntPtr, Set> sets = new(), byHwnd = new(); static readonly HookProc hook = Event; static readonly N.WndProc proc = Proc;
    static bool started, queued, first = true; static uint thread;
    const string Cls = "FlipsideWindowButtons"; const uint Tick = 0x8001;

    delegate void HookProc(IntPtr h, uint ev, IntPtr w, int obj, int child, uint th, uint time);
    [DllImport("user32")] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, HookProc p, uint pid, uint tid, uint f);
    [DllImport("user32")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("user32")] static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32")] static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("user32")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr p);
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern bool ReleaseCapture();
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint op);
    [DllImport("user32")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dc, ref POINT at, ref SIZE size, IntPtr src, ref POINT from, uint key, ref uint blend, uint flags);
    [DllImport("user32")] static extern bool GetMonitorInfo(IntPtr m, ref MI i);
    [StructLayout(LayoutKind.Sequential)] struct MI { public int cb; public RECT mon, work; public uint f; }

    public static void Start()
    {
        if (started) { Poke(); return; } started = true;
        new Thread(() =>
        {
            thread = GetCurrentThreadId(); var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = N.GetModuleHandle(null), lpszClassName = Cls, hCursor = N.LoadCursor(0, 32512) }; N.RegisterClassEx(ref wc);
            SetWinEventHook(3, 3, 0, hook, 0, 0, 2); SetWinEventHook(0x16, 0x17, 0, hook, 0, 0, 2); SetWinEventHook(0x8001, 0x8004, 0, hook, 0, 0, 2); SetWinEventHook(0x800B, 0x800B, 0, hook, 0, 0, 2); SetWinEventHook(0x8017, 0x8018, 0, hook, 0, 0, 2);
            SetTimer(0, 0, 400, 0); Safe(Sync); first = false;
            while (GetMessage(out var m, 0, 0, 0) > 0) { if (m.hwnd == 0 && m.message is Tick or 0x113) { queued = false; Safe(Sync); } else DispatchMessage(ref m); }
        }) { IsBackground = true, Name = "window buttons" }.Start();
    }
    static void Safe(Action a) { try { a(); } catch (Exception e) { Log.Write("buttons " + e.Message); } }
    static void Poke() { if (queued || thread == 0) return; queued = true; PostThreadMessage(thread, Tick, 0, 0); }
    static void Event(IntPtr h, uint ev, IntPtr w, int obj, int child, uint th, uint time)
    {
        if (obj != 0 || child != 0) return;
        if (ev == 0x800B) { if (sets.TryGetValue(w, out var s)) Safe(() => Follow(s)); return; } // moved: keep up straight away
        if (byHwnd.ContainsKey(w)) return;
        if (ev == 0x8001) { if (sets.ContainsKey(w)) Remove(sets[w]); return; }
        if (ev is 0x16 or 0x8003 or 0x8017 && sets.TryGetValue(w, out var q)) Hide(q);
        Poke();
    }

    static bool Wanted(IntPtr h)
    {
        if (!Apps.IsAppWindow(h) || N.IsIconic(h)) return false;
        N.GetWindowThreadProcessId(h, out uint pid); if (pid == Environment.ProcessId) return false;
        var mi = new MI { cb = Marshal.SizeOf<MI>() }; GetMonitorInfo(N.MonitorFromWindow(h, 2), ref mi); var f = N.Frame(h);
        bool covers = f.L <= mi.mon.L && f.T <= mi.mon.T && f.R >= mi.mon.R && f.B >= mi.mon.B; return !covers || N.IsZoomed(h) && ((long)N.GetWindowLongPtr(h, -16) & 0xC00000) != 0; // leave full-screen games and videos alone
    }

    static void Sync()
    {
        if (!Config.I.WindowButtons) { foreach (var s in sets.Values.ToArray()) Remove(s); return; }
        long now = Environment.TickCount64; var live = new HashSet<IntPtr>(); var fg = N.GetForegroundWindow(); var order = new List<IntPtr>(); N.EnumWindows((h, _) => { if (order.Count < 24 && Wanted(h)) order.Add(h); return true; }, 0);
        foreach (var h in order)
        {
            live.Add(h); if (!sets.TryGetValue(h, out var s)) sets[h] = s = new Set { Target = h, ShowAt = first ? 0 : now + 280, Zoomed = N.IsZoomed(h), Dpi = GetDpiForWindow(h) };
            bool z = N.IsZoomed(h); uint dpi = GetDpiForWindow(h); if (z != s.Zoomed || dpi != s.Dpi) { s.Zoomed = z; s.Dpi = dpi; s.Known = false; s.Tries = 0; Hide(s); s.ShowAt = now + 280; }
            if (now < s.ShowAt) continue;
            bool act = h == fg || N.GetAncestor(fg, 3) == h; if (act != s.Active) { s.Active = act; s.Dirty = true; s.SampleAt = now + 60; if (!s.Known) s.Tries = 0; }
            if (!s.Known) { if (s.Tries++ > 4) continue; s.Known = Find(s); if (!s.Known) { Hide(s); continue; } s.SampleAt = 0; }
            Follow(s); if (WinAnim.Busy) { s.SampleAt = Math.Min(s.SampleAt, now + 100); if (s.Column == null) continue; } else if (now >= s.SampleAt && (act || s.Column == null || s.Dirty)) { Sample(s); s.SampleAt = now + 900; }
            if (s.Column == null) continue; if (s.Dirty) Paint(s); Stack(s);
        }
        foreach (var s in sets.Values.ToArray()) if (!live.Contains(s.Target)) { if (N.IsWindow(s.Target)) { Hide(s); s.ShowAt = now + 280; } else Remove(s); }
    }

    // ---------- finding the original buttons ----------

    /// <summary>Asks the window what is under a point, exactly as Windows does whenever the mouse moves.</summary>
    static int Hit(IntPtr h, int x, int y) => N.SendMessageTimeout(h, 0x84, 0, (IntPtr)(int)(((y & 0xFFFF) << 16) | (x & 0xFFFF)), 2, 40, out var r) == 0 ? -1 : (int)r;
    static bool Find(Set s)
    {
        var f = Frame(s.Target); float k = s.Dpi / 96f; int far = 0, y = f.T + (int)(14 * k); bool any = false, max = false, min = false;
        for (int i = 2; i < 220 * k; i += 3) { int q = Hit(s.Target, f.R - i, y); if (q == -1) return false; if (q is 8 or 9 or 20) { far = i; any |= q == 20; max |= q == 9; min |= q == 8; } else if (any && i - far > 12 * k) break; }
        int h = 0; if (any) for (int i = 0; i < 48 * k; i += 2) if (Hit(s.Target, f.R - (int)(16 * k), f.T + i) == 20) h = i + 2;
        if (any) { if (DwmGetWindowAttribute5(s.Target, out var cap) && N.GetWindowRect(s.Target, out var wr) && cap.R > cap.L) { int l = f.R - (wr.L + cap.L) - (s.Zoomed ? 0 : (int)(8 * k)); if (l > far && l < 230 * k) far = l; } }
        else
        {
            // these two draw their own buttons, always the same size
            if (N.Class(s.Target) == "CabinetWClass") { far = (int)(139 * k); h = (int)(32 * k); } else if ((Apps.Identify(s.Target).exe ?? "").EndsWith("\\Discord.exe", StringComparison.OrdinalIgnoreCase)) { far = (int)(108 * k); h = (int)(32 * k); } else return false;
            max = min = true;
        }
        long st = (long)N.GetWindowLongPtr(s.Target, -16); s.CanMin = min && (st & 0x20000) != 0; s.CanMax = max && (st & 0x10000) != 0; s.W = far; s.H = Math.Clamp(h, (int)(28 * k), (int)(44 * k)); s.Dirty = true; return s.W > 20 * k;
    }
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);
    static bool DwmGetWindowAttribute5(IntPtr h, out RECT r) => DwmGetWindowAttribute(h, 5, out r, 16) == 0;
    static RECT Frame(IntPtr h)
    {
        var f = N.Frame(h); if (!N.IsZoomed(h)) return f; var mi = new MI { cb = Marshal.SizeOf<MI>() }; GetMonitorInfo(N.MonitorFromWindow(h, 2), ref mi); return new RECT(Math.Max(f.L, mi.work.L), Math.Max(f.T, mi.work.T), Math.Min(f.R, mi.work.R), Math.Min(f.B, mi.work.B));
    }

    // ---------- placing ----------

    static void Follow(Set s)
    {
        if (!s.Known || s.Hwnd == 0) return; if (N.IsZoomed(s.Target) != s.Zoomed) { Hide(s); Poke(); return; }
        var f = Frame(s.Target); int x = f.R - s.W, y = f.T; if (x == s.X && y == s.Y) return; s.X = x; s.Y = y; if (s.Shown) N.SetWindowPos(s.Hwnd, 0, x, y, 0, 0, N.SWP_NOSIZE | N.SWP_NOZORDER | N.SWP_NOACTIVATE);
    }
    static void Stack(Set s)
    {
        var above = N.GetWindow(s.Target, 3); if (above == s.Hwnd && s.Shown) return; bool top = Top(s.Target);
        if (above == 0 || !top && Top(above)) above = 0; else if (above == s.Hwnd) above = 0;
        N.SetWindowPos(s.Hwnd, above == 0 && top ? N.TOPMOST : above, s.X, s.Y, s.W, s.H, N.SWP_NOACTIVATE | N.SWP_SHOW | (N.GetWindow(s.Target, 3) == s.Hwnd ? N.SWP_NOZORDER : 0)); s.Shown = true;
    }
    static bool Top(IntPtr h) => ((long)N.GetWindowLongPtr(h, -20) & 8) != 0;
    static void Hide(Set s) { if (s.Shown) { N.ShowWindow(s.Hwnd, 0); s.Shown = false; } s.Inside = false; s.Hot = s.Down = -1; }
    static void Remove(Set s) { sets.Remove(s.Target); if (s.Hwnd != 0) { byHwnd.Remove(s.Hwnd); DestroyWindow(s.Hwnd); } }

    // ---------- drawing ----------

    /// <summary>Copies the title bar's own colour from just beside the buttons, so the patch blends in.</summary>
    static unsafe void Sample(Set s)
    {
        var f = Frame(s.Target); int n = 28, x0 = f.R - s.W - n - 1; if (x0 < f.L) return;
        foreach (var y in new[] { f.T + 6, f.T + s.H - 6 }) if (N.GetAncestor(N.WindowFromPoint(new POINT { X = x0 + n / 2, Y = y }), 2) != s.Target) { if (s.Column == null) s.SampleAt = 0; return; }
        var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = n, biHeight = -s.H, biPlanes = 1, biBitCount = 32 }; var sc = GetDC(0); var dc = N.CreateCompatibleDC(0); var bmp = N.CreateDIBSection(dc, ref bi, 0, out var bits, 0, 0); var old = N.SelectObject(dc, bmp);
        BitBlt(dc, 0, 0, n, s.H, sc, x0, f.T, 0xCC0020); byte* p = (byte*)bits; int best = 0; double bestV = double.MaxValue;
        for (int x = 0; x < n; x++) { double v = 0; for (int y = 4; y < s.H - 3; y++) for (int c = 0; c < 3; c++) v += Math.Abs(p[(y * n + x) * 4 + c] - p[((y - 1) * n + x) * 4 + c]); if (v < bestV - .5) { bestV = v; best = x; } } // the plainest strip, so text or icons are never smeared across
        var col = new byte[s.H * 3]; for (int y = 0; y < s.H; y++) for (int c = 0; c < 3; c++) col[y * 3 + c] = p[(y * n + best) * 4 + c];
        N.SelectObject(dc, old); N.DeleteObject(bmp); N.DeleteDC(dc); ReleaseDC(0, sc);
        if (s.Column == null || !s.Column.AsSpan().SequenceEqual(col)) { s.Column = col; s.Dirty = true; }
    }

    static (float cx, float cy, float r, float gap) Dots(Set s) { float k = s.Dpi / 96f; return (s.W - 56 * k, Math.Min(s.H / 2f, 16 * k), 6 * k, 20 * k); }
    static bool Has(Set s, int i) => i == 0 || (i == 1 ? s.CanMin : s.CanMax);
    static unsafe void Paint(Set s)
    {
        if (s.Column == null || s.Column.Length < s.H * 3) return;
        if (s.Hwnd == 0) { s.Hwnd = N.CreateWindowEx(0x80000 | 0x80 | 0x08000000, Cls, "", 0x80000000, 0, 0, s.W, s.H, 0, 0, N.GetModuleHandle(null), 0); byHwnd[s.Hwnd] = s; var f0 = Frame(s.Target); s.X = f0.R - s.W; s.Y = f0.T; }
        int w = s.W, h = s.H; float k = s.Dpi / 96f; var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 }; var dc = N.CreateCompatibleDC(0); var bmp = N.CreateDIBSection(dc, ref bi, 0, out var bits, 0, 0); var old = N.SelectObject(dc, bmp); byte* p = (byte*)bits;
        int mid = h / 2 * 3; bool dark = s.Column[mid] * .11f + s.Column[mid + 1] * .59f + s.Column[mid + 2] * .3f < 128; var (cx, cy, r, gap) = Dots(s); bool lit = s.Active || s.Inside; bool plain = w < 70 * k;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float b = s.Column[y * 3], g = s.Column[y * 3 + 1], R = s.Column[y * 3 + 2], a = 1;
            if (!s.Zoomed) { if (x >= w - 1) a = 0; float rr = Win.Corner * k, ex = x + .5f - (w - rr), ey = rr - y - .5f; if (ex > 0 && ey > 0) a = Math.Min(a, Math.Clamp(rr - .5f - MathF.Sqrt(ex * ex + ey * ey), 0, 1)); }
            for (int i = 0; i < 3; i++)
            {
                if (plain && i > 0) break; float ox = plain ? w / 2f : cx + i * gap, dx = x + .5f - ox, dy = y + .5f - cy; if (Math.Abs(dx) > r + 1 || Math.Abs(dy) > r + 1) continue;
                float d = MathF.Sqrt(dx * dx + dy * dy), cov = Math.Clamp(r + .5f - d, 0, 1); bool on = lit && Has(s, i); float grey = dark ? 78 : 206;
                var (cr, cg, cb) = !on ? (grey, grey, grey + 2) : i == 0 ? (255f, 95f, 87f) : i == 1 ? (254f, 188f, 46f) : (40f, 200f, 64f); float rim = Math.Clamp(d - r + 1.4f * k, 0, 1) * .13f, dim = (s.Down == i && s.Hot == i ? .72f : 1) * (1 - rim); cr *= dim; cg *= dim; cb *= dim;
                if (on && s.Inside) { float t = Glyph(i, dx / k, dy / k, s.Zoomed, k) * .62f; cr *= 1 - t; cg *= 1 - t; cb *= 1 - t; }
                R += (cr - R) * cov; g += (cg - g) * cov; b += (cb - b) * cov;
            }
            byte* q = p + (y * w + x) * 4; q[0] = (byte)(b * a); q[1] = (byte)(g * a); q[2] = (byte)(R * a); q[3] = (byte)(255 * a);
        }
        var at = new POINT { X = s.X, Y = s.Y }; var size = new SIZE { W = w, H = h }; var from = new POINT(); uint blend = 0x01FF0000; UpdateLayeredWindow(s.Hwnd, 0, ref at, ref size, dc, ref from, 0, ref blend, 2);
        N.SelectObject(dc, old); N.DeleteObject(bmp); N.DeleteDC(dc); s.Dirty = false;
    }
    static float Glyph(int i, float x, float y, bool zoomed, float k)
    {
        float C(float d) => Math.Clamp((.62f - d) * k + .5f, 0, 1);
        float ax = Math.Abs(x), ay = Math.Abs(y); if (i == 0) return MathF.Max(ax, ay) > 3 ? 0 : C(Math.Abs(ax - ay) * .7071f);
        if (i == 1) return ax > 3.6f ? 0 : C(ay);
        float t = x + y; float u = (x - y); if (zoomed) { t = Math.Abs(t); u = Math.Abs(u); return ax < 3.6f && ay < 3.6f && (x > .4f && y < -.4f && x - y < 4.4f || x < -.4f && y > .4f && y - x < 4.4f) ? 1 : 0; } // two small triangles: apart = grow, together = shrink
        return ax < 3f && ay < 3f && Math.Abs(t) > 1.2f ? 1 : 0;
    }

    // ---------- mouse ----------

    static int Pick(Set s, int x) { if (s.W < 70 * s.Dpi / 96f) return 0; var (cx, _, _, gap) = Dots(s); int i = (int)MathF.Floor((x - cx + gap / 2) / gap); return x < cx - gap * .75f ? -1 : Math.Clamp(i, 0, 2); }
    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        if (!byHwnd.TryGetValue(h, out var s)) return N.DefWindowProc(h, m, w, l);
        int x = (short)((long)l & 0xFFFF), y = (short)(((long)l >> 16) & 0xFFFF);
        switch (m)
        {
            case 0x21: return 3; // never takes the keyboard
            case 0x200:
                if (!s.Inside) { s.Inside = true; var t = new TRACKMOUSEEVENT { cbSize = Marshal.SizeOf<TRACKMOUSEEVENT>(), dwFlags = 2, hwndTrack = h }; N.TrackMouseEvent(ref t); s.Hot = -2; }
                int hot = y < 0 || y >= s.H || x < 0 || x >= s.W ? -1 : Pick(s, x); if (hot != s.Hot) { s.Hot = hot; Safe(() => Paint(s)); } return 0;
            case 0x2A3: s.Inside = false; s.Hot = -1; Safe(() => Paint(s)); return 0;
            case 0x201 or 0x203:
                s.Down = Pick(s, x); if (s.Down < 0) { N.SetForegroundWindow(s.Target); N.PostMessage(s.Target, 0xA1, 2, (IntPtr)(int)(((s.Y + y) << 16) | ((s.X + x) & 0xFFFF))); return 0; } // beside the dots it is still title bar: drag from here
                N.SetCapture(h); Safe(() => Paint(s)); return 0;
            case 0x202:
                int d = s.Down; s.Down = -1; ReleaseCapture(); if (d >= 0 && x >= 0 && x < s.W && y >= 0 && y < s.H && Pick(s, x) == d && Has(s, d)) N.PostMessage(s.Target, 0x112, d == 0 ? 0xF060 : d == 1 ? 0xF020 : N.IsZoomed(s.Target) ? 0xF120 : 0xF030, 0);
                Safe(() => Paint(s)); return 0;
        }
        return N.DefWindowProc(h, m, w, l);
    }
}
