using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace Flipside;

public class Dock : Surface
{
    const float Room = 170; // space above the dock for grown icons and labels
    readonly Spring hover = new(0, 340, 32), slide = new(0, 210, 27), tip = new(0, 420, 36), width = new(0, 300, 32);
    AppItem hot, dragItem; float dragX, dragY; bool want = true; long hotSince, leaveAt; string tipText = ""; float tipX;
    public RECT Bounds;    // where the dock sits, in screen pixels
    static float B => Config.I.DockSize; static float Gap => B * .21f; static float PadX => B * .27f; static float Top => B * .24f; static float Bot => B * .36f;
    static float DockH => B + Top + Bot;

    public Dock() : base("Flipside Dock", Gpu.Mon.L, Gpu.Mon.B - (int)((Room + 130) * Gpu.Scale), Gpu.Mon.W, (int)((Room + 130) * Gpu.Scale))
    {
        Apps.Changed += () => Dirty = true;
        Ui.Every(160, Watch);
    }

    void Watch()
    {
        bool over = Inside || App.Preview.Visible || App.Popup.Visible && App.Popup.Owner == this || dragItem != null;
        bool show = Config.I.DockHide switch { "Never" => true, "Always" => over, _ => over || !Apps.Covered(Bounds) };
        if (show) { leaveAt = 0; want = true; } else if (want) { if (leaveAt == 0) leaveAt = Clock.Now + 350; else if (Clock.Now > leaveAt) want = false; }
        if ((slide.To < .5f) != want) { slide.To = want ? 0 : 1; Dirty = true; }
        if (hot != null && Inside && Config.I.Previews && hot.Wins.Count > 0 && !dragging && Clock.Now - hotSince > 420 && App.Preview.Item != hot && !App.Popup.Visible) App.Preview.Open(hot, CenterOf(hot));
    }
    readonly Dictionary<AppItem, (float x, float s)> placed = new();
    public int CenterOf(AppItem i) => placed.TryGetValue(i, out var p) ? X + (int)((p.x + p.s / 2) * S) : X + W / 2;

    static bool HasTile(AppItem i) => i.Kind != Kind.Trash;

