using System.Collections.Concurrent;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Flipside;

/// <summary>A value that eases to its target like a real spring.</summary>
public class Spring
{
    public float V, To, Vel, K, D;
    public Spring(float v = 0, float stiffness = 320, float damping = 30) { V = To = v; K = stiffness; D = damping; }
    public bool Moving => MathF.Abs(To - V) > .0015f || MathF.Abs(Vel) > .01f;
    public bool Step(float dt)
    {
        if (!Moving) { V = To; Vel = 0; return false; }
        for (int n = Math.Max(1, (int)MathF.Ceiling(dt / .004f)), i = 0; i < n; i++) { float h = dt / n; Vel += ((To - V) * K - Vel * D) * h; V += Vel * h; }
        return true;
    }
    public void Snap(float v) { V = To = v; Vel = 0; }
    public static implicit operator float(Spring s) => s.V;
}

public struct Glass
{
    public float X, Y, W, H, R, Corner, Blur, Bevel, Bend, Rim, Alpha, ShadowA, ShadowS, Sat, Auto, Fringe, Rot, Lift, TailX, TailS, Outline, Strip;
    public Color4 Tint, Fill;
    public ID3D11ShaderResourceView Tex;
}

public class Hit
{
    public string Id; public RectangleF R; public Action Click, Right, Enter; public Action<float, float> Drag; public Action Drop; public Action<int> Wheel;
}

/// <summary>A borderless, see-through window drawn on the GPU. Every panel in Flipside is one of these.</summary>
public abstract class Surface
{
    public static readonly List<Surface> All = new();
    static readonly Dictionary<IntPtr, Surface> byHwnd = new();
    static readonly N.WndProc proc = Proc; static bool registered;

    public IntPtr Hwnd; public int X, Y, W, H;          // screen pixels
    /// <summary>Visible means open for use. A panel that is animating shut is no longer Visible, but is still OnScreen.</summary>
    public bool Visible, Closing; public bool OnScreen => Visible || Closing; protected float closeT; long closeStart;
    public bool Dirty = true, Animating; public int SeenSeq = -1;
    public virtual bool UsesBackdrop => true;
    protected virtual bool TakesFocus => false;
    /// <summary>Lies on the desktop instead of floating above everything.</summary>
    protected virtual bool Behind => false;
    /// <summary>False while it is too soon to redo the glass just because the picture behind moved.</summary>
    public virtual bool Due => true;
    /// <summary>The monitor this panel is on.</summary>
    public Display D; public float S => D.Scale;
    IDXGISwapChain1 sc; ID3D11RenderTargetView rtv; ID2D1Bitmap1 target; IDCompositionTarget ct; IDCompositionVisual cv;
    class Layer { public List<Glass> G; public ID2D1CommandList C; public ID2D1Bitmap1 Flat; public bool Ink; public void Free() { C?.Dispose(); Flat?.Dispose(); } }
    readonly List<Layer> layers = new(); protected bool inked; int still; public static readonly Dictionary<string, (int n, double t)> Times = new(); List<Glass> glass = new(); ID2D1CommandList cmd;
    protected readonly List<Hit> hits = new(); List<Hit> last = new();
    public string Hot, Pressed; protected Hit grab; public float Mx = -1, My = -1; public bool Inside; float downX, downY; protected bool dragging;
    protected float A = 1;       // extra opacity for everything drawn
    protected bool affinityOn = true;

