using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Flipside;

/// <summary>
/// Windows grow out of their dock icon, pour back into it when minimised and shrink into it when closed.
/// Only a moving picture of the window is drawn: the program's own window is never touched. Works on the screen the dock is on;
/// other screens keep Windows' own animation. Never runs over a full-screen game.
/// </summary>
public sealed class WinAnim : Surface
{
    static WinAnim me; static readonly HookProc hook = Event; static ID3D11PixelShader ps;
    sealed class Pic { public ID3D11Texture2D T; public ID3D11ShaderResourceView V; public int W, H; public RECT Box; public bool Zoomed, Half; public long At; public void Free() { V?.Dispose(); T?.Dispose(); V = null; T = null; } }

    delegate void HookProc(IntPtr h, uint ev, IntPtr w, int obj, int child, uint th, uint time);
    [DllImport("user32")] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, HookProc p, uint pid, uint tid, uint f);
    [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
    [StructLayout(LayoutKind.Sequential)] struct ANIM { public int cb, on; }
    [DllImport("user32")] static extern bool SystemParametersInfo(uint a, uint b, ref ANIM p, uint f);

    public override bool UsesBackdrop => false; public static void Reveal(bool on) => me?.ApplyAffinity(!on);
    WinAnim() : base("Flipside Windows", Gpu.Mon.L, Gpu.Mon.T, Gpu.Mon.W, Gpu.Mon.H, true) { }
    public static void Begin()
    {
        me = new WinAnim(); ps = Gpu.Dev.CreatePixelShader(Gpu.Shader("win", "ps_5_0", Code));
        N.EnumWindows((h, _) => { if (Quick(h)) known.Add(h); return true; }, 0);
        SetWinEventHook(0x16, 0x17, 0, hook, 0, 0, 2); SetWinEventHook(3, 3, 0, hook, 0, 0, 2); SetWinEventHook(0x8001, 0x8003, 0, hook, 0, 0, 2); SetWinEventHook(0x8017, 0x8018, 0, hook, 0, 0, 2); Ui.Every(100, Track);
    }

    // ---------- Windows' own minimise animation, switched off only while ours is in use (never saved, put back on exit) ----------
    static int native = -1; static bool off;
    public static int Native() { if (native < 0) { var a = new ANIM { cb = 8 }; native = SystemParametersInfo(0x48, 8, ref a, 0) ? a.on : 1; } return native; }
    static void Quiet(bool q) { if (q == off) return; off = q; SetNative(q ? 0 : Native()); }
    public static void SetNative(int on) { var a = new ANIM { cb = 8, on = on }; SystemParametersInfo(0x49, 8, ref a, 0); }
    public static void Stop() { if (off) { off = false; SetNative(Native()); } }

    // ---------- keeping track ----------
    public static bool Busy => me?.playing == true;
    public static bool Want => me != null && Config.I.WindowAnimations && !Apps.Game;
    static readonly HashSet<IntPtr> known = new(); static IntPtr cur, prev; static RECT curR, prevR; static bool curZ, prevZ; static AppItem curI, prevI; static long switched;
    /// <summary>Windows that aren't in use but still lie open to view, so they can be animated too when they're closed or minimised.</summary>
    static readonly Dictionary<IntPtr, (RECT r, bool z, AppItem i)> open = new();
    static void Turned(IntPtr to) { if (cur != 0 && cur != to) open[cur] = (curR, curZ, curI); open.Remove(to); var r = N.Frame(to); foreach (var k in open.Keys.ToArray()) if (open[k].r.Hits(r)) open.Remove(k); }
    /// <summary>The last true picture of a window. It's what is shown whenever the screen can't be trusted to show that window.</summary>
    static readonly Dictionary<IntPtr, Pic> kept = new(); static (IntPtr h, Pic p, long at) cloak; static bool snapping; static (IntPtr h, long at) snapped;
    /// <summary>When each window last came up. A picture of the screen from before then shows whatever was in its place.</summary>
    static readonly Dictionary<IntPtr, int> since = new(); const int Settle = 180;
    static void Keep(IntPtr h, Pic p)
    {
        lock (Gpu.Lock)
        {
            if (kept.TryGetValue(h, out var o)) { if (o == p) return; Drop(h); }
            if (kept.Count >= Most) Drop(kept.Where(k => k.Value != me.pic).MinBy(k => k.Value.At).Key);
            p.At = Environment.TickCount64; kept[h] = p; foreach (var k in kept.Values.OrderByDescending(k => k.At).Skip(Sharp)) if (k != me.pic) Halve(k);
        }
    }
    const int Most = 16, Sharp = 4; // the last few are kept as they are, older ones at half the size, which takes a quarter of the memory
    static void Halve(Pic p)
    {
        if (p.Half || p.W < 16 || p.H < 16) return; var s = New(p.W / 2, p.H / 2); Gpu.Ctx.CopySubresourceRegion(s.T, 0, 0, 0, 0, p.T, 1); Gpu.Ctx.GenerateMips(s.V); p.Free(); (p.T, p.V, p.Half) = (s.T, s.V, true);
    }
    static void Drop(IntPtr h) { if (!kept.Remove(h, out var p)) return; if (me.playing && me.pic == p) me.keepPic = false; else lock (Gpu.Lock) p.Free(); } // one that's moving right now is let go of at the end

    static bool Quick(IntPtr h) => Real(h) && !Alone.Has(h);
    /// <summary>A window somebody works in, not a helper or part of Windows itself.</summary>
    internal static bool Real(IntPtr h)
    {
        if (!N.IsWindowVisible(h)) return false; long st = (long)N.GetWindowLongPtr(h, -16), ex = (long)N.GetWindowLongPtr(h, -20);
        if ((st & 0x40000000) != 0 || (st & 0xC00000) == 0 && (st & 0x40000) == 0 || (ex & 0x08000080) != 0 && (ex & 0x40000) == 0 || N.GetWindow(h, 4) != 0) return false; var c = N.Class(h); return c is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "FlipsideSurface" or "FlipsideUnder" or "FlipsideWindowButtons" or "Windows.UI.Core.CoreWindow");
    }
    static bool Here(IntPtr h) => N.MonitorFromWindow(h, 2) == N.MonitorFromPoint(new POINT { X = Gpu.Mon.L + 5, Y = Gpu.Mon.T + 5 }, 2);
    static void Track()
    {
        var fg = N.GetForegroundWindow(); bool here = fg == 0 || Here(fg) || N.Class(fg) is "Progman" or "WorkerW"; Quiet(Want && here && !Alone.Has(fg)); // one that is left alone gets Windows' own animation
        if (Alone.Has(fg)) { if (cur != 0) { Turned(fg); open.Remove(fg); cur = 0; } return; }
        if (fg == 0 || N.IsIconic(fg) || !Quick(fg) || N.Cloaked(fg)) return; bool isNew = known.Add(fg); if (fg != cur) { Turned(fg); (prev, prevR, prevZ, prevI) = (cur, curR, curZ, curI); switched = Environment.TickCount64; cur = fg; }
        curR = N.Frame(fg); curZ = N.IsZoomed(fg); curI = Apps.Items.Find(i => i.Wins.Contains(fg));
        if (isNew) { since[fg] = Environment.TickCount; if (Want) Arrive(fg, (uint)Environment.TickCount, false); return; } // in front before Windows said it was there
        // while recordings can see Flipside there are no pictures of the screen to cut the window from, so ask it for one every now and then
        if (!Gpu.Main.Paused || !Want || !here || me.playing || snapping || Lean.Away || Environment.TickCount64 - switched < 300 || since.TryGetValue(fg, out int up) && Environment.TickCount - up < 300) return;
        var c = Clip(curR); if (c.W < 200 || c.H < 120 || kept.TryGetValue(fg, out var k) && Fits(k, c) && Lean.Still > 5000 || snapped.h == fg && Environment.TickCount64 - snapped.at < 1500) return;
        snapping = true; snapped = (fg, Environment.TickCount64); bool z = curZ; Snap(fg, c, true, p => { snapping = false; if (p == null) return; if (N.IsIconic(fg) || !N.IsWindow(fg)) { lock (Gpu.Lock) p.Free(); return; } p.Zoomed = z; Keep(fg, p); });
    }
    static bool Fits(Pic p, RECT box) => Math.Abs(p.W - box.W) <= 2 && Math.Abs(p.H - box.H) <= 2;
    static void CameUp(IntPtr h) { since[h] = Environment.TickCount; if (h == cur) return; Turned(h); (prev, prevR, prevZ, prevI) = (cur, curR, curZ, curI); switched = Environment.TickCount64; (cur, curR, curZ, curI) = (h, N.Frame(h), N.IsZoomed(h), Apps.Items.Find(i => i.Wins.Contains(h))); }
    static void Event(IntPtr h, uint ev, IntPtr w, int obj, int child, uint th, uint time)
    {
        if (obj != 0 || child != 0) return; bool want = Want; if (ev == 3) { if (w != cur) { since[w] = (int)time; Track(); } return; }
        try
        {
            switch (ev)
            {
                case 0x16: if (want) Leave(w, time, true); break;
                case 0x17: if (Quick(w)) { since[w] = (int)time; if (want) Arrive(w, time, true); } break;
                case 0x8002 or 0x8018: if (Quick(w) && !N.Cloaked(w) && known.Add(w)) { since[w] = (int)time; if (want && !N.IsIconic(w)) Arrive(w, time, false); } break;
                case 0x8017: if (want && w == cur && Environment.TickCount64 - switched > 150) { cloak.p?.Free(); cloak = (w, Shot(w, curR, time, 45), Environment.TickCount64); } break;
                case 0x8003 or 0x8001:
                    if (!known.Remove(w)) break; if (want) Leave(w, time, false); if (ev == 0x8001) { Drop(w); since.Remove(w); left.Remove(w); } break;
            }
        }
        catch (Exception e) { Log.Write("window animation " + e.Message); }
    }

    // ---------- the two moves ----------
    Pic pic, before; RECT r; IntPtr target; AppItem item; bool genie, coming, waiting, holding, zoomed, playing, keepPic; float dur; double t0, asked; float tx, ty, tw, along, deep; int side; // along and deep: the icon's place seen from the edge the dock is on
    static (IntPtr h, long at) led; /// <summary>True for the other windows of a program whose front window the dock is already moving.</summary>
    static bool Led(IntPtr h) => led.h != h && me.playing && me.target == led.h && Environment.TickCount64 - led.at < 400;

    /// <summary>Minimises a window from the dock. The picture is laid over it first, so there's no moment without either.</summary>
    public static void Lower(IntPtr h)
    {
        if (Want && N.IsWindowVisible(h) && !N.IsIconic(h) && Quick(h) && Here(h)) { led = (h, Environment.TickCount64); curR = h == cur ? N.Frame(h) : curR; Leave(h, (uint)Environment.TickCount, true, true); }
        N.Set(h, 6);
    }
    /// <summary>Brings a window up from the dock. The move starts before the window is there, or it would flash up empty first.</summary>
    public static void Raise(IntPtr h)
    {
        if (Want && N.IsIconic(h) && Quick(h) && kept.TryGetValue(h, out var p)) { led = (h, Environment.TickCount64); me.Play(h, Apps.Items.Find(i => i.Wins.Contains(h)), p.Box, p, me.Backdrop(h, p.Box, (uint)Environment.TickCount, 0), true, true, p.Zoomed, .40f, true); }
        else if (Want && N.IsIconic(h) && Quick(h) && Here(h))
        {
            // no picture of it yet: cover the screen as it is, and ask the window for one as soon as it's back
            led = (h, Environment.TickCount64); App.PutOffGrab(); Under.Lay(h, Gpu.Mon, !me.affinityOn); me.Play(h, Apps.Items.Find(i => i.Wins.Contains(h)), Gpu.Mon, null, null, true, true, false, .40f, false);
        }
        N.Focus(h);
    }

    static void Leave(IntPtr h, uint time, bool genie, bool early = false)
    {
        if (me.playing && !me.coming && me.target == h && genie || Led(h)) return; // the dock has already started this one
        RECT r; bool z; AppItem it; if (h == cur) (r, z, it) = (curR, curZ, curI); else if (h == prev && Environment.TickCount64 - switched < 250) (r, z, it) = (prevR, prevZ, prevI); else if (open.TryGetValue(h, out var v) && !(N.IsWindowVisible(cur) && !N.IsIconic(cur) && N.Frame(cur).Hits(v.r))) (r, z, it) = v; else return;
        open.Remove(h); if (r.W < 200 || r.H < 120 || !r.Hits(Gpu.Mon) || !OnMain(r)) return; var box = Clip(r);
        Pic p; if (cloak.h == h && cloak.p != null && Environment.TickCount64 - cloak.at < 2500) { p = cloak.p; cloak = default; } else p = Shot(h, r, time, early ? 0 : 45);
        if (p == null && kept.TryGetValue(h, out var k) && Fits(k, box)) p = k; if (p == null) { if (me.playing && me.target == h) me.End(); return; }
        p.Box = box; p.Zoomed = z; if (genie) Keep(h, p); else if (kept.TryGetValue(h, out var own) && own == p) kept.Remove(h);
        me.Play(h, it, box, p, null, genie, false, z, genie ? .46f : .26f, genie, early);
    }
    static void Arrive(IntPtr h, uint time, bool genie, int tries = 0)
    {
        if (genie && me.playing && me.coming && me.target == h && !me.waiting) { CameUp(h); return; } if (!Here(h) || Led(h)) return;
        var r = N.Frame(h); if (genie && tries < 8 && (N.IsIconic(h) || r.W < 240 || r.H < 160)) { Ui.After(12, () => { if (Want && N.IsWindow(h)) Arrive(h, time, true, tries + 1); }); return; } // told a little before it's back at its place
        if (r.W < 240 || r.H < 160 || !OnMain(r) || Apps.IsGame(h)) return; bool z = N.IsZoomed(h);
        if (!z && r.L <= Gpu.Mon.L && r.T <= Gpu.Mon.T && r.R >= Gpu.Mon.R && r.B >= Gpu.Mon.B) return; // a game or video opening full screen
        if (genie) CameUp(h); var c = Clip(r); if (genie && me.playing && me.waiting && me.target == h) { me.r = c; me.zoomed = z; me.placed = true; return; } kept.TryGetValue(h, out var p); if (p != null && !Fits(p, c)) p = null;
        me.Play(h, Apps.Items.Find(i => i.Wins.Contains(h)), c, p, me.Backdrop(h, c, time, 190), genie, true, z, genie ? .40f : .34f, p != null);
    }
    /// <summary>What to show where a window is about to be: a picture of the screen without it, or failing that, live pictures of the windows under it.</summary>
    Pic Backdrop(IntPtr h, RECT box, uint time, int back)
    {
        App.PutOffGrab(); var b = Shot(h, Grow(box), time, back, left.TryGetValue(h, out int gone) ? gone + 120 : int.MinValue); if (b == null) Under.Lay(h, Grow(box), !affinityOn); else Under.Lift(); return b;
    }
    static readonly Dictionary<IntPtr, int> left = new();
    static bool OnMain(RECT r) { var c = Clip(r); return c.W > r.W * .6f && c.H > r.H * .6f; }
    static RECT Clip(RECT r) => new(Math.Max(r.L, Gpu.Mon.L), Math.Max(r.T, Gpu.Mon.T), Math.Min(r.R, Gpu.Mon.R), Math.Min(r.B, Gpu.Mon.B));
    static RECT Grow(RECT r) => Clip(new RECT(r.L - 26, r.T - 20, r.R + 26, r.B + 34)); // the window's shadow too

    /// <summary>The screen just before (a moment earlier than) the event, cut to this box. Nothing if it isn't sure to show this window.</summary>
    static Pic Shot(IntPtr h, RECT r, uint time, int back) => Shot(h, r, time, back, since.TryGetValue(h, out int up) ? up + Settle : (int)time - back);
    static Pic Shot(IntPtr h, RECT r, uint time, int back, int after)
    {
        r = Clip(r); if (r.W < 8 || r.H < 8) return null; if (after == int.MinValue) after = (int)time - back - 60_000;
        lock (Gpu.Lock) { var src = Display.Recent((int)time, back, after); if (src == null) return null; var p = New(r.W, r.H); int x = r.L - Gpu.Mon.L, y = r.T - Gpu.Mon.T; Gpu.Ctx.CopySubresourceRegion(p.T, 0, 0, 0, 0, src, 0, new Vortice.Mathematics.Box(x, y, 0, x + r.W, y + r.H, 1)); Gpu.Ctx.GenerateMips(p.V); p.Box = r; return p; }
    }
    static Pic New(int w, int h) { var p = new Pic { W = w, H = h, T = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.GenerateMips)) }; p.V = Gpu.Dev.CreateShaderResourceView(p.T); return p; }

    static double Fine => System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency; // Windows' usual clock only ticks about 64 times a second, which made this stutter
    /// <summary>How far the window is into the dock, from 0 to 1.</summary>
    float Poured { get { float t = holding ? 0 : Math.Clamp((float)(Fine - t0) / (dur * 1000), 0, 1); return coming ? 1 - t : t; } }
    void Play(IntPtr h, AppItem it, RECT box, Pic p, Pic b, bool gen, bool come, bool z, float d, bool keep, bool early = false)
    {
        App.PutOffGrab(); // turning round halfway: carry on from where it is instead of jumping to the start
        float from = playing && target == h && genie && gen && !waiting && p != null ? Poured : come ? 1 : 0; Release(p);
        (target, item, r, pic, before, genie, coming, zoomed, dur, keepPic) = (h, it, box, p, b, gen, come, z, d, keep); playing = true; asked = 0; placed = !(come && gen && p == null && N.IsIconic(h)); waiting = p == null; if (!come) left[h] = Environment.TickCount;
        holding = early; start = from; t0 = Fine - (come ? 1 - from : from) * d * 1000; if (!waiting) Aim();
        if (!early && !come) Under.Lift();
        Render(0); Show(); Order(); Dirty = true; if (early || come) N.DwmFlush();
    }
    float start; bool placed; // placed: where the window goes is known
    /// <summary>Above every ordinary window, but below everything that always floats on top, so nothing there blinks.</summary>
    void Order()
    {
        IntPtr low = App.Dock.Visible ? App.Dock.Hwnd : 0; if (((long)N.GetWindowLongPtr(target, -20) & 8) == 0) N.EnumWindows((h, _) => { if (((long)N.GetWindowLongPtr(h, -20) & 8) == 0) return !N.IsWindowVisible(h) || N.Cloaked(h); if (h != Hwnd && h != Under.Hwnd && N.IsWindowVisible(h)) low = h; return true; }, 0);
        if (low != 0) N.SetWindowPos(Hwnd, low, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE); Under.Below(Hwnd);
    }
    void Aim()
    {
        item ??= Apps.Items.Find(i => i.Wins.Contains(target)) ?? Apps.Items.Find(i => i.BounceT >= 0) ?? Apps.Items.FindAll(i => Environment.TickCount64 - i.Asked < 8000).MaxBy(i => i.Asked); float s = Gpu.Scale; side = Config.I.DockOn ? App.Dock.Side : 0; int c = item == null || !Config.I.DockOn ? 0 : App.Dock.CenterOf(item);
        float b = App.Dock.Size; along = c == 0 ? (side == 0 ? Gpu.Mon.W : Gpu.Mon.H) / 2f : c - (side == 0 ? Gpu.Mon.L : Gpu.Mon.T); deep = (side == 0 ? Gpu.Mon.H : Gpu.Mon.W) - (10 + b * .75f) * s; tw = b * s * .8f;
        (tx, ty) = side switch { 1 => (Gpu.Mon.W - deep, along), 2 => (deep, along), _ => (along, deep) };
    }
    void Release(Pic but = null) { lock (Gpu.Lock) { if (!keepPic && pic != but) pic?.Free(); before?.Free(); } pic = before = null; }
    void End()
    {
        if (!playing) return; playing = false; Under.Lift(); Release(); Render(0); HideNow();
    }

    /// <summary>Asks a window for its own picture, away from the drawing so a slow program can't hold anything up.</summary>
    static void Snap(IntPtr h, RECT box, bool any, Action<Pic> then)
    {
        Task.Run(() =>
        {
            Pic p = null;
            try
            {
                if (!N.GetWindowRect(h, out var wr) || wr.W < 8 || wr.H < 8) return; var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = wr.W, biHeight = -wr.H, biPlanes = 1, biBitCount = 32 }; var dc = N.CreateCompatibleDC(0); var bmp = N.CreateDIBSection(dc, ref bi, 0, out var bits, 0, 0); var old = N.SelectObject(dc, bmp);
                bool ok = PrintWindow(h, dc, 2) && !N.IsIconic(h); int ox = box.L - wr.L, oy = box.T - wr.T;
                if (ok && ox >= 0 && oy >= 0 && ox + box.W <= wr.W && oy + box.H <= wr.H && (any || !Blank(bits, wr.W, ox, oy, box))) lock (Gpu.Lock) { p = New(box.W, box.H); p.Box = box; unsafe { Gpu.Ctx.UpdateSubresource(p.T, 0, null, (IntPtr)((byte*)bits + (oy * wr.W + ox) * 4), (uint)(wr.W * 4), 0); } Gpu.Ctx.GenerateMips(p.V); }
                N.SelectObject(dc, old); N.DeleteObject(bmp); N.DeleteDC(dc);
            }
            catch (Exception e) { Log.Write("window picture " + e.Message); }
            finally { Ui.Post(() => then(p)); }
        });
    }
    /// <summary>Nothing but one colour, or a faint shade of it, from top to bottom: it hasn't drawn itself yet.</summary>
    static unsafe bool Blank(IntPtr bits, int wide, int ox, int oy, RECT box)
    {
        byte* px = (byte*)bits; int* lo = stackalloc int[] { 255, 255, 255 }, hi = stackalloc int[] { 0, 0, 0 };
        for (int j = 1; j < 64; j++) for (int i = 1; i < 32; i++)
        {
            var q = px + ((long)(oy + box.H * j / 64) * wide + ox + box.W * i / 32) * 4; for (int c = 0; c < 3; c++) { lo[c] = Math.Min(lo[c], q[c]); hi[c] = Math.Max(hi[c], q[c]); if (hi[c] - lo[c] > 40) return false; }
        }
        return true;
    }
    void Ask(bool any)
    {
        var h = target; bool z = zoomed; asked = Fine;
        Snap(h, r, any, p => { if (playing && waiting && target == h && p != null) { p.Zoomed = z; if (!any) Keep(h, p); pic = p; keepPic = !any; waiting = false; Aim(); t0 = Fine; Dirty = true; } else if (p != null) lock (Gpu.Lock) p.Free(); else if (playing && waiting && target == h) asked = 0; });
    }

    protected override void Draw(float dt)
    {
        if (!playing) return; Animating = true; double t = Fine - t0;
        if (holding) { if (N.IsIconic(target)) { holding = false; t0 = Fine - start * dur * 1000; Under.Lift(); } else if (Environment.TickCount64 - led.at > 500) Ui.Post(End); return; } // it moves as soon as the window itself is out of the way
        if (waiting) { if (asked == 0 && placed && t > (genie ? 50 : 110)) Ask(t > 280); if (t > 600) Ui.Post(End); } else if (t > dur * 1000) Ui.Post(End);
    }
    static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
    protected override bool Paint(ID3D11RenderTargetView rtv)
    {
        if (!playing) return true; float S = Gpu.Scale, k = holding ? start : Poured, t = waiting ? 0 : coming ? 1 - k : k;
        float rx = r.L - Gpu.Mon.L, ry = r.T - Gpu.Mon.T;
        if (before != null) { var g = Grow(r); Quad(rtv, before, new Vector4(g.L - Gpu.Mon.L, g.T - Gpu.Mon.T, g.W, g.H), 0, 1, 0, 0, 0); }
        if (waiting || pic == null) return true; float rad = zoomed ? 0 : Rounding.Size * S;
        if (genie) { Quad(rtv, pic, new Vector4(rx, ry, r.W, r.H), rad, Smooth(1, .90f, k), 1, Smooth(0, .42f, k), MathF.Pow(Math.Clamp((k - .18f) / .82f, 0, 1), 1.7f)); return true; }
        float e = coming ? 1 - MathF.Pow(1 - t, 3.2f) : 1 - t * t, a = coming ? Math.Clamp(t * 5, 0, 1) : Math.Clamp((1 - t) * 2.2f, 0, 1), w = tw + (r.W - tw) * e, h = tw + (r.H - tw) * e, cx = tx + (rx + r.W / 2f - tx) * e, cy = ty + (ry + r.H / 2f - ty) * e;
        Quad(rtv, pic, new Vector4(cx - w / 2, cy - h / 2, w, h), Math.Max(rad, 14 * S * (1 - e)), a, 0, 0, 0); return true;
    }
    void Quad(ID3D11RenderTargetView rtv, Pic p, Vector4 box, float radius, float alpha, float mode, float bend, float slide)
    {
        float near = side switch { 1 => W - box.X - box.Z, 2 => box.X, _ => box.Y }; var c = new GlassCB { Rect = new Vector4(0, 0, W, H), Surf = new Vector4(W, H, 0, 0), Desk = new Vector4(W, H, 0, 2), Tint = box, P0 = new Vector4(along, Math.Max(deep, near + 80), tw, 0), P1 = new Vector4(bend, slide, alpha, mode), P2 = new Vector4(radius, side, 0, 0) }; Gpu.Shape(rtv, W, H, c, p.V, ps);
    }

    public const string Code = @"