    protected override void Draw(float dt)
    {
        float w = W / S, h = H / S;
        Ease(slide, dt); Ease(hover, dt); Ease(tip, dt);
        float baseY = h - 10 - DockH + slide.V * (DockH + 24);   // top of the dock
        var list = Apps.Items.ToList(); list.RemoveAll(i => i.Gone && i.Appear.V < .01f && !i.Appear.Moving); Apps.Items.RemoveAll(i => i.Gone && i.Appear.V < .01f && !i.Appear.Moving);
        list.Add(Apps.Trash); foreach (var i in list) { Ease(i.Appear, dt); Ease(i.Shift, dt); }

        // resting layout, then grow icons near the mouse
        float sepW = Gap * 1.6f; int n = list.Count; var rest = new float[n]; var size = new float[n]; float total = 0;
        for (int k = 0; k < n; k++) { if (list[k].Kind == Kind.Trash) total += sepW; rest[k] = total; total += (B + (k < n - 1 ? Gap : 0)) * list[k].Appear; }
        float left0 = (w - total) / 2, mx = Mx < 0 && hover.V > .01f ? lastMx : Mx; if (Mx >= 0) lastMx = Mx;
        float reach = (B + Gap) * 2.4f;
        for (int k = 0; k < n; k++)
        {
            float d = MathF.Abs(mx - (left0 + rest[k] + B / 2)); float g = d < reach ? .5f + .5f * MathF.Cos(MathF.PI * d / reach) : 0;
            size[k] = B * (1 + Config.I.Magnify * g * hover.V);
        }
        // keep the point under the mouse still while neighbours grow
        float grown = 0, before = 0; bool found = false;
        for (int k = 0; k < n; k++)
        {
            float r0 = left0 + rest[k], cell = (B + Gap) * list[k].Appear;
            if (!found) { if (mx < r0) found = true; else if (mx < r0 + cell || k == n - 1) { before += (size[k] - B) * Math.Clamp((mx - r0) / Math.Max(1, B), 0, 1); found = true; } else before += size[k] - B; }
            grown += (size[k] - B) * list[k].Appear;
        }
        float left = left0 - (hover.V > .001f ? before : 0);
        float dockW = total + grown + PadX * 2, dockX = left - PadX;

        Bounds = new RECT(X + (int)((left0 - PadX) * S), Y + (int)((h - 10 - DockH) * S), X + (int)((left0 + total + PadX) * S), Y + H);
        var gl = MakeGlass(dockX, baseY, dockW, DockH, DockH * .315f); gl.Corner = 2.3f; Add(gl);
        NextLayer();

        // icons
        placed.Clear(); float cur = left; float floor = baseY + Top + B; AppItem newHot = null;
        bool darkDots = Gpu.Brightness(Bounds.L, Bounds.T, Bounds.W, Bounds.H) > .66f; var dotC = darkDots ? Black(.85f) : White(.95f);
        for (int k = 0; k < n; k++)
        {
            var it = list[k]; float s = size[k] * it.Appear;
            if (it.Kind == Kind.Trash) { cur += sepW * .5f; Line(cur - Gap * .5f, baseY + DockH * .16f, cur - Gap * .5f, baseY + DockH * .84f, White(.34f), 1); cur += sepW * .5f; }
            float x = cur + it.Shift.V, y = floor - s;
            if (it.BounceT >= 0)
            {
                Animating = true; it.BounceT += dt; float p = it.BounceT % .62f / .62f; if (it.BounceT < 100) y -= B * .55f * 4 * p * (1 - p);
                if (it.BounceT >= 100 || it.BounceT > 6) it.BounceT = -1;
            }
            cur += s + (k < n - 1 ? Gap : 0) * it.Appear; placed[it] = (x, s);
            if (it == dragItem) { x = dragX - s / 2; y = Math.Min(y, dragY - s / 2); }
            var dim = it == dragItem && dragY < baseY - 60 ? .5f : 1f;
            A = Math.Clamp(it.Appear * 1.4f - .4f, 0, 1) * dim; DrawIcon(it, x, y, s); A = 1;
            if (Config.I.RunningDots && it.Wins.Count > 0) Dot(x + s / 2, baseY + DockH - Bot * .42f, B * .046f, dotC);
            var target = it; var ar = Area("i" + it.Key, x - Gap / 2, baseY - 4, s + Gap, DockH + 14, () => { App.Preview.Hide(); Apps.Click(target); });
            ar.Right = () => Menu(target); ar.Drag = (a, b) => Dragging(target, a, b); ar.Drop = Dropped;
            if (Inside && Mx >= ar.R.X && Mx < ar.R.X + ar.R.Width && My >= y - 6) newHot = it;
        }
        if (newHot != hot) { hot = newHot; hotSince = Clock.Now; if (hot != null && App.Preview.Visible) { { var next = hot; int at = CenterOf(hot); Ui.Post(() => { if (next.Wins.Count > 0 && Config.I.Previews) App.Preview.Open(next, at); else App.Preview.HideSoon(); }); } } }
        hover.To = Inside && slide.V < .5f && !App.Popup.Visible ? 1 : 0; if (hover.Moving) Animating = true;

        // label
        bool showTip = hot != null && Inside && !(App.Preview.Visible && App.Preview.Item == hot) && !App.Popup.Visible && dragItem == null;
        tip.To = showTip ? 1 : 0; if (tip.Moving) Animating = true;
        if (showTip) { tipText = hot.Name; tipX = placed[hot].x + placed[hot].s / 2; }
        if (tip.V > .02f)
        {
            float tw = Measure(tipText, 13, 500) + 26, th = 30, ty = baseY + Top + B - B * (1 + Config.I.Magnify) - th - 12 + (1 - tip.V) * 5;
            float tx = Math.Clamp(tipX - tw / 2, 6, w - tw - 6);
            var g = MakeGlass(tx, ty, tw, th, 15, .5f); g.Alpha = Math.Clamp(tip.V, 0, 1); g.TailS = 8; g.TailX = tipX - tx - tw / 2; g.Blur = 9; g.Tint = Theme.Light ? new Color4(1, 1, 1, .72f) : new Color4(.10f, .12f, .15f, .62f); g.Rim = .55f; g.ShadowS = 10; Add(g);
            NextLayer(); A = Math.Clamp(tip.V, 0, 1); Text(tipText, tx, ty - 1, tw, th, 13, Fg, 500, 1); A = 1;
        }

        // only the dock itself catches the mouse; everything above it passes through
        int Px(float v) => (int)(v * S);
        if (slide.V > .98f && !slide.Moving) Region(new RECT(Px(left0 - PadX), H - 2, Px(left0 + total + PadX), H));
        else if (hover.V > .01f || tip.V > .02f || dragItem != null) Region(new RECT(Px(dockX - 60), Px(baseY - (dragItem != null ? 160 : B * Config.I.Magnify + 70)), Px(dockX + dockW + 60), H));
        else Region(new RECT(Px(dockX - 22), Px(Math.Min(baseY - 14, floor - B * 1.7f)), Px(dockX + dockW + 22), H));
    }
    float lastMx;

