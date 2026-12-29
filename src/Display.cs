using System.Runtime.InteropServices;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Flipside;

/// <summary>One monitor, with the live picture of it that the glass there looks through.</summary>
public sealed class Display
{
    public string Name; public RECT Mon; public float Scale = 1; public bool Main; internal IDXGIOutput Output;
    /// <summary>Plugged into a different graphics card, so its picture can't be read. Glass there is plain frosted.</summary>
    public bool Blind;
    public ID3D11Texture2D Desk; public ID3D11ShaderResourceView DeskSrv;
    public volatile int Seq;                 // goes up each time the backdrop changes
    public volatile bool Paused, OneShot;    // Paused: glass keeps its last picture. OneShot: take one picture, then pause.

    const int LumMip = 5, Mips = 8; // the softest glass looks at the eighth size
    ID3D11RenderTargetView[] mipOut; ID3D11ShaderResourceView[] mipIn; ID3D11Texture2D lumTex; byte[] lum; int lumW, lumH; long lastWhole; volatile bool behind; bool started; long changedAt;
    /// <summary>Some wallpapers keep sending the same picture. After two seconds without a difference it looks ten times a second, until something moves again.</summary>
    bool Calm => Environment.TickCount64 - changedAt > 2000;
   
    static volatile bool wallSoon; public static void WantWallpaper() => wallSoon = true;

    RECT? now; /// <summary>Where this screen is right now. Differs from Mon while a game has changed the resolution.</summary>
    public RECT Now => now ?? Mon;
    /// <summary>Looks at the screens again. True when they are the same ones, at the same place, size and scale as when Flipside started.</summary>
    public static bool SameScreens()
    {
        var found = N.Screens(); bool same = found.Count == Gpu.Displays.Count;
        foreach (var d in Gpu.Displays) { if (!found.TryGetValue(d.Name, out var r)) { d.now = null; same = false; continue; } d.now = r; same &= r.L == d.Mon.L && r.T == d.Mon.T && r.R == d.Mon.R && r.B == d.Mon.B && ScaleOf(r) == d.Scale; }
        return same;
    }

    public static float ScaleOf(RECT r) { [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr m, int t, out uint x, out uint y); return GetDpiForMonitor(N.MonitorFromPoint(new POINT { X = r.L + 5, Y = r.T + 5 }, 2), 0, out uint d, out _) == 0 ? d / 96f : 1; }