float4 win(V i):SV_Target{
  float2 P=i.pos.xy; float4 r=tint; float2 uv; float a=p1.z; bool turned=p1.w>.5&&p2.y>.5, left=p2.y<1.5;
  if(turned){ if(left){ P.x=surf.x-P.x; r.x=surf.x-r.x-r.z; } P=P.yx; r=r.yxwz; } // a dock on the side: the same pour, turned round
  if(p1.w<.5){
    uv=(P-r.xy)/r.zw; float2 h=r.zw*.5; float2 q=abs(P-r.xy-h)-h+p2.x; float d=min(max(q.x,q.y),0)+length(max(q,0))-p2.x; a*=saturate(.5-d);
  } else {
    float ty=p0.y, e=lerp(max(r.y+r.w,ty),ty,p1.x), s=saturate((P.y-r.y)/(ty-r.y)); s=s*s*(3-2*s)*p1.x;
    float L=lerp(r.x,p0.x-p0.z*.5,s), R=lerp(r.x+r.z,p0.x+p0.z*.5,s);
    uv=float2((P.x-L)/(R-L),(P.y-p1.y*(ty-r.y)-r.y)/r.w);
    a*=saturate(min(P.x-L,R-P.x)+.5)*saturate(e-P.y+.5)*step(0,uv.y)*step(uv.y,1);
    float2 px=uv*r.zw, h=r.zw*.5, q=abs(px-h)-h+p2.x; a*=lerp(saturate(.5-(min(max(q.x,q.y),0)+length(max(q,0))-p2.x)),1,saturate(p1.x*3));
  }
  if(turned){ if(left) uv.y=1-uv.y; uv=uv.yx; }
  float2 dx=ddx(uv), dy=ddy(uv); if(a<=0) return 0;
  return float4(T.SampleGrad(S,saturate(uv),dx,dy).rgb*a,a);
}";
}