    /// <summary>Draws one icon with its tile. Also used by search results.</summary>
    void DrawIcon(AppItem it, float x, float y, float s)
    {
        if (HasTile(it)) Tile(this, x, y, s, it.Kind != Kind.App);
        switch (it.Kind)
        {
            case Kind.Files: Art.Folder(this, x, y, s); break;
            case Kind.Launcher: Art.Grid(this, x, y, s); break;
            case Kind.Trash: Art.Bin(this, x, y, s, Apps.TrashFull); break;
            default: var b = Icons.Get(it.IconKey); if (b != null) Image(b, x, y, s, s); else Fill(x + s * .3f, y + s * .3f, s * .4f, s * .4f, s * .1f, White(.12f)); break;
        }
    }
    public static void Tile(Surface on, float x, float y, float s, bool own) => Art.Tile(on, x, y, s, own);

    void Dragging(AppItem it, float x, float y)
    {
        if (it.Kind != Kind.App) return; if (dragItem == null) { dragItem = it; App.Preview.Hide(); }
        dragX = x; dragY = y; Dirty = true;
        int me = Apps.Items.IndexOf(it); if (me < 0) return;
        for (int k = 2; k < Apps.Items.Count; k++)
        {
            var o = Apps.Items[k]; if (o == it || !placed.TryGetValue(o, out var p)) continue; float mid = p.x + p.s / 2 - o.Shift.V;
            if (k < me && x < mid || k > me && x > mid) { Apps.Items.RemoveAt(me); Apps.Items.Insert(k, it); o.Shift.V += (k < me ? -1 : 1) * (B + Gap); o.Shift.To = 0; break; }
        }
    }
    void Dropped()
    {
        var it = dragItem; dragItem = null; Dirty = true; if (it == null) return;
        if (dragY < H / S - 10 - DockH - 60) { it.Pinned = false; if (it.Wins.Count == 0) { it.Gone = true; it.Appear.To = 0; } } else it.Pinned = true;
        Apps.SavePins();
    }