    public void Create()
    {
        if (Desk != null) return; int w = Blind ? 8 : Mon.W, h = Blind ? 8 : Mon.H;
        Desk = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.GenerateMips)); DeskSrv = Gpu.Dev.CreateShaderResourceView(Desk);
        if (Blind) { using var rt = Gpu.Dev.CreateRenderTargetView(Desk, new RenderTargetViewDescription(RenderTargetViewDimension.Texture2D, Format.B8G8R8A8_UNorm, 0)); lock (Gpu.Lock) { Gpu.Ctx.ClearRenderTargetView(rt, new Vortice.Mathematics.Color4(.32f, .35f, .40f, 1)); Gpu.Ctx.GenerateMips(DeskSrv); } return; }
        mipOut = new ID3D11RenderTargetView[Mips]; mipIn = new ID3D11ShaderResourceView[Mips];
        for (int i = 0; i < Mips; i++) { if (i > 0) mipOut[i] = Gpu.Dev.CreateRenderTargetView(Desk, new RenderTargetViewDescription(RenderTargetViewDimension.Texture2D, Format.B8G8R8A8_UNorm, (uint)i)); mipIn[i] = Gpu.Dev.CreateShaderResourceView(Desk, new ShaderResourceViewDescription(ShaderResourceViewDimension.Texture2D, Format.B8G8R8A8_UNorm, (uint)i, 1)); }
        lumW = Math.Max(1, Mon.W >> LumMip); lumH = Math.Max(1, Mon.H >> LumMip);
        lumTex = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)lumW, (uint)lumH, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
    }

    /// <summary>Average brightness (0..1) of what's behind a box given in screen pixels.</summary>
    public float Brightness(int x, int y, int w, int h)
    {
        var l = lum; if (l == null) return .3f; x -= Mon.L; y -= Mon.T;
        int x0 = Math.Clamp(x >> LumMip, 0, lumW - 1), x1 = Math.Clamp((x + w) >> LumMip, x0, lumW - 1);
        int y0 = Math.Clamp(y >> LumMip, 0, lumH - 1), y1 = Math.Clamp((y + h) >> LumMip, y0, lumH - 1);
        float s = 0; int n = 0;
        for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++) { int k = (j * lumW + i) * 4; s += (l[k] * .11f + l[k + 1] * .59f + l[k + 2] * .3f) / 255f; n++; }
        return s / n;
    }
    internal void ReadLum()
    {
        Gpu.Ctx.CopySubresourceRegion(lumTex, 0, 0, 0, 0, Desk, LumMip);
        var m = Gpu.Ctx.Map(lumTex, 0, MapMode.Read); var b = new byte[lumW * lumH * 4];
        for (int y = 0; y < lumH; y++) Marshal.Copy(m.DataPointer + y * (int)m.RowPitch, b, y * lumW * 4, lumW * 4);
        Gpu.Ctx.Unmap(lumTex, 0); if (lum == null || !b.AsSpan().SequenceEqual(lum)) changedAt = Environment.TickCount64; lum = b;
    }

    // ---------- what the glass here can see ----------

    /// <summary>The parts of this screen that glass looks at, in this monitor's own pixels.</summary>
    List<RECT> Parts(int edge, int dockEdge)
    {
        var l = new List<RECT>();
        foreach (var s in Surface.All.ToArray()) if (s.D == this && s.OnScreen && s.UsesBackdrop)
        {
            var b = s is Dock d ? new RECT(d.Bounds.L - (d.Side == 2 ? dockEdge * 5 / 2 : dockEdge), d.Bounds.T - dockEdge, d.Bounds.R + (d.Side == 1 ? dockEdge * 5 / 2 : dockEdge), d.Bounds.B + dockEdge) : new RECT(s.X - edge, s.Y - edge, s.X + s.W + edge, s.Y + s.H + edge);
            b = new RECT(Math.Clamp(b.L - Mon.L, 0, Mon.W), Math.Clamp(b.T - Mon.T, 0, Mon.H), Math.Clamp(b.R - Mon.L, 0, Mon.W), Math.Clamp(b.B - Mon.T, 0, Mon.H)); if (b.W > 0 && b.H > 0) l.Add(b);
        }
        return l;
    }
    bool Cares(RECT r) { foreach (var p in Parts(0, 20)) if (r.Hits(p)) return true; return false; }

    bool History => Main && WinAnim.Want && !Lean.Away;
    /// <summary>Brings the picture up to date, redoing the soft copies only behind the glass unless all of it is wanted. Call with the lock held.</summary>
    void Refresh(ID3D11Texture2D from, bool all)
    {
        var c = Gpu.Ctx; var parts = all || Gpu.Whole ? null : Parts(80, 160); long area = 0; if (parts != null) foreach (var p in parts) area += (long)p.W * p.H;
        if (area > (long)Mon.W * Mon.H * 6 / 10) parts = null;
        // while the window animations keep their own full pictures, only the strips need copying here
        if (parts == null || !History) c.CopySubresourceRegion(Desk, 0, 0, 0, 0, from, 0); else foreach (var p in parts) c.CopySubresourceRegion(Desk, 0, (uint)p.L, (uint)p.T, 0, from, 0, new Vortice.Mathematics.Box(p.L, p.T, 0, p.R, p.B, 1));
        behind = parts != null; if (parts == null) { c.GenerateMips(DeskSrv); return; }
        c.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip); c.IASetInputLayout(null); c.VSSetShader(Gpu.vsFull); c.PSSetShader(Gpu.psHalf); c.PSSetSampler(0, Gpu.samp); c.OMSetBlendState(null);
        for (int m = 1; m < Mips; m++)
        {
            c.OMSetRenderTargets(mipOut[m]); c.PSSetShaderResource(0, mipIn[m - 1]); int w = Math.Max(1, Mon.W >> m), h = Math.Max(1, Mon.H >> m);
            foreach (var p in parts) { int l = p.L >> m, t = p.T >> m, r = Math.Min(w, (p.R >> m) + 1), b = Math.Min(h, (p.B >> m) + 1); if (r <= l || b <= t) continue; c.RSSetViewport(l, t, r - l, b - t); c.Draw(4, 0); }
        }
        c.OMSetRenderTargets((ID3D11RenderTargetView)null); c.PSSetShaderResource(0, null);
    }
    /// <summary>A panel is about to open here: bring the picture behind it up to date first. Call with the lock held.</summary>
    public void CatchUp()
    {
        if (!behind || Paused || Blind) return; Lean.Moving(); var newest = History ? moment[momentNow] : null;
        if (newest != null) Refresh(newest, true); else { behind = false; Gpu.Ctx.GenerateMips(DeskSrv); }
    }

    // ---------- the last few moments of the main screen, for the window animations ----------

    const int Kept = 3; static readonly ID3D11Texture2D[] moment = new ID3D11Texture2D[Kept]; static readonly long[] momentAt = new long[Kept]; static int momentNow; static readonly long[] momentFrom = new long[Kept]; static long turned, wanted, blindAt;
    /// <summary>Hands the memory back while the window animations can't run, such as during a full-screen game.</summary>
    static void Forget() { if (moment[momentNow] == null || Environment.TickCount64 - wanted < 2000) return; lock (Gpu.Lock) for (int i = 0; i < Kept; i++) { moment[i]?.Dispose(); moment[i] = null; } }
    void Remember(ID3D11Texture2D t, long now)
    {
        wanted = now; if (now - turned > 95) { momentNow = (momentNow + 1) % Kept; turned = momentFrom[momentNow] = now; } int i = momentNow; moment[i] ??= Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)Mon.W, (uint)Mon.H, 1, 1, BindFlags.ShaderResource));
        Gpu.Ctx.CopySubresourceRegion(moment[i], 0, 0, 0, 0, t, 0); momentAt[i] = now;
    }
    /// <summary>What the main screen looked like this long before the event, or nothing if that isn't known for certain: the picture has to show
    /// the screen as it was after the time given, and none are taken while the glass holds a still picture. Call with the lock held.</summary>
    public static ID3D11Texture2D Recent(int tick, int back, int after)
    {
        // a window can be on screen a little before its event arrives, so look a bit further back
        int at = tick - back; if (at - (int)blindAt < 150) return null;
        for (int k = 0; k < Kept; k++)
        {
            int i = (momentNow - k + Kept) % Kept; if (moment[i] == null) return null; if ((int)momentAt[i] - at > 0) continue;
            bool still = k == 0 || (int)momentFrom[(i + 1) % Kept] - at > 0; // nothing had changed yet between this picture and the moment asked for
            return (still ? at : (int)momentAt[i]) - after >= 0 ? moment[i] : null;
        }
        return null;
    }

    // ---------- live picture ----------

    public void Start()
    {
        if (started || Blind) return; started = true;
        new Thread(Loop) { IsBackground = true, Name = Main ? "backdrop" : "backdrop 2", Priority = ThreadPriority.AboveNormal }.Start();
    }
    void Loop()
    {
        IDXGIOutputDuplication dup = null; long busyAt = 0, keptAt = 0, missed = 0, openedAt = 0, again = 15_000; bool check = false, refused = false; var rects = new RawRect[256]; var moves = new OutduplMoveRect[64]; bool first = true;
        while (true)
        {
            try
            {
                if (Main && (Paused || !History)) blindAt = Environment.TickCount64; if (Main && !History) Forget();
                if (Paused && !OneShot) { Thread.Sleep(60); continue; }
                if (dup == null)
                {
                    lock (Gpu.Lock) { using var o5 = Output.QueryInterface<IDXGIOutput5>(); dup = o5.DuplicateOutput1(Gpu.Dev, new[] { Format.B8G8R8A8_UNorm }); }
                    first = true; refused = false; openedAt = Environment.TickCount64;
                }
                // Never wait for a new picture inside Windows' own call: it holds on to the graphics card's lock while it waits, and with
                // the drawing thread holding ours the two can wait for each other for ever. So look, and if there's nothing, sleep a little.
                SharpGen.Runtime.Result r; OutduplFrameInfo info; IDXGIResource res; lock (Gpu.Lock) r = dup.AcquireNextFrame(0, out info, out res);
                if (r == Vortice.DXGI.ResultCode.WaitTimeout) {
                    long quiet = Environment.TickCount64 - busyAt;
                    // Still for a while? Now and then ask afresh, in case the picture has moved on and Windows stopped saying so. The longer that finds nothing, the less often it's done.
                    if (quiet > 4000 && Environment.TickCount64 - openedAt > again && !Lean.Away) { lock (Gpu.Lock) dup.Dispose(); dup = null; check = true; continue; }
                    Thread.Sleep(Lean.Away && quiet > 1500 ? 250 : quiet < 400 ? 5 : quiet < 1500 ? 12 : quiet < 6000 ? 24 : 45); /* the longer the screen has been still, the less often it looks */ continue;
                }
                r.CheckError();
                bool tiny = false; long t0 = busyAt = Environment.TickCount64; bool wall = Main && wallSoon, news = info.LastPresentTime != 0;
                bool useful = first || OneShot;
                if (!useful && news) lock (Gpu.Lock)
                {
                    useful = info.TotalMetadataBufferSize == 0;
                    if (dup.GetFrameDirtyRects((uint)(rects.Length * 16), rects, out uint need).Success)
                        for (int i = 0; i < need / 16; i++) if (!useful) { var q = rects[i]; missed += (long)(q.Right - q.Left) * (q.Bottom - q.Top); useful = Cares(new RECT(q.Left, q.Top, q.Right, q.Bottom)); }
                    else useful = true;
                    if (!useful && dup.GetFrameMoveRects((uint)(moves.Length * 24), moves, out uint mneed).Success && mneed > 0) useful = true;
                    useful |= t0 - lastWhole > 2000; // whatever Windows says has changed, glass is never more than two seconds behind
                    tiny = !useful && missed < (long)Mon.W * Mon.H / 100 && t0 - keptAt < 300; // a blinking cursor or a small spinner: not worth copying the whole screen for, a few times a second is plenty
                }
                if (useful || news)
                {
                    lock (Gpu.Lock)
                    {
                        using var tex = res.QueryInterface<ID3D11Texture2D>();
                        bool keeps = History; if (keeps && news && !tiny) { Remember(tex, t0); keptAt = t0; missed = 0; }
                        if (useful)
                        {
                            bool all = t0 - lastWhole > 400 || Calm || first || OneShot || wall; Refresh(tex, all);
                            if (all) { lastWhole = t0; ReadLum(); if (check) { check = false; bool stale = changedAt >= t0; again = stale ? 5000 : Math.Min(again * 2, 300_000); if (stale) Log.Write("the picture behind the glass had stopped, asked for it again"); } if (wall) { wallSoon = false; Gpu.KeepWallpaper(); } }
                        }
                        else { behind = true; if (!keeps && !Lean.Away) Gpu.Ctx.CopySubresourceRegion(Desk, 0, 0, 0, 0, tex, 0); }
                    }
                }
                if (useful)
                {
                    Lean.Moving(); Gpu.CopyMs += Environment.TickCount64 - t0; first = false; Gpu.Frames++; Seq++;
                    if (OneShot) OneShot = false;
                    N.SetEvent(Gpu.Wake);
                }
                else Gpu.Skipped++;
                lock (Gpu.Lock) { res.Dispose(); dup.ReleaseFrame(); }
                if (!useful) Thread.Sleep(Lean.Away ? 400 : 70); // the next frame still brings everything that changed meanwhile, so nothing is missed
                if (useful) { int left = 1000 / (Calm ? 10 : Math.Max(5, Gpu.Fps)) - (int)(Environment.TickCount64 - t0); if (left > 0) Thread.Sleep(left); }
            }
            catch (Exception e)
            {
                // Lost on resolution changes, the lock screen and admin prompts. Just open it again.
                if (dup != null || !refused) Log.Write((dup != null ? "backdrop restart: " : "backdrop refused: ") + e.Message); refused = dup == null;
                try { lock (Gpu.Lock) dup?.Dispose(); } catch { }
                dup = null; Thread.Sleep(600);
            }
        }
    }
}