/// <summary>Covers the place of a window that is on its way up with live pictures of what lies under it. Windows draws those itself, so they never show the window too.</summary>
static class Under
{
    [StructLayout(LayoutKind.Sequential)] struct THUMB { public int flags; public RECT dest, source; public byte opacity; public int visible, clientOnly; }
    [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr source, out IntPtr id);
    [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr id);
    [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(IntPtr id, ref THUMB p);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);

    public static IntPtr Hwnd; static readonly List<IntPtr> ids = new(); static bool shown; static readonly N.WndProc proc = N.DefWindowProc;
    static void Make()
    {
        var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = N.GetModuleHandle(null), lpszClassName = "FlipsideUnder" }; N.RegisterClassEx(ref wc);
        Hwnd = N.CreateWindowEx(0x08080000 | 0x20 | 0x80 | 0x8, "FlipsideUnder", "Flipside Under", 0x80000000, 0, 0, 8, 8, 0, 0, N.GetModuleHandle(null), 0); SetLayeredWindowAttributes(Hwnd, 0, 255, 2); int no = 1; N.DwmSetWindowAttribute(Hwnd, 3, ref no, 4);
    }
    public static void Lay(IntPtr but, RECT box, bool seen)
    {
        if (Hwnd == 0) Make(); var last = ids.ToArray(); ids.Clear(); var l = new List<(IntPtr h, RECT r)>(); bool full = false;
        N.EnumWindows((h, _) =>
        {
            if (h == but || !WinAnim.Real(h) || N.IsIconic(h) || N.Cloaked(h)) return true; var r = N.Frame(h); if (!r.Hits(box)) return true;
            l.Add((h, r)); full = r.L <= box.L && r.T <= box.T && r.R >= box.R && r.B >= box.B; return !full;
        }, 0);
        if (!full) { var desk = N.FindWindow("Progman", null); if (desk != 0) { N.GetWindowRect(desk, out var r); l.Add((desk, r)); } }
        for (int i = l.Count - 1; i >= 0; i--) if (DwmRegisterThumbnail(Hwnd, l[i].h, out var id) == 0)
        {
            var r = l[i].r; var p = new THUMB { flags = 1 | 4 | 8, dest = new RECT(r.L - box.L, r.T - box.T, r.R - box.L, r.B - box.T), opacity = 255, visible = 1 }; DwmUpdateThumbnailProperties(id, ref p); ids.Add(id);
        }
        foreach (var id in last) DwmUnregisterThumbnail(id);
        N.SetWindowDisplayAffinity(Hwnd, seen ? 0u : 0x11u); N.SetWindowPos(Hwnd, 0, box.L, box.T, box.W, box.H, N.SWP_NOACTIVATE | N.SWP_NOZORDER | N.SWP_SHOW); shown = true;
    }
    public static void Below(IntPtr h) { if (shown) N.SetWindowPos(Hwnd, h, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE); }
    public static void Lift() { if (!shown) return; shown = false; N.ShowWindow(Hwnd, 0); foreach (var id in ids) DwmUnregisterThumbnail(id); ids.Clear(); }
}
