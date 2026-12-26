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
    sealed class Pic { public ID3D11Texture2D T; public ID3D11ShaderResourceView V; public int W, H; public void Free() { V?.Dispose(); T?.Dispose(); V = null; T = null; } }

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
        SetWinEventHook(0x16, 0x17, 0, hook, 0, 0, 2); SetWinEventHook(0x8001, 0x8003, 0, hook, 0, 0, 2); SetWinEventHook(0x8017, 0x8018, 0, hook, 0, 0, 2); Ui.Every(100, Track);
    }

    // ---------- Windows' own minimise animation, switched off only while ours is in use (never saved, put back on exit) ----------
    static int native = -1; static bool off;
    public static int Native() { if (native < 0) { var a = new ANIM { cb = 8 }; native = SystemParametersInfo(0x48, 8, ref a, 0) ? a.on : 1; } return native; }
    static void Quiet(bool q) { if (q == off) return; off = q; SetNative(q ? 0 : Native()); }
    public static void SetNative(int on) { var a = new ANIM { cb = 8, on = on }; SystemParametersInfo(0x49, 8, ref a, 0); }
    public static void Stop() { if (off) { off = false; SetNative(Native()); } }

    // ---------- keeping track ----------
    public static bool Busy => me?.playing == true;
    public static bool Want => me != null && Config.I.WindowAnimations && !Apps.Fullscreen;
    static readonly HashSet<IntPtr> known = new(); static IntPtr cur, prev; static RECT curR, prevR; static bool curZ, prevZ; static AppItem curI, prevI; static long switched;
    static readonly Dictionary<IntPtr, Pic> kept = new(); static (IntPtr h, Pic p, long at) cloak;

    static bool Quick(IntPtr h)
    {
        if (!N.IsWindowVisible(h)) return false; long st = (long)N.GetWindowLongPtr(h, -16), ex = (long)N.GetWindowLongPtr(h, -20);
        if ((st & 0x40000000) != 0 || (st & 0xC00000) == 0 && (st & 0x40000) == 0 || (ex & 0x08000080) != 0 && (ex & 0x40000) == 0 || N.GetWindow(h, 4) != 0) return false; var c = N.Class(h); return c is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "FlipsideSurface" or "FlipsideWindowButtons" or "Windows.UI.Core.CoreWindow");
    }
    static bool Here(IntPtr h) => N.MonitorFromWindow(h, 2) == N.MonitorFromPoint(new POINT { X = Gpu.Mon.L + 5, Y = Gpu.Mon.T + 5 }, 2);
    static void Track()
    {
        var fg = N.GetForegroundWindow(); bool here = fg == 0 || Here(fg) || N.Class(fg) is "Progman" or "WorkerW"; Quiet(Want && here);
        if (fg == 0 || N.IsIconic(fg) || !Quick(fg)) return; if (fg != cur) { (prev, prevR, prevZ, prevI) = (cur, curR, curZ, curI); switched = Environment.TickCount64; cur = fg; }
        known.Add(fg); curR = N.Frame(fg); curZ = N.IsZoomed(fg); curI = Apps.Items.Find(i => i.Wins.Contains(fg));
    }
    static void Event(IntPtr h, uint ev, IntPtr w, int obj, int child, uint th, uint time)
    {
        if (obj != 0 || child != 0) return; bool want = Want;
        try
        {
            switch (ev)
            {
                case 0x16: if (want) Leave(w, time, true); break;
                case 0x17: if (want && Quick(w)) Arrive(w, time, true); break;
                case 0x8002 or 0x8018: if (Quick(w) && !N.Cloaked(w) && known.Add(w) && want && !N.IsIconic(w)) Arrive(w, time, false); break;
                case 0x8017: if (want && w == cur && Environment.TickCount64 - switched > 150) { cloak.p?.Free(); cloak = (w, Shot(curR, time, 45), Environment.TickCount64); } break;
                case 0x8003 or 0x8001:
                    if (!known.Remove(w)) break; if (want) Leave(w, time, false); if (ev == 0x8001 && kept.Remove(w, out var old)) lock (Gpu.Lock) old.Free(); break;
            }
        }
        catch (Exception e) { Log.Write("window animation " + e.Message); }
    }

    // ---------- the two moves ----------
    Pic pic, before; RECT r; IntPtr target; AppItem item; bool genie, coming, waiting, zoomed, playing, keepPic; float dur; long t0, asked; float tx, ty, tw, along, deep; int side; // along and deep: the icon's place seen from the edge the dock is on

    static void Leave(IntPtr h, uint time, bool genie)
    {
        RECT r; bool z; AppItem it; if (h == cur) (r, z, it) = (curR, curZ, curI); else if (h == prev && Environment.TickCount64 - switched < 250) (r, z, it) = (prevR, prevZ, prevI); else return;
        if (me.playing && me.coming && me.target == h) me.End(); if (r.W < 200 || r.H < 120 || !r.Hits(Gpu.Mon) || !OnMain(r)) return;
        Pic p; if (cloak.h == h && cloak.p != null && Environment.TickCount64 - cloak.at < 2500) { p = cloak.p; cloak = default; } else p = Shot(r, time, 45); if (p == null) return;
        if (genie) { lock (Gpu.Lock) { if (kept.Remove(h, out var o)) o.Free(); if (kept.Count >= 4) { var k = kept.Keys.First(); kept[k].Free(); kept.Remove(k); } } kept[h] = p; }
        me.Play(h, it, Clip(r), p, null, genie, false, z, genie ? .46f : .26f, genie);
    }
    static void Arrive(IntPtr h, uint time, bool genie)
    {
        if (!Here(h)) return; var r = N.Frame(h); if (r.W < 240 || r.H < 160 || !OnMain(r) || Apps.IsFullscreen(h)) return; bool z = N.IsZoomed(h);
        if (!z && r.L <= Gpu.Mon.L && r.T <= Gpu.Mon.T && r.R >= Gpu.Mon.R && r.B >= Gpu.Mon.B) return; // a game or video opening full screen
        var c = Clip(r); kept.TryGetValue(h, out var p); if (p != null && (Math.Abs(p.W - c.W) > 2 || Math.Abs(p.H - c.H) > 2)) p = null; var b = Shot(Grow(c), time, 190); if (b == null) return;
        me.Play(h, Apps.Items.Find(i => i.Wins.Contains(h)), c, p, b, genie && p != null, true, z, genie && p != null ? .40f : .34f, p != null);
    }
    static bool OnMain(RECT r) { var c = Clip(r); return c.W > r.W * .6f && c.H > r.H * .6f; }
    static RECT Clip(RECT r) => new(Math.Max(r.L, Gpu.Mon.L), Math.Max(r.T, Gpu.Mon.T), Math.Min(r.R, Gpu.Mon.R), Math.Min(r.B, Gpu.Mon.B));
    static RECT Grow(RECT r) => Clip(new RECT(r.L - 26, r.T - 20, r.R + 26, r.B + 34)); // the window's shadow too

    /// <summary>The screen just before (a moment earlier than) the event, cut to this box.</summary>
    static Pic Shot(RECT r, uint time, int back)
    {
        r = Clip(r); if (r.W < 8 || r.H < 8) return null;
        lock (Gpu.Lock) { var src = Display.Recent((int)time, back); if (src == null) return null; var p = New(r.W, r.H); int x = r.L - Gpu.Mon.L, y = r.T - Gpu.Mon.T; Gpu.Ctx.CopySubresourceRegion(p.T, 0, 0, 0, 0, src, 0, new Vortice.Mathematics.Box(x, y, 0, x + r.W, y + r.H, 1)); Gpu.Ctx.GenerateMips(p.V); return p; }
    }
    static Pic New(int w, int h) { var p = new Pic { W = w, H = h, T = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.GenerateMips)) }; p.V = Gpu.Dev.CreateShaderResourceView(p.T); return p; }

    void Play(IntPtr h, AppItem it, RECT box, Pic p, Pic b, bool gen, bool come, bool z, float d, bool keep)
    {
        End(); (target, item, r, pic, before, genie, coming, zoomed, dur, keepPic) = (h, it, box, p, b, gen, come, z, d, keep); playing = true; asked = 0; waiting = p == null; t0 = Environment.TickCount64; if (!waiting) Aim();
        Render(0); Show(); if (App.Dock.Visible) N.SetWindowPos(Hwnd, App.Dock.Hwnd, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE); Dirty = true;
    }
    void Aim()
    {
        item ??= Apps.Items.Find(i => i.Wins.Contains(target)) ?? Apps.Items.Find(i => i.BounceT >= 0); float s = Gpu.Scale; side = Config.I.DockOn ? App.Dock.Side : 0; int c = item == null || !Config.I.DockOn ? 0 : App.Dock.CenterOf(item);
        float b = App.Dock.Size; along = c == 0 ? (side == 0 ? Gpu.Mon.W : Gpu.Mon.H) / 2f : c - (side == 0 ? Gpu.Mon.L : Gpu.Mon.T); deep = (side == 0 ? Gpu.Mon.H : Gpu.Mon.W) - (10 + b * .75f) * s; tw = b * s * .8f;
        (tx, ty) = side switch { 1 => (Gpu.Mon.W - deep, along), 2 => (deep, along), _ => (along, deep) };
    }
    void End()
    {
        if (!playing) return; playing = false; lock (Gpu.Lock) { if (!keepPic) pic?.Free(); before?.Free(); } pic = before = null; Render(0); HideNow();
    }

    /// <summary>Asks the new window for its own picture, away from the drawing so a slow program can't hold anything up.</summary>
    void Ask()
    {
        var h = target; var box = r; asked = Environment.TickCount64;
        Task.Run(() =>
        {
            if (!N.GetWindowRect(h, out var wr) || wr.W < 8 || wr.H < 8) return; var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = wr.W, biHeight = -wr.H, biPlanes = 1, biBitCount = 32 }; var dc = N.CreateCompatibleDC(0); var bmp = N.CreateDIBSection(dc, ref bi, 0, out var bits, 0, 0); var old = N.SelectObject(dc, bmp);
            bool ok = PrintWindow(h, dc, 2); Pic p = null; int ox = box.L - wr.L, oy = box.T - wr.T;
            if (ok && ox >= 0 && oy >= 0 && ox + box.W <= wr.W && oy + box.H <= wr.H) lock (Gpu.Lock) { p = New(box.W, box.H); unsafe { Gpu.Ctx.UpdateSubresource(p.T, 0, null, (IntPtr)((byte*)bits + (oy * wr.W + ox) * 4), (uint)(wr.W * 4), 0); } Gpu.Ctx.GenerateMips(p.V); }
            N.SelectObject(dc, old); N.DeleteObject(bmp); N.DeleteDC(dc);
            Ui.Post(() => { if (playing && waiting && target == h && p != null) { pic = p; keepPic = false; waiting = false; Aim(); t0 = Environment.TickCount64; Dirty = true; } else if (p != null) lock (Gpu.Lock) p.Free(); });
        });
    }

    protected override void Draw(float dt)
    {
        if (!playing) return; Animating = true; long t = Environment.TickCount64 - t0;
        if (waiting) { if (asked == 0 && t > 110) Ask(); if (t > 450) Ui.Post(End); } else if (t > dur * 1000) Ui.Post(End);
    }
    static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
    protected override bool Paint(ID3D11RenderTargetView rtv)
    {
        if (!playing) return true; float S = Gpu.Scale, t = waiting ? 0 : Math.Clamp((Environment.TickCount64 - t0) / (dur * 1000), 0, 1);
        float rx = r.L - Gpu.Mon.L, ry = r.T - Gpu.Mon.T;
        if (before != null) { var g = Grow(r); Quad(rtv, before, new Vector4(g.L - Gpu.Mon.L, g.T - Gpu.Mon.T, g.W, g.H), 0, 1, 0, 0, 0); }
        if (waiting || pic == null) return true; float rad = zoomed ? 0 : Win.Corner * S;
        if (genie) { float k = coming ? 1 - t : t; Quad(rtv, pic, new Vector4(rx, ry, r.W, r.H), rad, Smooth(1, .90f, k), 1, Smooth(0, .42f, k), MathF.Pow(Math.Clamp((k - .18f) / .82f, 0, 1), 1.7f)); return true; }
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