    void Menu(AppItem it)
    {
        App.Preview.Hide(); var m = new List<MenuItem>();
        if (it.Kind == Kind.Trash) { m.Add(new("Open", () => Apps.Click(it))); m.Add(new("Empty Recycle Bin…", Actions.EmptyTrash) { Off = !Apps.TrashFull }); }
        else if (it.Kind == Kind.Launcher) m.Add(new("Open", () => Apps.Click(it)));
        else
        {
            foreach (var h in it.Wins.Take(12)) { var hh = h; m.Add(new(N.Text(h), () => N.Focus(hh)) { Check = h == Apps.Active, Icon = N.IsIconic(h) ? "\uE921" : null }); }
            if (it.Wins.Count > 0) m.Add(MenuItem.Line);
            m.Add(new(it.Wins.Count > 0 ? "New Window" : "Open", () => Apps.Start(it)));
            if (it.Kind == Kind.App)
            {
                m.Add(new(it.Pinned ? "Remove from Dock" : "Keep in Dock", () => { it.Pinned = !it.Pinned; if (!it.Pinned && it.Wins.Count == 0) { it.Gone = true; it.Appear.To = 0; } Apps.SavePins(); Dirty = true; }));
                if (it.Exe != null) m.Add(new("Show in File Explorer", () => N.Open("explorer.exe", $"/select,\"{it.Exe}\"")));
            }
            if (it.Wins.Count > 0) { m.Add(MenuItem.Line); m.Add(new(it.Wins.Count > 1 ? $"Close {it.Wins.Count} Windows" : "Quit", () => { foreach (var h in it.Wins.ToArray()) N.PostMessage(h, 0x10, 0, 0); })); }
        }
        m.Add(MenuItem.Line); m.Add(new("Dock Settings…", () => App.OpenSettings("Desktop & Dock")));
        App.Popup.Open(this, m, CenterOf(it), Bounds.T - (int)(8 * S), true);
    }
}

/// <summary>Flipside's own artwork, drawn as shapes so it stays sharp at any size.</summary>
public static class Art
{
    static readonly Dictionary<string, ID2D1PathGeometry> geo = new();
    static Color4 Ink(float v = 1, float a = 1) => Config.I.IconStyle == "Tinted" ? new Color4(Math.Min(1, Theme.Accent.R * (.5f + v * .7f)), Math.Min(1, Theme.Accent.G * (.5f + v * .7f)), Math.Min(1, Theme.Accent.B * (.5f + v * .7f)), a) : new Color4(v, v, v, a);
    static bool Colour => Config.I.IconStyle is "Default" or "Dark";

    public static void Tile(Surface on, float x, float y, float s, bool own)
    {
        var c = Config.I; float r = c.IconShape == "Circles" ? s / 2 : s * .30f;
        if (c.IconShape == "No tile") return;
        if (c.IconStyle == "Transparent") on.FillPublic(x, y, s, s, r, Theme.Light ? new Color4(.36f, .38f, .44f, .50f) : new Color4(.40f, .41f, .43f, .46f), true);
        else if (own) on.FillPublic(x, y, s, s, r, c.IconStyle == "Default" ? new Color4(.97f, .97f, .98f, 1) : new Color4(.15f, .15f, .17f, 1), true);
    }
    public static void Folder(Surface on, float x, float y, float s)
    {
        float u = s / 100; Color4 back = Colour ? new(.93f, .66f, .14f, 1) : Ink(.68f), front = Colour ? new(1, .80f, .30f, 1) : Ink(.98f), lip = Colour ? new(.16f, .52f, .93f, 1) : Ink(.60f);
        on.FillPublic(x + 21 * u, y + 27 * u, 30 * u, 20 * u, 5 * u, back); on.FillPublic(x + 21 * u, y + 32 * u, 58 * u, 38 * u, 6 * u, back);
        on.FillPublic(x + 21 * u, y + 39 * u, 58 * u, 35 * u, 6 * u, front); on.FillPublic(x + 37 * u, y + 61 * u, 26 * u, 13 * u, 4 * u, lip);
    }
    public static void Grid(Surface on, float x, float y, float s)
    {
        float u = s / 100; int[] cols = { 0xFF5F57, 0xFFBD2E, 0x28C840, 0x2F7CF6, 0xA259FF, 0xFF6FB1, 0x34C7F3, 0xFF9F0A, 0x8E8E93 };
        for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++) { int k = cols[j * 3 + i]; var c = Colour ? new Color4(((k >> 16) & 255) / 255f, ((k >> 8) & 255) / 255f, (k & 255) / 255f, 1) : Ink(.98f - .10f * j); on.FillPublic(x + (22 + i * 20) * u, y + (22 + j * 20) * u, 16 * u, 16 * u, 4.6f * u, c); }
    }
    public static void Bin(Surface on, float x, float y, float s, bool full)
    {
        var dc = Gpu.Dc; var old = dc.Transform; dc.Transform = Matrix3x2.CreateScale(s / 100) * Matrix3x2.CreateTranslation(x, y) * old;
        if (full) { dc.FillGeometry(Poly("p1", 30, 20, 47, 6, 60, 22), on.BrushPublic(new(.98f, .98f, .98f, .95f))); dc.FillGeometry(Poly("p2", 48, 22, 66, 5, 76, 22), on.BrushPublic(new(.86f, .87f, .89f, .95f))); dc.FillGeometry(Poly("p3", 24, 22, 30, 11, 45, 22), on.BrushPublic(new(.78f, .80f, .82f, .95f))); }
        using (var st = dc.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = new Color4(.93f, .95f, .96f, .92f) }, new GradientStop { Position = .55f, Color = new Color4(.74f, .77f, .79f, .80f) }, new GradientStop { Position = 1, Color = new Color4(.88f, .90f, .91f, .88f) } }))
        using (var lg = dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(20, 20), new Vector2(80, 92)), st)) dc.FillGeometry(Poly("bin", 17, 20, 83, 20, 74, 92, 26, 92), lg);
        on.FillPublic(14, 15, 72, 9, 4.5f, new Color4(1, 1, 1, .95f)); on.FillPublic(19, 18, 62, 3.6f, 1.8f, new Color4(.42f, .45f, .48f, .75f));
        dc.Transform = old;
    }
    static ID2D1PathGeometry Poly(string k, params float[] p)
    {
        if (geo.TryGetValue(k, out var g)) return g;
        g = Gpu.D2F.CreatePathGeometry(); using var s = g.Open(); s.BeginFigure(new Vector2(p[0], p[1]), FigureBegin.Filled); for (int i = 2; i < p.Length; i += 2) s.AddLine(new Vector2(p[i], p[i + 1])); s.EndFigure(FigureEnd.Closed); s.Close(); return geo[k] = g;
    }
}