    protected Surface(string title, int x, int y, int w, int h, bool clickThrough = false, Display on = null)
    {
        D = on ?? Gpu.Main;
        if (!registered)
        {
            var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = N.GetModuleHandle(null), lpszClassName = "FlipsideSurface", hCursor = N.LoadCursor(0, 32512) };
            N.RegisterClassEx(ref wc); registered = true;
        }
        X = x; Y = y; W = w; H = h;
        uint ex = 0x00200000 | 0x80 | (Behind ? 0u : 0x8); // no redirection bitmap, tool window, topmost
        if (!TakesFocus) ex |= 0x08000000; // never steals focus
        if (clickThrough) ex |= 0x20 | 0x80000;
        Hwnd = N.CreateWindowEx(ex, "FlipsideSurface", title, 0x80000000, x, y, w, h, 0, 0, N.GetModuleHandle(null), 0);
        byHwnd[Hwnd] = this; All.Add(this);
        ApplyAffinity(App.HideFromCapture);
        int no = 1; N.DwmSetWindowAttribute(Hwnd, 3, ref no, 4); // no window animations
        lock (Gpu.Lock)
        {
            sc = Gpu.Factory.CreateSwapChainForComposition(Gpu.Dev, Desc(Small, Small)); // full size only while it is on screen
            Gpu.Comp.CreateTargetForHwnd(Hwnd, true, out ct).CheckError();
            cv = Gpu.Comp.CreateVisual(); cv.SetContent(sc); ct.SetRoot(cv); Gpu.Comp.Commit();
            MakeTarget();
        }
    }
    static SwapChainDescription1 Desc(int w, int h) => new((uint)w, (uint)h, Format.B8G8R8A8_UNorm, false, Usage.RenderTargetOutput, 2, Scaling.Stretch, SwapEffect.FlipSequential, Vortice.DXGI.AlphaMode.Premultiplied);

    void MakeTarget()
    {
        using var t = sc.GetBuffer<ID3D11Texture2D>(0); rtv = Gpu.Dev.CreateRenderTargetView(t);
        using var s = t.QueryInterface<IDXGISurface>();
        target = Gpu.Dc.CreateBitmapFromDxgiSurface(s, new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw));
    }

    // A hidden panel keeps a tiny buffer instead of a full one, so it costs next to no graphics memory.
    const int Small = 8; bool resting = true; long hiddenAt;
    void Buffers(int w, int h)
    {
        Gpu.Dc.Target = null; Gpu.Ctx.OMSetRenderTargets((ID3D11RenderTargetView)null); rtv.Dispose(); target.Dispose(); Gpu.Ctx.Flush();
        sc.ResizeBuffers(2, (uint)w, (uint)h, Format.B8G8R8A8_UNorm).CheckError(); MakeTarget();
    }
    /// <summary>Called now and then: lets go of the memory of a panel that has been closed for a while.</summary>
    public void Rest()
    {
        if (OnScreen || resting || Film.On || Clock.Now - hiddenAt < 5000) return;
        lock (Gpu.Lock) { resting = true; foreach (var l in layers) l.Free(); layers.Clear(); Buffers(Small, Small); }
    }

    public virtual void ApplyAffinity(bool on) { affinityOn = on; N.SetWindowDisplayAffinity(Hwnd, on ? 0x11u : 0u); }

    public void Place(int x, int y, int w, int h)
    {
        bool size = w != W || h != H; X = x; Y = y;
        if (size)
        {
            W = w; H = h;
            if (!resting) lock (Gpu.Lock) Buffers(w, h);
        }
        if (!Film.On) N.SetWindowPos(Hwnd, Behind ? 0 : N.TOPMOST, x, y, w, h, N.SWP_NOACTIVATE | (Behind ? N.SWP_NOZORDER : 0)); Dirty = true;
    }

    public virtual void Show()
    {
        if (Visible) return;
        if (UsesBackdrop && !Film.On) lock (Gpu.Lock) D.CatchUp();
        Closing = false; Visible = true; Dirty = true; Render(1 / 60f);
        if (Film.On) return;
        N.SetWindowPos(Hwnd, Behind ? 0 : N.TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_SHOW | N.SWP_NOACTIVATE | (Behind ? N.SWP_NOZORDER : 0));
        if (TakesFocus) N.Focus(Hwnd);
    }
    public virtual void Hide()
    {
        if (!Visible) return;
        Visible = false; Inside = false; Hot = Pressed = null; grab = null; hiddenAt = Clock.Now;
        if (!ClosesSoftly) { N.ShowWindow(Hwnd, 0); return; }
        Closing = true; closeT = 0; closeStart = Clock.Now; Dirty = true; BeginClose();
    }
    /// <summary>Panels that fade or fold away override these three.</summary>
    protected virtual bool ClosesSoftly => false;
    /// <summary>The trailers move the bar, dock and widgets themselves.</summary>
    protected static bool Moves => !Film.On || Film.Benching && App.Frame > 3;
    protected virtual void BeginClose() { }
    protected virtual bool Closed => true;
    /// <summary>Takes the panel off the screen at once, skipping any closing animation.</summary>
    public void HideNow() { bool was = OnScreen; if (Visible) Hide(); Closing = false; if (was) { N.ShowWindow(Hwnd, 0); AfterClose(); } }
    protected virtual void AfterClose() { }
    /// <summary>Called after each frame: once the closing animation has finished, the window really goes away.</summary>
    public void FinishClose() { if (Closing && (Closed || Clock.Now - closeStart > 600)) HideNow(); }

    RECT[] rgn = Array.Empty<RECT>();
    /// <summary>Limits the window to these boxes so clicks elsewhere go to whatever is behind.</summary>
    protected void Region(params RECT[] r)
    {
        if (r.Length == rgn.Length && r.Zip(rgn).All(p => p.First.Equals(p.Second))) return;
        rgn = r; var all = N.CreateRectRgn(0, 0, 0, 0);
        foreach (var q in r) { var a = N.CreateRectRgn(q.L, q.T, q.R, q.B); N.CombineRgn(all, all, a, 2); N.DeleteObject(a); }
        N.SetWindowRgn(Hwnd, all, false);
    }
    RectangleF body;
    /// <summary>Limits the window to a panel and all of its shadow. A click on the shadow counts as one next to the panel.</summary>
    protected void Around(float x, float y, float w, float h, float shadow)
    {
        body = new RectangleF(x - 6, y - 6, w + 12, h + 12); Region(new RECT(Math.Max(0, (int)((x - shadow * 1.7f) * S)), Math.Max(0, (int)((y - shadow * 1.4f) * S)), Math.Min(W, (int)((x + w + shadow * 1.7f) * S)), Math.Min(H, (int)((y + h + shadow * 2) * S))));
    }
    protected virtual void ShadowClick() { }

    // ---------- drawing ----------

    protected abstract void Draw(float dt);

    /// <summary>For a panel that draws straight to the graphics card instead of using layers.</summary>
    protected virtual bool Paint(ID3D11RenderTargetView rtv) => false;
    public void Render(float dt)
    {
        lock (Gpu.Lock)
        {
            if (resting) { long t1 = System.Diagnostics.Stopwatch.GetTimestamp(); resting = false; Buffers(W, H); Times.TryGetValue("wake", out var wk); Times["wake"] = (wk.n + 1, wk.t + System.Diagnostics.Stopwatch.GetElapsedTime(t1).TotalMilliseconds); }
            // When only the picture behind has changed, the text and icons from last time are reused as they are.
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); bool redraw = Dirty || Animating || layers.Count == 0; SeenSeq = D.Seq;
            if (redraw)
            {
                Dirty = false; Animating = Closing; if (Closing) closeT += dt; A = 1; foreach (var o in layers) o.Free(); still = 0;
                hits.Clear(); layers.Clear(); NewLayer();
                try { Draw(dt); } catch (Exception e) { Log.Write(GetType().Name + ".Draw " + e); }
                EndLayer();
            }
            Gpu.Ctx.ClearRenderTargetView(rtv, new Color4(0, 0, 0, 0));
            if (!redraw && ++still == 2) Flatten();
            if (!Paint(rtv)) foreach (var l in layers)
            {
                foreach (var q in l.G) Gpu.Shape(rtv, W, H, ToCB(q), q.Tex, null, D.DeskSrv);
                if (!l.Ink) continue;
                Gpu.Dc.Target = target; Gpu.Dc.BeginDraw(); Gpu.Dc.Transform = Matrix3x2.Identity;
                if (l.Flat != null) Gpu.Dc.DrawBitmap(l.Flat, null, 1, InterpolationMode.NearestNeighbor, null, null); else Gpu.Dc.DrawImage(l.C);
                Gpu.Dc.EndDraw(); Gpu.Dc.Target = null;
            }
            if (!Film.On) sc.Present(0);
            if (redraw) last = new List<Hit>(hits);
            var name = GetType().Name + (D.Main ? "" : " 2") + (redraw ? " full" : " glass"); Times.TryGetValue(name, out var tm); Times[name] = (tm.n + 1, tm.t + System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        }
    }
    /// <summary>Turns text and icons into one plain picture each, which is much cheaper to repeat while only the wallpaper moves.</summary>
    void Flatten()
    {
        foreach (var l in layers)
        {
            if (!l.Ink || l.Flat != null) continue;
            l.Flat = Gpu.Dc.CreateBitmap(new SizeI(W, H), IntPtr.Zero, 0, new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target));
            Gpu.Dc.Target = l.Flat; Gpu.Dc.BeginDraw(); Gpu.Dc.Transform = Matrix3x2.Identity; Gpu.Dc.Clear(new Color4(0, 0, 0, 0)); Gpu.Dc.DrawImage(l.C); Gpu.Dc.EndDraw(); Gpu.Dc.Target = null;
        }
    }
    void NewLayer()
    {
        inked = false; glass = new(); cmd = Gpu.Dc.CreateCommandList(); Gpu.Dc.Target = cmd; Gpu.Dc.BeginDraw();
        Gpu.Dc.Transform = Matrix3x2.CreateScale(S); Gpu.Dc.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale; Gpu.Dc.AntialiasMode = AntialiasMode.PerPrimitive;
    }
    void EndLayer() { Gpu.Dc.EndDraw(); Gpu.Dc.Target = null; cmd.Close(); layers.Add(new Layer { G = glass, C = cmd, Ink = inked }); }
    /// <summary>Anything drawn after this sits on top of everything before it, glass included.</summary>
    protected void NextLayer() { var t = Gpu.Dc.Transform; EndLayer(); NewLayer(); Gpu.Dc.Transform = t; }

    GlassCB ToCB(in Glass g) => new()
    {
        Rect = new Vector4(g.X, g.Y, g.W, g.H) * S,
        Surf = new Vector4(W, H, X - D.Mon.L, Y - D.Mon.T),
        Desk = new Vector4(D.Mon.W, D.Mon.H, g.R * S, g.Corner < 2 ? 2 : g.Corner),
        Tint = new Vector4(g.Tint.R, g.Tint.G, g.Tint.B, g.Tint.A),
        P0 = new Vector4(g.Blur * S, g.Bevel * S, g.Bend * S, g.Rim),
        P1 = new Vector4(g.Alpha, g.ShadowA, g.ShadowS * S, g.Sat),
        P2 = new Vector4(g.Auto, g.Fringe, g.Rot, g.Lift),
        Fill = new Vector4(g.Fill.R, g.Fill.G, g.Fill.B, g.Fill.A),
        Tail = new Vector4(g.TailX * S, g.TailS * S, g.Outline * S, g.Strip * S)
    };

    /// <summary>The standard glass look, shaped by the sliders in Settings.</summary>
    protected Glass MakeGlass(float x, float y, float w, float h, float r, float strength = 1)
    {
        var c = Config.I; bool light = Theme.Light; float t = c.GlassTint, o = c.GlassOpacity + (D.Blind ? .45f : 0);
        return new Glass
        {
            X = x, Y = y, W = w, H = h, R = r, Corner = 2, Blur = 2.5f + t * 16, Bevel = Math.Min(Math.Min(w, h) * .42f, 26), Bend = Math.Min(Math.Min(w, h) * .55f, 34) * strength,
            Rim = 1, Alpha = A, ShadowA = .13f, ShadowS = 14, Sat = 1.12f + t * .25f, Fringe = .10f, Auto = light ? 0 : .30f + t * .15f, Lift = light ? .02f : 0,
            Tint = light ? new Color4(.97f, .97f, .98f, Math.Clamp(.30f + t * .55f + o, 0, 1)) : new Color4(.09f, .095f, .11f, Math.Clamp(.10f + t * .62f + o, 0, 1))
        };
    }
    protected void Add(in Glass g) => glass.Add(g);
    /// <summary>Adds a piece of glass the way that part of Flipside is set to look. Call Edge after NextLayer, for the ones that are only a line.</summary>
    protected void Add(Glass g, string part) { Dress(ref g, part); dressed = g; if (g.Alpha > 0) glass.Add(g); }
    Glass dressed;
    protected static void Dress(ref Glass g, string part)
    {
        var l = Styles.Of(part); string s = Styles.Style(part); bool dyed = l.Colour >= 0; g.R = Math.Min(Math.Min(g.W, g.H) / 2, g.R * l.Round); if (l.Round < .8f) g.Bevel = Math.Min(g.Bevel, Math.Max(5, g.R)); var c = dyed ? Rgb(l.Colour) : Theme.Light ? new Color4(.95f, .95f, .965f, 1) : new Color4(.115f, .12f, .135f, 1); Color4 At(float a) => new(c.R, c.G, c.B, a);
        switch (s)
        {
            case "Frosted": g.Blur = 34; g.Bend *= .35f; g.Tint = At(dyed ? .62f : Theme.Light ? .74f : .50f); g.Auto = dyed ? 0 : g.Auto; break;
            case "Clear": g.Blur = .5f; g.Bend *= 1.2f; g.Tint = At(dyed ? .22f : .03f); g.Auto = 0; g.Lift = 0; break;
            case "Solid": g.Blur = 0; g.Bend = 0; g.Fringe = 0; g.Auto = 0; g.Lift = 0; g.Rim *= .45f; g.Tint = At(1); break;
            case "Outline" or "None": g.Alpha = 0; break;
            default: if (dyed) { g.Tint = At(c.R * .299f + c.G * .587f + c.B * .114f > .60f ? .80f : .56f); g.Auto = 0; } break;
        }
    }
    /// <summary>The line around a part that is set to be just an outline.</summary>
    protected void Edge(string part, Color4 ink) { if (Styles.Style(part) != "Outline") return; var l = Styles.Of(part); var g = dressed; Stroke(g.X + .9f, g.Y + .9f, g.W - 1.8f, g.H - 1.8f, Math.Max(0, g.R - .9f), l.Colour >= 0 ? Rgb(l.Colour) : new Color4(ink.R, ink.G, ink.B, .80f), 1.8f); }
    bool darkInk;
    /// <summary>Whether words on a part should be dark: by its own colour, or by what's behind it when it's see-through.</summary>
    protected bool DarkInk(string part, int x, int y, int w, int h)
    {
        var l = Styles.Of(part); string s = Styles.Style(part); if (s is "Clear" or "Outline" or "None") { float b = D.Brightness(x, y, w, h); return darkInk = b > (darkInk ? .56f : .64f); }
        if (l.Colour < 0) return Theme.Light; var c = Rgb(l.Colour); return c.R * .299f + c.G * .587f + c.B * .114f > .60f;
    }
    /// <summary>A soft dark line under words, for when there's nothing behind them.</summary>
    protected float Halo;
    static string font;
    /// <summary>Lets go of everything that was measured in the old font. Call after a change in Settings.</summary>
    public static void Refont() { if (font == Styles.Font) return; lock (Gpu.Lock) { font = Styles.Font; foreach (var f in formats.Values) f.Dispose(); formats.Clear(); widths.Clear(); } }

    static readonly Dictionary<(float, int, int, bool), IDWriteTextFormat> formats = new();
    static readonly Dictionary<uint, ID2D1SolidColorBrush> brushes = new();
    static IDWriteTextFormat Format_(float size, int weight, int align, bool icon)
    {
        if (formats.TryGetValue((size, weight, align, icon), out var f)) return f;
        f = Gpu.DW.CreateTextFormat(icon ? Win.Icons : font ??= Styles.Font, (FontWeight)weight, Vortice.DirectWrite.FontStyle.Normal, size);
        f.TextAlignment = align == 0 ? TextAlignment.Leading : align == 1 ? TextAlignment.Center : TextAlignment.Trailing;
        f.ParagraphAlignment = ParagraphAlignment.Center; f.WordWrapping = WordWrapping.NoWrap;
        if (!icon) { using var sign = Gpu.DW.CreateEllipsisTrimmingSign(f); f.SetTrimming(new Trimming { Granularity = TrimmingGranularity.Character }, sign); }
        return formats[(size, weight, align, icon)] = f;
    }
    protected ID2D1SolidColorBrush Brush(Color4 c)
    {
        inked = true; c = new Color4(c.R, c.G, c.B, c.A * A);
        uint k = (uint)(c.A * 255) << 24 | (uint)(c.R * 255) << 16 | (uint)(c.G * 255) << 8 | (uint)(c.B * 255);
        if (!brushes.TryGetValue(k, out var b)) { if (brushes.Count > 4000) { foreach (var q in brushes.Values) q.Dispose(); brushes.Clear(); } brushes[k] = b = Gpu.Dc.CreateSolidColorBrush(c); }
        return b;
    }
    protected static Rect Rc(float x, float y, float w, float h) => new(x, y, w, h);
    protected void Text(string s, float x, float y, float w, float h, float size, Color4 c, int weight = 400, int align = 0)
    {
        s = L.Turned(L.T(s)); var f = Format_(size, weight, align, false); if (Halo > 0) { bool pale = c.R + c.G + c.B > 1.5f; Gpu.Dc.DrawText(s ?? "", f, Rc(x, y + 1, w, h), Brush(pale ? Black(Halo * c.A) : White(Halo * c.A)), DrawTextOptions.Clip); }
        Gpu.Dc.DrawText(s ?? "", f, Rc(x, y, w, h), Brush(c), DrawTextOptions.Clip);
    }
    /// <summary>Draws a symbol from Windows' own icon font, centred on a point.</summary>
    protected void Sym(string s, float cx, float cy, float size, Color4 c, int weight = 400)
        => Gpu.Dc.DrawText(s, Format_(size, weight, 1, true), Rc(cx - size * 2, cy - size * 2, size * 4, size * 4), Brush(c));
    static readonly Dictionary<(string, float, int), float> widths = new();
    public static float Measure(string s, float size, int weight = 400)
    {
        s = L.T(s); if (widths.TryGetValue((s ?? "", size, weight), out var known)) return known; if (widths.Count > 3000) widths.Clear();
        return widths[(s ?? "", size, weight)] = MeasureNew(s, size, weight);
    }
    static float MeasureNew(string s, float size, int weight)
    {
        using var l = Gpu.DW.CreateTextLayout(s ?? "", Format_(size, weight, 0, false), 4000, 100); return l.Metrics.WidthIncludingTrailingWhitespace;
    }
    protected void Fill(float x, float y, float w, float h, float r, Color4 c)
    { if (w > 0 && h > 0) Gpu.Dc.FillRoundedRectangle(new RoundedRectangle(new RectangleF(x, y, w, h), r, r), Brush(c)); }
    /// <summary>A filled box, optionally with the soft lit edge that icon tiles have.</summary>
    public void FillPublic(float x, float y, float w, float h, float r, Color4 c, bool rim = false)
    {
        Fill(x, y, w, h, r, c); if (!rim || w < 8) return;
        rimStops ??= Gpu.Dc.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = new Color4(1, 1, 1, .42f) }, new GradientStop { Position = .5f, Color = new Color4(1, 1, 1, .10f) }, new GradientStop { Position = 1, Color = new Color4(1, 1, 1, .30f) } });
        using var lg = Gpu.Dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(x, y), new Vector2(x + w * .25f, y + h)), rimStops); lg.Opacity = A;
        Gpu.Dc.DrawRoundedRectangle(new RoundedRectangle(new RectangleF(x + .5f, y + .5f, w - 1, h - 1), r, r), lg, 1);
    }
    static ID2D1GradientStopCollection rimStops; static readonly Dictionary<(Color4, Color4), ID2D1GradientStopCollection> tileStops = new(); // made once, as they are slow to make
    /// <summary>An icon tile: a little lighter at the top than the bottom, with a lit edge.</summary>
    public void TileFill(float x, float y, float s, float r, Color4 a, Color4 b)
    {
        inked = true; if (!tileStops.TryGetValue((a, b), out var st)) tileStops[(a, b)] = st = Gpu.Dc.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = a }, new GradientStop { Position = 1, Color = b } });
        using var lg = Gpu.Dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(x, y), new Vector2(x, y + s)), st); lg.Opacity = A;
        Gpu.Dc.FillRoundedRectangle(new RoundedRectangle(new RectangleF(x, y, s, s), r, r), lg); FillPublic(x, y, s, s, r, new Color4(0, 0, 0, 0), true);
    }
    static readonly Dictionary<(Color4, Color4), ID2D1LinearGradientBrush> shapeBrushes = new(); static ID2D1LinearGradientBrush shapeRim;
    /// <summary>Fills a tile of any outline with one colour.</summary>
    public void ShapeFill(string shape, float x, float y, float s, Color4 c) { var dc = Gpu.Dc; var old = dc.Transform; dc.Transform = Matrix3x2.CreateScale(s) * Matrix3x2.CreateTranslation(x, y) * old; dc.FillGeometry(Shapes.Geo(shape), Brush(c)); dc.Transform = old; }
    public void ShapeStroke(string shape, float x, float y, float s, Color4 c, float t) { var dc = Gpu.Dc; var old = dc.Transform; dc.Transform = Matrix3x2.CreateScale(s) * Matrix3x2.CreateTranslation(x, y) * old; dc.DrawGeometry(Shapes.Geo(shape), Brush(c), t / s); dc.Transform = old; }
    /// <summary>TileFill for the outlines that aren't a rounded square or a circle.</summary>
    public void ShapeTile(string shape, float x, float y, float s, Color4 a, Color4 b)
    {
        inked = true; var dc = Gpu.Dc; if (!shapeBrushes.TryGetValue((a, b), out var br)) { using var st = dc.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = a }, new GradientStop { Position = 1, Color = b } }); shapeBrushes[(a, b)] = br = dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(0, 0), new Vector2(0, 1)), st); }
        if (shapeRim == null) { using var st = dc.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = White(.42f) }, new GradientStop { Position = .5f, Color = White(.10f) }, new GradientStop { Position = 1, Color = White(.30f) } }); shapeRim = dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(0, 0), new Vector2(.25f, 1)), st); }
        var old = dc.Transform; dc.Transform = Matrix3x2.CreateScale(s) * Matrix3x2.CreateTranslation(x, y) * old; br.Opacity = A; shapeRim.Opacity = A; dc.FillGeometry(Shapes.Geo(shape), br); dc.DrawGeometry(Shapes.Geo(shape), shapeRim, 1 / s); dc.Transform = old;
    }
    public void StrokePublic(float x, float y, float w, float h, float r, Color4 c, float t) => Stroke(x, y, w, h, r, c, t);
    /// <summary>A soft shadow under a solid tile.</summary>
    public void TileShadow(float x, float y, float s, float r) { for (int i = 4; i >= 1; i--) { float g = i * s * .014f; Fill(x - g, y - g + s * .035f, s + g * 2, s + g * 2, r + g, Black(.055f)); } }
    public ID2D1Brush BrushPublic(Color4 c) => Brush(c);
    protected void Stroke(float x, float y, float w, float h, float r, Color4 c, float t = 1) => Gpu.Dc.DrawRoundedRectangle(new RoundedRectangle(new RectangleF(x, y, w, h), r, r), Brush(c), t);
    protected void Dot(float cx, float cy, float r, Color4 c) => Gpu.Dc.FillEllipse(new Ellipse(new Vector2(cx, cy), r, r), Brush(c));
    protected void Ring(float cx, float cy, float r, Color4 c, float t) => Gpu.Dc.DrawEllipse(new Ellipse(new Vector2(cx, cy), r, r), Brush(c), t);
    protected void Line(float x0, float y0, float x1, float y1, Color4 c, float t = 1) => Gpu.Dc.DrawLine(new Vector2(x0, y0), new Vector2(x1, y1), Brush(c), t);
    public float Alpha_ { get => A; set => A = value; }
    public void ImagePublic(ID2D1Bitmap b, float x, float y, float w, float h) => Image(b, x, y, w, h);
    protected void Image(ID2D1Bitmap b, float x, float y, float w, float h, float a = 1)
    { if (b != null) inked = true; if (b != null) Gpu.Dc.DrawBitmap(b, new RawRectF(x, y, x + w, y + h), a * A, InterpolationMode.HighQualityCubic, null, null); }
    protected void RoundImage(ID2D1Bitmap b, float x, float y, float w, float h, float r)
    {
        if (b == null) return; inked = true;
        using var br = Gpu.Dc.CreateBitmapBrush(b, new BitmapBrushProperties1(ExtendMode.Clamp, ExtendMode.Clamp, InterpolationMode.HighQualityCubic));
        br.Transform = Matrix3x2.CreateScale(w / b.Size.Width, h / b.Size.Height) * Matrix3x2.CreateTranslation(x, y); br.Opacity = A;
        Gpu.Dc.FillRoundedRectangle(new RoundedRectangle(new RectangleF(x, y, w, h), r, r), br);
    }
    /// <summary>A few lines of a song, sliding up as it goes on. The one being sung is bright.</summary>
    protected void LyricLines(float x, float y, float w, float h, float at, int now, float row, float size, int align, Color4? ink = null)
    {
        var c = ink ?? White(.97f); float a0 = A, mid = y + h / 2; Gpu.Dc.PushAxisAlignedClip(new RawRectF(x - 4, y, x + w + 4, y + h), AntialiasMode.PerPrimitive); int half = (int)(h / row / 2) + 2;
        for (int k = Math.Max(0, (int)at - half); k <= Math.Min(Lyrics.Lines.Count - 1, (int)at + half); k++) { float d = k - at, cy = mid + d * row, near = Math.Clamp(1 - MathF.Abs(d), 0, 1), end = Math.Clamp((h / 2 + row * .2f - MathF.Abs(cy - mid)) / (row * .75f), 0, 1); if (end <= 0) continue; var s = Lyrics.Lines[k].s; A = a0 * end * (.34f + .63f * near); L.Raw = true; float fit = Math.Min(1, w / Math.Max(1, Measure(s.Length == 0 ? "♪" : s, size, 650))); Text(s.Length == 0 ? "♪" : s, x, cy - row / 2, w, row, MathF.Floor(Math.Max(size * .70f, size * fit * .985f) * 2) / 2, c, 650, align); L.Raw = false; }
        A = a0; Gpu.Dc.PopAxisAlignedClip();
    }
    protected static Color4 Fg => Theme.Light ? new Color4(.08f, .08f, .1f, 1) : new Color4(1, 1, 1, 1);
    protected static Color4 Fg2 => Theme.Light ? new Color4(.1f, .1f, .12f, .62f) : new Color4(1, 1, 1, .66f);
    protected static Color4 White(float a = 1) => new(1, 1, 1, a);
    protected static Color4 Black(float a = 1) => new(0, 0, 0, a);

    // ---------- mouse ----------

    protected Hit Area(string id, float x, float y, float w, float h, Action click = null)
    { var q = new Hit { Id = id, R = new RectangleF(x, y, w, h), Click = click }; hits.Add(q); return q; }
    Hit At(float x, float y) { for (int i = last.Count - 1; i >= 0; i--) if (last[i].R.Contains(x, y)) return last[i]; return null; }
    protected virtual void Moved() { }
    protected virtual void Left() { }
    protected virtual bool Message(uint m, IntPtr w, IntPtr l, ref IntPtr r) => false;
    /// <summary>Like Ease, but stops as soon as what's left is too small to see, instead of drawing a dozen more frames that look the same.</summary>
    protected bool EaseShort(Spring s, float dt, float near = .006f) { if (MathF.Abs(s.To - s.V) < near && MathF.Abs(s.Vel) < near * 12) s.Snap(s.To); return Ease(s, dt); }
    protected bool Ease(Spring s, float dt) { bool m = s.Step(dt); if (m) Animating = true; return m; }

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        if (byHwnd.TryGetValue(h, out var s)) try { IntPtr r = 0; if (s.Message(m, w, l, ref r) || s.Mouse(m, w, l)) return r; } catch (Exception e) { Log.Write("msg " + e); }
        if (m == 0x21 && s is { TakesFocus: false }) return 3; // clicking a panel doesn't take focus from your app
        return N.DefWindowProc(h, m, w, l);
    }
    bool Mouse(uint m, IntPtr w, IntPtr l)
    {
        if (m is < 0x200 or > 0x20E && m != 0x2A3) return false;
        if (Closing) return true; if (m == 0x2A3 && App.Hold) return true; if (m == 0x2A3) { if (grab == null) { Inside = false; Mx = My = -1; SetHot(null); Left(); Dirty = true; } return true; }
        if (m == 0x20A)
        {
            var hw = At(Mx, My); hw?.Wheel?.Invoke((short)((long)w >> 16)); Dirty = true; return true;
        }
        Mx = (short)((long)l & 0xFFFF) / S; My = (short)(((long)l >> 16) & 0xFFFF) / S; Dirty = true;
        if (!Inside) { Inside = true; var t = new TRACKMOUSEEVENT { cbSize = Marshal.SizeOf<TRACKMOUSEEVENT>(), dwFlags = 2, hwndTrack = Hwnd }; N.TrackMouseEvent(ref t); }
        switch (m)
        {
            case 0x200:
                if (grab != null)
                {
                    if (!dragging && (MathF.Abs(Mx - downX) > 5 || MathF.Abs(My - downY) > 5)) dragging = true;
                    if (dragging || grab.Id.StartsWith("slide")) grab.Drag?.Invoke(Mx, My);
                }
                else SetHot(At(Mx, My));
                Moved(); break;
            case 0x201 or 0x203:
                if (body.Width > 0 && !body.Contains(Mx, My)) { ShadowClick(); break; }
                grab = At(Mx, My); Pressed = grab?.Id; downX = Mx; downY = My; dragging = false; N.SetCapture(Hwnd);
                if (grab != null && grab.Id.StartsWith("slide")) grab.Drag?.Invoke(Mx, My);
                break;
            case 0x202:
                var g = grab; grab = null; Pressed = null; N.ReleaseCapture();
                if (g != null) { if (dragging && g.Drag != null) g.Drop?.Invoke(); else if (At(Mx, My)?.Id == g.Id) g.Click?.Invoke(); }
                dragging = false; break;
            case 0x205: At(Mx, My)?.Right?.Invoke(); break;
        }
        return true;
    }
    void SetHot(Hit q) { if (q?.Id == Hot) return; Hot = q?.Id; Dirty = true; q?.Enter?.Invoke(); }
    /// <summary>Pretends the mouse is here. Only the test script uses this.</summary>
    public void Poke(float x, float y, int press) { poked = Clock.Now; IntPtr l = (IntPtr)(((int)(y * S) << 16) | ((int)(x * S) & 0xFFFF)); Inside = true; Mouse(0x200, 0, l); if (press == 3) Mouse(0x201, 0, l); else if (press == 4) Mouse(0x202, 0, l); if (press == 1) { Mouse(0x201, 0, l); Mouse(0x202, 0, l); } else if (press == 2) Mouse(0x205, 0, l); }
    /// <summary>For testing: presses, then lets go after the mouse has already left.</summary>
    public void LoseGrab() { IntPtr l = (IntPtr)(((int)(My * S) << 16) | ((int)(Mx * S) & 0xFFFF)); Mouse(0x201, 0, l); Mouse(0x2A3, 0, 0); grab = null; Pressed = null; dragging = false; N.ReleaseCapture(); poked = -9999; }
    long poked = -9999;
    /// <summary>Windows doesn't always say when the mouse has left, for example after letting go of a button somewhere else. This looks for itself, so nothing stays lit up or grown.</summary>
    public static void CheckMouse()
    {
        if (App.Hold) return; IntPtr under = 0; bool looked = false;
        foreach (var s in All) { if (!s.Inside || !s.OnScreen || s.grab != null || Clock.Now - s.poked < 1500) continue; if (!looked) { looked = true; N.GetCursorPos(out var p); under = N.WindowFromPoint(p); } if (under != s.Hwnd) s.Leave(); }
    }
    public void Leave() { if (!Inside) return; Inside = false; Mx = My = -1; SetHot(null); Left(); Dirty = true; }
    public ID3D11Texture2D Buffer() => sc.GetBuffer<ID3D11Texture2D>(0);
    static POINT? pretend; protected static POINT Cursor { get { if (pretend is { } q) return q; N.GetCursorPos(out var p); return p; } }
    public void PokeDrag(float x1, float x2, float y, bool down = false)
    {
        int sx = X, sy = Y; void Pretend(float x) => pretend = new POINT { X = sx + (int)((down ? y : x) * S), Y = sy + (int)((down ? x : y) * S) }; Pretend(x1);
        IntPtr At_(float x) => (IntPtr)(((int)((down ? x : y) * S) << 16) | ((int)((down ? y : x) * S) & 0xFFFF)); Inside = true; Mouse(0x200, 0, At_(x1)); Mouse(0x201, 0, At_(x1));
        for (int i = 1; i <= 12; i++) { int n = i; Ui.After(i * 25, () => { Pretend(x1 + (x2 - x1) * n / 12); Mouse(0x200, 0, At_(x1 + (x2 - x1) * n / 12)); if (n == 12) { Mouse(0x202, 0, At_(x2)); pretend = null; } }); }
    }
    public bool Contains(int sx, int sy) => Visible && sx >= X && sy >= Y && sx < X + W && sy < Y + H && (body.Width == 0 || body.Contains((sx - X) / S, (sy - Y) / S)) && (rgn.Length == 0 || rgn.Any(q => sx - X >= q.L && sx - X < q.R && sy - Y >= q.T && sy - Y < q.B)); public bool Held => grab != null;

    public (byte[] px, int w, int h) Snapshot() { Render(0); /* the readable buffer is always one drawing behind */ using var t = sc.GetBuffer<ID3D11Texture2D>(0); return (Gpu.ReadBack(t, W, H), W, H); }
    protected static Color4 Rgb(int hex, float a = 1) => new(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f, a);
}