/// <summary>Live pictures of an app's open windows, fanned out above the dock.</summary>
public class Preview : Surface
{
    class Card { public IntPtr H; public WinCapture Cap; public Spring In = new(0, 230, 21), Lift = new(0, 380, 30); public float W, Ht; public string Title; public float Delay; public ID3D11ShaderResourceView Demo; }
    public AppItem Item; readonly List<Card> cards = new(); long closeAt; const float Strip = 24, G = 14;
    public override bool UsesBackdrop => false;
    public Preview() : base("Flipside Previews", Gpu.Mon.L, Gpu.Mon.B - 400, 600, 260) { Ui.Every(80, Tick); }

    void Tick()
    {
        if (!Visible || App.Hold) return;
        N.GetCursorPos(out var p); bool on = p.X >= X && p.X < X + W && p.Y >= Y && p.Y < Y + H + 20 * S || App.Dock.Inside && Item != null;
        if (on && !soon) closeAt = 0; else if (closeAt == 0) closeAt = Clock.Now + 260; else if (Clock.Now > closeAt) Hide();
        if (Inside) soon = false;
        foreach (var c in cards.ToArray()) if (!N.IsWindow(c.H)) { cards.Remove(c); c.Cap?.Dispose(); if (cards.Count == 0) Hide(); else Layout(center); }
    }
    AppItem shown; bool soon; int center; public void HideSoon() { soon = true; }

    public void Open(AppItem it, int cx)
    {
        soon = false; closeAt = 0; if (Item == it && Visible) return; if (Closing) HideNow(); Clear(); Item = shown = it; center = cx; int k = 0;
        foreach (var h in it.Wins.Take(6))
        {
            var f = N.Frame(h); float fw = Math.Max(200, f.W), fh = Math.Max(120, f.H); if (N.IsIconic(h)) { fw = 1600; fh = 900; }
            float sc = Math.Min(236 / fw, 150 / fh); var c = new Card { H = h, Title = N.Text(h), W = Math.Max(130, fw * sc), Ht = Math.Max(80, fh * sc) + Strip, Delay = k++ * .045f };
            c.Cap = WinCapture.For(h, () => Dirty = true); c.In.To = 1; cards.Add(c);
        }
        if (cards.Count == 0) return; Layout(cx); if (Visible) Dirty = true; else Show();
    }
    void Layout(int cx)
    {
        float w = cards.Sum(c => c.W + G) + 50, h = cards.Max(c => c.Ht) + 56; int pw = (int)(w * S), ph = (int)(h * S);
        Place(Math.Clamp(cx - pw / 2, Gpu.Mon.L, Math.Max(Gpu.Mon.L, Gpu.Mon.R - pw)), App.Dock.Bounds.T - ph + (int)(12 * S), pw, ph);
    }
    /// <summary>Preview cards made from pictures, used when filming.</summary>
    public void OpenDemo(AppItem it, int cx, params (string title, ID3D11ShaderResourceView srv)[] w)
    {
        if (Closing) HideNow(); Clear(); Item = shown = it; center = cx; int k = 0;
        foreach (var q in w) { var c = new Card { Title = q.title, W = 236, Ht = 148 + Strip, Delay = k++ * .05f, Demo = q.srv }; c.In.To = 1; cards.Add(c); }
        Layout(cx); Show();
    }
    void Clear() { foreach (var c in cards) c.Cap?.Dispose(); cards.Clear(); }
    protected override bool ClosesSoftly => true; protected override bool Closed => cards.All(c => c.In.V < .04f);
    protected override void BeginClose() { Item = null; foreach (var c in cards) { c.Delay = 0; c.In.K = 620; c.In.D = 50; c.In.To = 0; } }
    protected override void AfterClose() => Clear();

    protected override void Draw(float dt)
    {
        float x = 25 + G / 2, floor = H / S - 30; int k = 0;
        foreach (var c in cards)
        {
            if (c.Delay > 0) { c.Delay -= dt; Animating = true; } else Ease(c.In, dt);
            bool hot = Hot != null && Hot.EndsWith("#" + k); c.Lift.To = hot ? 1 : 0; Ease(c.Lift, dt);
            float p = c.In.V, sc = .55f + .45f * p + c.Lift.V * .035f, w = c.W * sc, h = c.Ht * sc, cx = x + c.W / 2, cy = floor - c.Ht / 2 + (1 - p) * 46 - c.Lift.V * 5;
            float rot = (1 - p) * (k % 2 == 0 ? -.22f : .16f); A = Math.Clamp(p * 1.3f, 0, 1); bool light = Theme.Light;
            var strip = light ? new Color4(.97f, .97f, .97f, 1) : new Color4(.15f, .15f, .16f, 1); var tex = c.Demo ?? c.Cap?.Srv;
            Add(new Glass { X = cx - w / 2, Y = cy - h / 2, W = w, H = h, R = 11 * sc, Corner = 2.3f, Alpha = A, ShadowA = .24f, ShadowS = 18, Rot = rot, Strip = Strip * sc, Outline = hot ? 2.5f : 0, Fill = White(1), Tint = strip, Tex = tex ?? Blank });
            NextLayer();
            var dc = Gpu.Dc; var old = dc.Transform; dc.Transform = Matrix3x2.CreateTranslation(-c.W / 2, -c.Ht / 2) * Matrix3x2.CreateScale(sc) * Matrix3x2.CreateRotation(rot) * Matrix3x2.CreateTranslation(cx, cy) * old;
            bool over = hot && Hot[0] is 'c' or 'm'; Dot(13, 12, 5, Rgb(0xFF5F57)); Dot(28, 12, 5, Rgb(0xFEBC2E));
            if (Hot == "c#" + k) Sym("\uE8BB", 13, 12, 6, Black(.7f)); if (Hot == "m#" + k) Sym("\uE738", 28, 12, 6, Black(.7f));
            var tc = light ? Black(.8f) : White(.9f); float tw = Math.Min(Measure(c.Title, 11.5f, 600), c.W - 84); Text(c.Title, (c.W - tw) / 2, 0, tw + 2, Strip, 11.5f, tc, 600);
            if (tex == null) { var ic = Icons.Get(shown?.IconKey, "Default"); if (ic != null) Image(ic, c.W / 2 - 26, Strip + (c.Ht - Strip) / 2 - 26, 52, 52); }
            dc.Transform = old; NextLayer(); var hh = c.H;
            Area("w#" + k, x - 4, floor - c.Ht - 8, c.W + 8, c.Ht + 16, () => { Hide(); N.Focus(hh); });
            Area("c#" + k, x + 4, floor - c.Ht, 17, 24, () => N.PostMessage(hh, 0x10, 0, 0)); Area("m#" + k, x + 21, floor - c.Ht, 17, 24, () => { N.ShowWindowAsync(hh, 6); Hide(); });
            x += c.W + G; k++;
        }
        A = 1;
    }
    static ID3D11ShaderResourceView blank;
    static ID3D11ShaderResourceView Blank { get { if (blank == null) { using var t = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, 1, 1, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)); using var rt = Gpu.Dev.CreateRenderTargetView(t); Gpu.Ctx.ClearRenderTargetView(rt, new Color4(.11f, .11f, .12f, 1)); blank = Gpu.Dev.CreateShaderResourceView(t); } return blank; } }
}