/// <summary>Runs work on the drawing thread, plus simple repeating timers.</summary>
public static class Ui
{
    static readonly ConcurrentQueue<Action> q = new();
    static readonly List<(long at, int every, Action a)> timers = new();
    /// <summary>To the millisecond. Windows' everyday clock only moves every 16 ms, so waiting by it means waking up, seeing the old time and going round again.</summary>
    static long Now => Clock.Film >= 0 ? Clock.Film : System.Diagnostics.Stopwatch.GetTimestamp() / (System.Diagnostics.Stopwatch.Frequency / 1000);
    public static void Post(Action a) { q.Enqueue(a); N.SetEvent(Gpu.Wake); }
    /// <summary>Regular jobs share the same ticks, 50 ms apart, so the app wakes up once for several of them and sleeps in between.</summary>
    static long Tick(long now, int ms) { if (Lean.Away && ms >= 60 && Clock.Film < 0) ms = ms == 250 ? 250 : Math.Max(ms, 1000); return ms < 100 ? now + ms : (now + ms + 25) / 50 * 50; }
    /// <summary>Back from a rest: every regular job goes back to its own pace now, instead of after its long wait.</summary>
    public static void Hurry() { long now = Now; for (int i = 0; i < timers.Count; i++) if (timers[i].every > 0) timers[i] = (Math.Min(timers[i].at, Tick(now, timers[i].every)), timers[i].every, timers[i].a); }
    public static void Every(int ms, Action a) => timers.Add((Tick(Now, ms), ms, a));
    public static void After(int ms, Action a) { if (Environment.CurrentManagedThreadId == App.UiThread) timers.Add((Now + ms, 0, a)); else Post(() => After(ms, a)); }
    public static int Fired;
    public static bool Measure; static readonly Dictionary<string, (int n, double ms)> cost = new();
    static void Safe(Action a) { long t = Measure ? System.Diagnostics.Stopwatch.GetTimestamp() : 0; try { a(); } catch (Exception e) { Log.Write("ui " + e); } if (t == 0) return; var k = a.Method.DeclaringType.FullName.Replace("Flipside.", "") + "." + a.Method.Name; cost.TryGetValue(k, out var c); cost[k] = (c.n + 1, c.ms + System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds); }
    /// <summary>What the regular jobs cost since Measure was switched on, the dearest first.</summary>
    public static string Costs() { var s = string.Join(", ", cost.OrderByDescending(c => c.Value.ms).Take(9).Select(c => $"{c.Key} {c.Value.n}x {c.Value.ms:0.0} ms")); cost.Clear(); Measure = false; return s; }
    public static int Run()
    {
        while (q.TryDequeue(out var a)) Safe(a);
        long now = Now; long next = now + 1000;
        for (int i = 0; i < timers.Count; i++)
        {
            var t = timers[i];
            if (t.at <= now + 1) { Fired++; if (t.every > 0) timers[i] = (Tick(now, t.every), t.every, t.a); else timers.RemoveAt(i--); Safe(t.a); }
        }
        foreach (var t in timers) next = Math.Min(next, t.at);
        return (int)Math.Clamp(next - Now, 1, 1000);
    }
}