/// <summary>Live capture of one window, using the same Windows feature as screen sharing.</summary>
public class WinCapture : IDisposable
{
    [DllImport("d3d11")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr dev);
    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAccess { IntPtr GetInterface(ref Guid iid); }
    static IDirect3DDevice dev; static readonly Dictionary<IntPtr, ID3D11Texture2D> old = new();
    ID3D11Texture2D tex; public ID3D11ShaderResourceView Srv; int w, h; Direct3D11CaptureFramePool pool; GraphicsCaptureSession ses; Action changed; volatile bool dead; long last;

    public static WinCapture For(IntPtr hwnd, Action changed)
    {
        if (N.IsIconic(hwnd)) return null; // minimised windows have no picture to show
        try
        {
            if (dev == null) { if (CreateDirect3D11DeviceFromDXGIDevice(Gpu.Dxgi.NativePointer, out var p) != 0) return null; dev = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(p); Marshal.Release(p); }
            var item = GraphicsCaptureItem.TryCreateFromWindowId(new Windows.UI.WindowId { Value = (ulong)hwnd }); if (item == null) return null;
            var c = new WinCapture { changed = changed }; c.pool = Direct3D11CaptureFramePool.CreateFreeThreaded(dev, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, item.Size);
            c.pool.FrameArrived += (s, _) => c.Frame(s); c.ses = c.pool.CreateCaptureSession(item); c.ses.IsCursorCaptureEnabled = false; try { c.ses.IsBorderRequired = false; } catch { }
            c.ses.StartCapture(); return c;
        }
        catch (Exception e) { Log.Write("preview: " + e.Message); return null; }
    }
    void Frame(Direct3D11CaptureFramePool s)
    {
        using var f = s.TryGetNextFrame(); if (f == null || dead) return; long now = Clock.Now; if (Srv != null && now - last < 45) return; last = now;
        try
        {
            var iid = typeof(ID3D11Texture2D).GUID; var ptr = WinRT.CastExtensions.As<IAccess>(f.Surface).GetInterface(ref iid); using var src = new ID3D11Texture2D(ptr);
            lock (Gpu.Lock)
            {
                if (dead) return; var d = src.Description;
                if (tex == null || w != d.Width || h != d.Height)
                {
                    Srv?.Dispose(); tex?.Dispose(); w = (int)d.Width; h = (int)d.Height;
                    tex = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, d.Width, d.Height, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.GenerateMips)); Srv = Gpu.Dev.CreateShaderResourceView(tex);
                }
                Gpu.Ctx.CopySubresourceRegion(tex, 0, 0, 0, 0, src, 0); Gpu.Ctx.GenerateMips(Srv);
            }
            Ui.Post(changed);
        }
        catch (Exception e) { Log.Write("preview frame: " + e.Message); dead = true; }
    }
    public void Dispose() { dead = true; try { ses?.Dispose(); pool?.Dispose(); } catch { } lock (Gpu.Lock) { Srv?.Dispose(); tex?.Dispose(); Srv = null; tex = null; } }
}
