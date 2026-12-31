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
    readonly Spring hover = new(0, 340, 32), slide = new(0, 210, 27), tip = new(0, 420, 36), follow = new(0, 2600, 102), tipAt = new(0, 620, 50), tipW = new(0, 620, 50), pick = new(0, 480, 38); float pickX, pickY;
    AppItem hot, dragItem, into; long over; readonly Spring big = new(Config.I.DockSize, 190, 24), ring = new(0, 420, 30); float dragX, dragY; bool want = true; long hotSince, leaveAt; string tipText = ""; float tipX;
    public RECT Bounds;    // where the dock sits, in screen pixels
    float B = Config.I.DockSize; float Gap => B * Config.I.DockSpacing switch { "Compact" => .105f, "Spacious" => .355f, _ => .21f }; float SepW => Gap * 1.6f; float PadX => B * .27f; float Top => B * .24f; float Bot => B * .36f;
    float DockH => B + Top + Bot;
    /// <summary>How big the icons are here. Smaller than the setting when a dock on the side would be too tall for the screen.</summary>
    public float Size => B;

    // ---------- which edge ----------
    // Everything below is worked out as if the dock were at the bottom: x runs along the edge and y runs down to it. These turn that round for the sides.

    /// <summary>0 bottom, 1 left, 2 right.</summary>
    public int Side { get; private set; }
    static int Wanted => Film.On && !Film.Benching ? 0 : Config.I.DockSide switch { "Left" => 1, "Right" => 2, _ => 0 };
    static RECT Spot(Display d, int side) { int deep = (int)((side == 0 ? Room + 130 : 430) * d.Scale); return side switch { 1 => new RECT(d.Mon.L, d.Mon.T, d.Mon.L + deep, d.Mon.B), 2 => new RECT(d.Mon.R - deep, d.Mon.T, d.Mon.R, d.Mon.B), _ => new RECT(d.Mon.L, d.Mon.B - deep, d.Mon.R, d.Mon.B) }; }
    float Long => (Side == 0 ? W : H) / S; float Deep => (Side == 0 ? H : W) / S;
    (float x, float y, float w, float h) Turn(float x, float y, float w, float h) => Side switch { 1 => (Deep - y - h, x, h, w), 2 => (y, x, h, w), _ => (x, y, w, h) };
    /// <summary>The other way round: where a point in the window would be if the dock were at the bottom.</summary>
    (float x, float y) Flat(float x, float y) => Side switch { 1 => (y, Deep - x), 2 => (y, x), _ => (x, y) };
    RECT Px(float l, float t, float r, float b) { var q = Turn(l, t, r - l, b - t); int I(float v) => (int)(v * S + .02f); return new RECT(I(q.x), I(q.y), I(q.x + q.w), I(q.y + q.h)); }
    void Box(float x, float y, float w, float h, float r, Color4 c) { var q = Turn(x, y, w, h); Fill(q.x, q.y, q.w, q.h, r, c); }

    /// <summary>Moves to the edge picked in Settings, sliding in from it.</summary>
    public void Settle()
    {
        if (Side == Wanted) return; App.Preview.HideNow(); App.Popup.HideNow(); Side = Wanted; var r = Spot(D, Side); placed.Clear(); hot = dragItem = null; on = false; hover.Snap(0); tip.Snap(0); slide.Snap(1); Bounds = r; Place(r.L, r.T, r.W, r.H); if (want) slide.To = 0;
    }
    /// <summary>How much of this side of the screen a dock is using right now, in pixels.</summary>
    public static int Taken(Display d, int side) => App.Docks.Find(k => k.D == d && k.Side == side && k.Visible && k.want) is { } o ? o.Bounds.W : 0;

    public Dock(Display d) : base("Flipside Dock", Spot(d, Wanted).L, Spot(d, Wanted).T, Spot(d, Wanted).W, Spot(d, Wanted).H, false, d)
    {
        Side = Wanted;
        Apps.Changed += () => Dirty = true;
        Ui.Every(160, Watch);
    }

    bool on; // the mouse is on the dock itself, not just in the empty space around it
    public string State => $"inside {Inside} on {on} grown {hover.V:0.00} label {tip.V:0.00}";
    void Watch()
    {
        if (!Visible) return; bool over = on && Inside || App.Preview.Visible && App.Preview.From == this || App.Popup.Visible && App.Popup.Owner == this || App.Folder is { Visible: true } && App.Folder.From == this || dragItem != null;
        bool show = App.Welcoming == 2 && D.Main || Config.I.DockHide switch { "Never" => true, "Always" => over, _ => over || !Apps.Covered(Bounds) };
        if (show) { leaveAt = 0; want = true; } else if (want) { if (leaveAt == 0) leaveAt = Clock.Now + 350; else if (Clock.Now > leaveAt) want = false; }
        if ((slide.To < .5f) != want) { slide.To = want ? 0 : 1; Dirty = true; }
        if (hot != null && on && Inside && Config.I.Previews && hot.Wins.Count > 0 && !dragging && App.Folder is not { Visible: true } && Clock.Now - hotSince > 420 && (App.Preview.Item != hot || App.Preview.From != this) && !App.Popup.Visible) App.Preview.Open(hot, CenterOf(hot), this);
    }
    readonly Dictionary<AppItem, (float x, float s)> placed = new();
    /// <summary>The middle of an app's icon along the edge: across the screen for a dock at the bottom, down it for one on the side.</summary>
    public int CenterOf(AppItem i) => placed.TryGetValue(i, out var p) ? (Side == 0 ? X : Y) + (int)((p.x + p.s / 2) * S) : Side == 0 ? X + W / 2 : Y + H / 2;

    // coming and going, it slides over the edge it sits on
    public override void Show() { if (!Visible && Moves) { if (!Closing) slide.Snap(1); slide.To = want ? 0 : 1; } base.Show(); }
    protected override bool ClosesSoftly => Moves && slide.V < .97f; protected override bool Closed => slide.V > .97f; protected override void BeginClose() => slide.To = 1;

    /// <summary>Slid out of view, there is no glass to keep up to date.</summary>
    public override bool UsesBackdrop => slide.V < .98f || slide.Moving;
    static bool HasTile(AppItem i) => i.Kind is not (Kind.Trash or Kind.Downloads);
    static bool Shy => Styles.Shy(Config.I.IconStyle);

    /// <summary>Drawing a dock takes a while. When the docks of two screens move at once, or a window is pouring into one, they take turns, so everything keeps up with the screen. The one under the mouse always goes first.</summary>
    public bool Turn_(int moving) { int n = App.Docks.Count; if (n < 2 || Inside || moving < 2 && !WinAnim.Busy || Missed > .03f) return true; return App.Frame % n == App.Docks.IndexOf(this); }
    public float Missed; public static float Owed; // time that went by without this dock being drawn, and without the icons, which the docks share, being moved along

    protected override void Draw(float dt)
    {
        dt = Math.Min(dt + Missed, .05f); Missed = 0; float w = Long, h = Deep; var (mu, mv) = Mx < 0 && My < 0 ? (-1f, -1f) : Flat(Mx, My); big.To = Config.I.DockSize; Ease(big, dt); B = big.V; Ease(ring, dt); float idt = Film.On ? stepped == App.Frame ? 0 : dt : Owed; Owed = 0; stepped = App.Frame; // the icons are shared, so only one dock moves them along each frame
        Ease(slide, dt); Ease(hover, dt); Ease(tip, dt);
        float baseY = h - 10 - DockH + slide.V * (DockH + 24);   // top of the dock
        Apps.Items.RemoveAll(i => i.Kind == Kind.App && i.Gone && i.Appear.V < .01f && !i.Appear.Moving);
        // Three sections at most: pinned apps, apps that are only open, then the Downloads and Recycle Bin shortcuts.
        var pinned = Apps.Items.Where(i => (i == Apps.Files && Config.I.ShowFiles) || i == Apps.Launcher || (i.Kind is Kind.App or Kind.Folder && i.Pinned)).ToList();
        var running = Apps.Items.Where(i => i.Kind == Kind.App && !i.Pinned).ToList();
        var shortcuts = new List<AppItem>(); string right = Config.I.DockRight ?? "Recycle Bin";
        if (right is "Downloads" or "Downloads & Recycle Bin") shortcuts.Add(Apps.Downloads);
        if (right is "Recycle Bin" or "Recycle & Downloads" or "Downloads & Recycle Bin") shortcuts.Add(Apps.Trash);
        var sections = new List<List<AppItem>>();
        if (Config.I.DockDividers) { if (pinned.Count > 0) sections.Add(pinned); if (running.Count > 0) sections.Add(running); }
        else { var apps = pinned.Concat(running).ToList(); if (apps.Count > 0) sections.Add(apps); }
        if (shortcuts.Count > 0) sections.Add(shortcuts);
        var list = sections.SelectMany(s => s).ToList(); int n = list.Count;
        foreach (var i in list) { if (i.Loose && !i.Gone) { i.Loose = false; i.Shift.To = i.Drop.To = 0; } Ease(i.Appear, idt); Ease(i.Shift, idt); Ease(i.Drop, idt); }

        // on the side it sits below the top bar, and shrinks if there are more icons than fit
        float from = Side != 0 && Config.I.MenuBar && Config.I.MenuBarHide == "Never" ? MenuBar.BarH : 0;
        if (Side != 0) { float len = 0; foreach (var i in list) len += i.Appear * (i.Kind is Kind.Trash or Kind.Downloads ? 1 : 1.21f); len = B * (len + .336f + .54f + 2.5f * Config.I.Magnify) + 20; if (len > w - from) B *= Math.Max(.3f, (w - from - 20) / (len - 20)); }

        // resting layout, then grow icons near the mouse
        float sepW = SepW; var rest = new float[n]; var gapAfter = new float[n]; var divider = new bool[n]; var size = new float[n]; float total = 0; int pos = 0;
        for (int s = 0; s < sections.Count; s++)
        {
            if (s > 0) total += sepW;
            for (int j = 0; j < sections[s].Count; j++, pos++)
            {
                divider[pos] = s > 0 && j == 0; rest[pos] = total; gapAfter[pos] = j < sections[s].Count - 1 ? Gap : 0f;
                total += (B + gapAfter[pos]) * list[pos].Appear;
            }
        }
        float left0 = from + (w - from - total) / 2, mx = mu < 0 && hover.V > .01f ? lastMx : mu; if (mu >= 0) lastMx = mu;
        // the mouse arrives in whole pixels and uneven steps, so the icons follow a smoothed copy of it, about a fortieth of a second behind
        follow.To = mx; if (hover.V < .02f) follow.Snap(mx); else { Ease(follow, dt); if (hover.V > .01f) mx = follow.V; }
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
            float r0 = left0 + rest[k], cell = (B + gapAfter[k]) * list[k].Appear;
            if (!found) { if (mx < r0) found = true; else if (mx < r0 + cell || k == n - 1) { before += (size[k] - B) * Math.Clamp((mx - r0) / Math.Max(1, cell), 0, 1); /* across the gap too: stopping in the gaps made the dock stutter at every icon */ found = true; } else before += size[k] - B; }
            grown += (size[k] - B) * list[k].Appear;
        }
        if (trace != null) trace.Add($"{System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0.000},{mu:0.00},{left0 + rest[n / 2] - before:0.000},{size[n / 2]:0.000},{hover.V:0.000}");
        float left = left0 - (hover.V > .001f ? before : 0);
        float dockW = total + grown + PadX * 2, dockX = left - PadX;

        var me = Px(left0 - PadX, h - 10 - DockH, left0 + total + PadX, h); Bounds = new RECT(X + me.L, Y + me.T, X + me.R, Y + me.B);
        var gb = Turn(dockX, baseY, dockW, DockH); bool wide = Config.I.DockWide; if (wide) { float a0 = from > 0 ? from : -40; gb = Turn(a0, baseY, w + 40 - a0, DockH + 50); } var gl = MakeGlass(gb.x, gb.y, gb.w, gb.h, wide ? 0 : DockH * .315f); gl.Corner = 2.3f; if (wide) { gl.Bend *= .4f; gl.Bevel = Math.Min(gl.Bevel, 12); } Add(gl, "dock");
        NextLayer(); if (wide) Bounds = Side == 0 ? new RECT(X, Bounds.T, X + W, Bounds.B) : new RECT(Bounds.L, Y + (int)(from * S), Bounds.R, Y + H);

        // icons
        on = Inside && mu > Math.Min(dockX, left0 - PadX) - 8 && mu < Math.Max(dockX + dockW, left0 + total + PadX) + 8 && mv > h - 10 - DockH + Top - B * Config.I.Magnify * hover.V - 6;
        placed.Clear(); float cur = left; float floor = baseY + Top + B; AppItem newHot = null;
        bool plain = Styles.Style("dock") == "Glass" && Styles.Of("dock").Colour < 0, darkDots = plain ? D.Brightness(Bounds.L, Bounds.T, Bounds.W, Bounds.H) > .66f : DarkInk("dock", Bounds.L, Bounds.T, Bounds.W, Bounds.H); var dotC = darkDots ? Black(.85f) : White(.95f); if (!wide) Edge("dock", dotC); var lineC = plain || !darkDots ? White(.34f) : Black(.24f); var markC = Config.I.MarkColour >= 0 ? Rgb(Config.I.MarkColour) : dotC; string mark = Config.I.Mark;
        for (int k = 0; k < n; k++)
        {
            var it = list[k]; float s = size[k] * it.Appear;
            if (divider[k]) { cur += sepW; var ln = Turn(cur - sepW * .5f, baseY + DockH * .16f, 0, DockH * .68f); Line(ln.x, ln.y, ln.x + ln.w, ln.y + ln.h, lineC, 1); }
            float x = cur + it.Shift.V, y = floor - s + it.Drop.V; if (it.Loose) { x += (size[k] - s) / 2; y -= (size[k] - s) / 2; }
            if (it.BounceT >= 0)
            {
                const float Hop = .62f, Last = .36f; Animating = true; float was = it.BounceT; it.BounceT += idt;
                if (!it.Settling && (int)(it.BounceT / Hop) > (int)(was / Hop) && (it.Land || it.BounceT > 6)) { it.Settling = true; it.Land = false; it.BounceT %= Hop; } // back on the ground: one small hop to finish
                float p = it.Settling ? Math.Min(1, it.BounceT / Last) : it.BounceT % Hop / Hop; y -= B * (it.Settling ? .15f : .55f) * 4 * p * (1 - p); if (it.Settling && p >= 1) { it.Settling = false; it.BounceT = -1; }
            }
            cur += s + gapAfter[k] * it.Appear; placed[it] = (x, s);
            if (it == dragItem) { Ease(pick, dt); x = dragX - s / 2 + pickX * pick.V; y = Math.Min(y, dragY - s / 2 + pickY * pick.V); }
            var dim = it.Loose || it == dragItem && dragY < baseY - 60 ? .5f : 1f;
            A = Math.Clamp(it.Appear * 1.4f - .4f, 0, 1) * dim; var ib = Turn(x, y, s, s); if (it == into && ring.V > .01f) { float e = s * (.05f + .09f * ring.V); Cover(ib.x - e, ib.y - e, s + e * 2, White(.34f * ring.V)); }
            if (mark == "Frame" && Config.I.RunningDots && it.Wins.Count > 0 && s > 8) { float e = s * .055f; Around(ib.x - e, ib.y - e, s + e * 2, new Color4(markC.R, markC.G, markC.B, markC.A * (.50f + .50f * Math.Clamp(it.Mark.V, 0, 1))), 1.4f + .8f * Math.Clamp(it.Mark.V, 0, 1)); }
            it.Glow.To = it == hot && on || App.Docks.Any(k => k != this && k.hot == it && k.on) ? 1 : 0; Ease(it.Glow, idt); bool down = false; foreach (var o in App.Docks) down |= o.Pressed != null && o.dragItem == null && o.Pressed == "i" + it.Key; it.Press.To = down ? 1 : 0; Ease(it.Press, idt); float pr = Math.Clamp(it.Press.V, 0, 1), inn = s * .045f * pr; DrawIcon(it, ib.x + inn, ib.y + inn, s - inn * 2, it.Glow.V); if (HasTile(it) && pr > .01f) Cover(ib.x + inn, ib.y + inn, s - inn * 2, Black(.28f * pr)); A = 1;
            it.Mark.To = it.Wins.Contains(Apps.Active) ? 1 : 0; Ease(it.Mark, idt); // the app you're using gets a longer mark
            if (Config.I.RunningDots && it.Wins.Count > 0 && mark != "Frame") { float mv1 = Math.Clamp(it.Mark.V, 0, 1.1f), my = baseY + DockH - Bot * .42f; if (mark == "Lines") { float h1 = B * .060f, l1 = B * (.17f + .13f * mv1); Box(x + s / 2 - l1, my - h1 / 2, l1 * 2, h1, h1 / 2, markC); } else if (mark == "Glow") { for (int q = 16; q >= 1; q--) { float gw = B * (.08f + .027f * q) * (.75f + .35f * mv1), gh = B * (.026f + .0098f * q); Box(x + s / 2 - gw, my - gh, gw * 2, gh * 2, gh, new Color4(markC.R, markC.G, markC.B, (.050f + .030f * mv1) * (1 - q / 20f))); } float gc = B * (.07f + .07f * mv1), g2 = B * .028f; Box(x + s / 2 - gc, my - g2, gc * 2, g2 * 2, g2, markC); } else { float dr = B * .046f, half = dr * (1 + 2.1f * Math.Clamp(it.Mark.V, 0, 1.1f)); Box(x + s / 2 - half, baseY + DockH - Bot * .42f - dr, half * 2, dr * 2, dr, markC); } }
            var target = it; var ab = Turn(x - Gap / 2, baseY - 4, s + Gap, DockH + 14); var ar = Area("i" + it.Key, ab.x, ab.y, ab.w, ab.h, () => { App.Preview.Hide(); if (target.Kind == Kind.Folder) App.Folder.Toggle(target, this); else Apps.Click(target); });
            ar.Right = () => Menu(target); ar.Drag = (a, b) => { var f = Flat(a, b); Dragging(target, f.x, f.y); }; ar.Drop = Dropped;
            if (on && mu >= x - Gap / 2 && mu < x + s + Gap / 2 && mv >= y - 6) newHot = it;
        }
        if (newHot != hot) { hot = newHot; hotSince = Clock.Now; if (hot != null && App.Preview.Visible) { { var next = hot; int at = CenterOf(hot); Ui.Post(() => { if (next.Wins.Count > 0 && Config.I.Previews) App.Preview.Open(next, at, this); else App.Preview.HideSoon(); }); } } }
        hover.To = on && slide.V < .5f && !App.Popup.Visible ? 1 : 0; if (hover.Moving) Animating = true;

        // label
        bool showTip = hot != null && on && App.Folder is not { Visible: true } && !(App.Preview.Visible && App.Preview.Item == hot) && !App.Popup.Visible && dragItem == null;
        tip.To = showTip ? 1 : 0; if (tip.Moving) Animating = true;
        if (showTip) { tipText = hot.Name; tipX = placed[hot].x + placed[hot].s / 2; }
        tipAt.To = tipX; if (tip.V > .02f)
        {
            tipW.To = Measure(tipText, 13, 500) + 26; if (tip.V < .12f && tip.To > 0) { tipAt.Snap(tipX); tipW.Snap(tipW.To); } else { Ease(tipAt, dt); Ease(tipW, dt); } // the label glides from one icon to the next
            float tw = tipW.V, th = 30, near = baseY + Top + B - B * (1 + Config.I.Magnify) - 12 + (1 - tip.V) * 5, tx, ty; // near: the end of the label by the icon
            if (Side == 0) { ty = near - th; tx = Math.Clamp(tipAt.V - tw / 2, 6, w - tw - 6); } else { tw = Math.Min(tw, near - 12); ty = tipAt.V - th / 2; tx = Side == 1 ? h - near : near - tw; }
            var g = MakeGlass(tx, ty, tw, th, 15, .5f); g.Alpha = Math.Clamp(tip.V, 0, 1); if (Side == 0) { g.TailS = 8; g.TailX = tipAt.V - tx - tw / 2; } g.Blur = 9; g.Tint = Theme.Light ? new Color4(1, 1, 1, .72f) : new Color4(.10f, .12f, .15f, .62f); g.Rim = .55f; g.ShadowS = 10; Add(g);
            NextLayer(); A = Math.Clamp(tip.V, 0, 1); Text(tipText, tx, ty - 1, tw, th, 13, Fg, 500, 1); A = 1;
        }

        // only the dock itself catches the mouse; everything above it passes through
        if (slide.V > .98f && !slide.Moving) Region(Side == 0 ? new RECT(Bounds.L - X, H - 2, Bounds.R - X, H) : new RECT(Side == 1 ? 0 : W - 2, Bounds.T - Y, Side == 1 ? 2 : W, Bounds.B - Y));
        else if (hover.V > .01f || tip.V > .02f || dragItem != null) { float room = B * Config.I.Magnify * 3.2f + 60; Region(Px(wide ? from : Math.Max(from, left0 - PadX - room), Side != 0 ? 0 : h - 10 - DockH - (dragItem != null ? 160 : B * Config.I.Magnify + 70), wide ? w : left0 + total + PadX + room, h)); } // the same box the whole time: changing it in every frame is slow
        else Region(Px(wide ? from : dockX - 22, wide ? baseY - 8 : Math.Min(baseY - 14, floor - B * 1.7f), wide ? w : dockX + dockW + 22, h));
    }
    float lastMx; static long stepped = -1; List<string> trace;
    /// <summary>For testing: slides a pretend mouse along the dock at a steady speed and writes down where an icon was in every frame.</summary>
    public void Sweep(string file)
    {
        float y = Deep - 45, a = (Side == 0 ? Bounds.L - X : Bounds.T - Y) / S + 20, b = (Side == 0 ? Bounds.R - X : Bounds.B - Y) / S - 20; void Poke(float u, float v, int press) { var q = Turn(u, v, 0, 0); this.Poke(q.x, q.y, press); } new Thread(() =>
        {
            for (int k = 0; k < 90; k++) { Ui.Post(() => Poke(a, y, 0)); Thread.Sleep(10); }
            Ui.Post(() => { trace = new(); Surface.Times.Clear(); }); long t0 = Clock.Now; while (Clock.Now - t0 < 1600) { float x = a + (b - a) * (Clock.Now - t0) / 1600f; Ui.Post(() => Poke(x, y, 0)); Thread.Sleep(4); }
            Ui.Post(() => { File.WriteAllLines(file, trace); trace = null; Log.Write("sweep " + string.Join(", ", Surface.Times.Select(k => $"{k.Key} x{k.Value.n} {k.Value.t:0} ms"))); Leave(); });
        }) { IsBackground = true }.Start();
    }

    /// <summary>Draws one icon with its tile. Also used by search results.</summary>
    void DrawIcon(AppItem it, float x, float y, float s, float glow = 0) => Icon(this, it, x, y, s, glow);
    /// <summary>One icon on any panel. "glow" is how far a dotted one has turned into its full colours.</summary>
    public void Icon(Surface on, AppItem it, float x, float y, float s, float glow)
    {
        if (s < 1) return; // still growing out of nothing
        if (!Shy) { One(on, it, x, y, s, null); return; } float a = on.Alpha_; if (it.Kind == Kind.App) Icons.Get(it.IconKey, "Default"); // ready for when the mouse gets there
        if (glow < .99f) { on.Alpha_ = a * (1 - glow); One(on, it, x, y, s, null); } if (glow > .01f) { on.Alpha_ = a * glow; Art.Force = "Default"; try { One(on, it, x, y, s, "Default"); } finally { Art.Force = null; } } on.Alpha_ = a;
    }
    static void One(Surface on, AppItem it, float x, float y, float s, string style)
    {
        Art.Dye = it.Kind switch { Kind.Files => 0xF2B632, Kind.Launcher => Config.I.LauncherColour, Kind.Downloads => Config.I.LauncherColour, _ => 0x8A93A3 }; if (HasTile(it)) Tile(on, x, y, s, it.Kind != Kind.App); if (it.Kind is Kind.Files or Kind.Folder && Config.I.IconShape is ("Hexagons" or "Flowers")) { float k = Config.I.IconShape == "Hexagons" ? .80f : .84f; x += s * (1 - k) / 2; y += s * (1 - k) / 2; s *= k; }
        switch (it.Kind)
        {
            case Kind.Files: Art.Folder(on, x, y, s); break;
            case Kind.Launcher: Art.Launcher(on, x, y, s); break;
            case Kind.Trash: Art.Bin(on, x, y, s, Apps.TrashFull); break;
            case Kind.Downloads: Art.Downloads(on, x, y, s); break;
            case Kind.Folder: float q = s * .355f, e = s * .115f, step = s - e * 2 - q; int n = Math.Min(4, it.Inside.Count); for (int k = 0; k < n; k++) { var m = Icons.Get(it.Inside[k].IconKey, style ?? (Config.I.IconStyle == "Dotted" ? "Transparent" : null)); float mx = x + e + k % 2 * step, my = y + e + k / 2 * step; if (n <= 2) my = y + (s - q) / 2; if (m != null) on.ImagePublic(m, mx, my, q, q); else on.FillPublic(mx, my, q, q, q * .3f, new Color4(1, 1, 1, .2f)); } break;
            default: var b = Icons.Get(it.IconKey, style); if (b != null) on.ImagePublic(b, x, y, s, s); else on.FillPublic(x + s * .3f, y + s * .3f, s * .4f, s * .4f, s * .1f, White(.12f)); break;
        }
    }
    /// <summary>Something over a whole icon tile, whatever outline the tiles have.</summary>
    void Cover(float x, float y, float s, Color4 c) { var q = Config.I.IconShape; if (Shapes.Odd(q)) ShapeFill(q, x, y, s, c); else Fill(x, y, s, s, q == "Circles" ? s / 2 : s * .30f, c); }
    void Around(float x, float y, float s, Color4 c, float t) { var q = Config.I.IconShape; if (Shapes.Odd(q)) ShapeStroke(q, x, y, s, c, t); else Stroke(x, y, s, s, q == "Circles" ? s / 2 : s * .31f, c, t); }
    public static void Tile(Surface on, float x, float y, float s, bool own) => Art.Tile(on, x, y, s, own);

    void Dragging(AppItem it, float x, float y)
    {
        if (it.Kind is not (Kind.App or Kind.Folder)) return; if (dragItem == null) { dragItem = it; pickX = pickY = 0; pick.Snap(1); pick.To = 0; if (placed.TryGetValue(it, out var at)) { pickX = at.x + at.s / 2 - x; pickY = Ground - at.s / 2 - y; } App.Preview.Hide(); App.Folder?.Hide(); }
        dragX = x; dragY = y; Dirty = true;
        int me = Apps.Items.IndexOf(it); if (me < 0) return;
        // resting on the middle of another app offers to put the two in a folder, moving on past it makes room instead
        AppItem under = null; if (it.Kind == Kind.App && y > Deep - 10 - DockH - 20) foreach (var (o, p) in placed) if (o != it && o.Kind is Kind.App or Kind.Folder && o != it && x > p.x + p.s * .16f && x < p.x + p.s * .84f) under = o;
        if (under != into) { into = under; over = Clock.Now; ring.To = 0; if (into != null) { var was = into; Ui.After(330, () => { if (into == was && dragItem != null && Clock.Now - over >= 320) { ring.To = 1; Dirty = true; } }); } }
        if (into != null && ring.To > 0) return;
        for (int k = 2; k < Apps.Items.Count; k++)
        {
            var o = Apps.Items[k]; if (o == it || o.Pinned != it.Pinned || !placed.TryGetValue(o, out var p)) continue; float mid = p.x + p.s / 2 - o.Shift.V;
            float far = p.s * .30f; if (k < me && x < mid - far || k > me && x > mid + far) { Apps.Items.RemoveAt(me); Apps.Items.Insert(k, it); o.Shift.V += (k < me ? -1 : 1) * (B + Gap); o.Shift.To = 0; break; }
        }
    }
    float Ground => Deep - 10 - DockH + Top + B; // where the icons stand
    void Dropped()
    {
        var it = dragItem; var to = ring.To > 0 ? into : null; dragItem = into = null; ring.Snap(0); Dirty = true; if (it == null) return; if (to != null) { Apps.PutIn(it, to); return; } if (placed.TryGetValue(it, out var home)) { it.Shift.Snap(dragX - home.s / 2 - home.x); it.Shift.To = 0; it.Drop.Snap(Math.Min(0, dragY + home.s / 2 - Ground)); it.Drop.To = 0; } /* it glides into its place */ if (it.Kind == Kind.Folder) { Apps.SavePins(); return; }
        if (dragY < Deep - 10 - DockH - 60) { it.Pinned = false; if (it.Wins.Count == 0) { it.Gone = it.Loose = true; it.Appear.To = 0; it.Shift.To = it.Shift.V; it.Drop.To = it.Drop.V; } } else it.Pinned = true;
        Apps.SavePins();
    }

    void Menu(AppItem it)
    {
        Tips.Did("dockmenu");
        App.Preview.Hide(); var m = new List<MenuItem>();
        if (it.Kind == Kind.Trash) { m.Add(new("Open", () => Apps.Click(it))); m.Add(new("Empty Recycle Bin…", Actions.EmptyTrash) { Off = !Apps.TrashFull }); m.Add(MenuItem.Line); m.Add(new("Hide from Dock", () => { var r = Config.I.DockRight; Config.I.DockRight = r == "Downloads & Recycle Bin" ? "Downloads" : "None"; Config.Changed(); })); }
        else if (it.Kind == Kind.Downloads) { m.Add(new("Open Downloads", () => Apps.Click(it))); m.Add(new("Show in File Explorer", () => N.Open("explorer.exe", "shell:Downloads"))); m.Add(MenuItem.Line); m.Add(new("Hide from Dock", () => { var r = Config.I.DockRight; Config.I.DockRight = r == "Downloads & Recycle Bin" ? "Recycle Bin" : "None"; Config.Changed(); })); }
        else if (it.Kind == Kind.Launcher) { m.Add(new("Open", () => Apps.Click(it))); m.Add(new("Change Apps Icon…", () => App.OpenSettings("Desktop & Dock"))); }
        else if (it.Kind == Kind.Folder) { m.Add(new("Open", () => App.Folder.Open(it, this))); m.Add(new("Rename…", () => FolderView.Rename(it))); m.Add(MenuItem.Line); m.Add(new("Take it apart", () => Apps.TakeApart(it))); m.Add(new("Remove from Dock", () => Apps.Drop(it))); }
        else
        {
            foreach (var h in it.Wins.Take(12)) { var hh = h; m.Add(new(N.Text(h), () => N.Focus(hh)) { Check = h == Apps.Active, Icon = N.IsIconic(h) ? "\uE921" : null }); }
            if (it.Wins.Count > 0) m.Add(MenuItem.Line);
            m.Add(new(it.Wins.Count > 0 ? "New Window" : "Open", () => Apps.Start(it)));
            if (Tools.Recent(Tools.Of(it), 5) is { Count: > 0 } newest) { m.Add(MenuItem.Line); m.AddRange(newest); m.Add(MenuItem.Line); }
            if (it.Kind == Kind.App)
            {
                m.Add(new(it.Pinned ? "Remove from Dock" : "Keep in Dock", () => { it.Pinned = !it.Pinned; if (!it.Pinned && it.Wins.Count == 0) { it.Gone = true; it.Appear.To = 0; } Apps.SavePins(); Dirty = true; }));
                m.Add(new("Put in a folder…", () => { N.GetCursorPos(out var q); Ui.After(60, () => { var l = Apps.Items.Where(f => f.Kind == Kind.Folder).Select(f => new MenuItem(f.Name, () => Apps.PutIn(it, f))).ToList(); if (l.Count > 0) l.Add(MenuItem.Line); l.Add(new("New folder", () => { if (Apps.PutIn(it, null) is { } made) FolderView.Rename(made); })); App.Popup.Open(this, l, q.X, q.Y, Side == 0); }); }));
                if (it.Exe != null) m.Add(new("Show in File Explorer", () => N.Open("explorer.exe", $"/select,\"{it.Exe}\"")));
            }
            if (it.Wins.Count > 0) { m.Add(MenuItem.Line); m.Add(new(it.Wins.Count > 1 ? $"Close {it.Wins.Count} Windows" : "Quit", () => { foreach (var h in it.Wins.ToArray()) N.PostMessage(h, 0x10, 0, 0); })); }
        }
        m.Add(MenuItem.Line); m.Add(new("Dock Settings…", () => App.OpenSettings("Desktop & Dock")));
        int c = CenterOf(it), gap = (int)(8 * S); if (Side == 0) App.Popup.Open(this, m, c, Bounds.T - gap, true); else App.Popup.Open(this, m, Side == 1 ? Bounds.R + gap : Bounds.L - gap, c, true, null, Side);
    }
}

/// <summary>Flipside's own artwork, drawn as shapes so it stays sharp at any size.</summary>
public static class Art
{
    static readonly Dictionary<string, ID2D1PathGeometry> geo = new();
    /// <summary>Draws in this style for a moment, whatever the settings say.</summary>
    public static string Force; static string Style => Force ?? Config.I.IconStyle;
    static readonly string[] folder = { "....", "", "", "#####......", "###########", "###########", "###########", "###########", "###########", "###########", "####...####", "####...####" };
    static readonly string[] files = { "####.......", "#####......", "###########", "###########", "###########", "###########", "###########", "###########", "###########" };
    static readonly string[] grid = { "###.###.###", "###.###.###", "###.###.###", "", "###.###.###", "###.###.###", "###.###.###", "", "###.###.###", "###.###.###", "###.###.###" };
    /// <summary>The main colour of whatever is being drawn, for the styles that colour the whole tile.</summary>
    public static int Dye; static Color4 Hue(float m = 1, float a = 1) => new(Math.Min(1, ((Dye >> 16) & 255) / 255f * m), Math.Min(1, ((Dye >> 8) & 255) / 255f * m), Math.Min(1, (Dye & 255) / 255f * m), a);
    static void Squares(Surface on, float x, float y, float s, string[] rows, int wide, Func<int, int, Color4> ink) { float c = s / 16, x0 = x + MathF.Round((16 - wide) / 2f) * c, y0 = y + MathF.Round((16 - rows.Length) / 2f) * c; for (int j = 0; j < rows.Length; j++) for (int i = 0; i < rows[j].Length; i++) if (rows[j][i] == '#') on.FillPublic(x0 + i * c, y0 + j * c, c + .25f, c + .25f, 0, ink(i, j)); }
    static void Dots(Surface on, float x, float y, float s, string[] rows, int wide) { float c = s / 17, x0 = x + (s - wide * c) / 2, y0 = y + (s - rows.Length * c) / 2; for (int j = 0; j < rows.Length; j++) for (int i = 0; i < rows[j].Length; i++) if (rows[j][i] == '#') on.FillPublic(x0 + (i + .06f) * c, y0 + (j + .06f) * c, c * .88f, c * .88f, c * .44f, new Color4(1, 1, 1, .96f)); }
    static Color4 Ink(float v = 1, float a = 1) => Config.I.IconShape == "No tile" && Style is ("Bold" or "Pastel") ? Hue(.55f + .60f * v, a) : Style == "Pastel" ? Hue(.80f - .35f * v, a) : Style == "Mono" ? new Color4(.62f - .50f * v, .62f - .50f * v, .62f - .50f * v, a) : Style == "Neon" ? Hue(.4f + .8f * v, a) : Style == "Tinted" ? new Color4(Math.Min(1, Theme.Accent.R * (.5f + v * .7f)), Math.Min(1, Theme.Accent.G * (.5f + v * .7f)), Math.Min(1, Theme.Accent.B * (.5f + v * .7f)), a) : new Color4(v, v, v, a);
    static bool Colour => Style is "Default" or "Dark" or "Pixel";

    public static void Tile(Surface on, float x, float y, float s, bool own)
    {
        var c = Config.I; float r = c.IconShape == "Circles" ? s / 2 : s * .30f;
        if (c.IconShape == "No tile") return;
        bool odd = Shapes.Odd(c.IconShape); if (odd) { r = s * .4f; } void Fill(Color4 a, Color4 b) { if (odd) on.ShapeTile(c.IconShape, x, y, s, a, b); else on.TileFill(x, y, s, r, a, b); }
        if (Style is "Transparent" or "Dotted" or "Outline") { if (Theme.Light) Fill(new Color4(.44f, .46f, .53f, .50f), new Color4(.30f, .32f, .38f, .52f)); else Fill(new Color4(.56f, .58f, .62f, .46f), new Color4(.27f, .28f, .31f, .50f)); }
        else { if (Style == "Pixel" && !own) return; if (odd) for (int i = 4; i >= 1; i--) { float g = i * s * .014f; on.ShapeFill(c.IconShape, x - g, y - g + s * .035f, s + g * 2, new Color4(0, 0, 0, .055f)); } else on.TileShadow(x, y, s, r); if (own) { if (Style == "Pixel") { float q = s / 16; for (int j = 0; j < 16; j++) { var (a, b) = Icons.PixelRow(c.IconShape, j); if (b >= a) on.FillPublic(x + a * q, y + j * q, (b - a + 1) * q, q + .25f, 0, new Color4(1, 1, 1, 1)); } } else if (Style is "Default" or "Mono") Fill(new Color4(1, 1, 1, 1), new Color4(.88f, .89f, .92f, 1)); else if (Style == "Pastel") { var q = Hue(); Color4 P(float k) => new(1 - (1 - q.R) * k, 1 - (1 - q.G) * k, 1 - (1 - q.B) * k, 1); Fill(P(.30f), P(.37f)); } else if (Style == "Bold") Fill(Hue(1.10f), Hue(.86f)); else if (Style == "Neon") Fill(new Color4(.085f, .085f, .09f, 1), new Color4(.05f, .05f, .055f, 1)); else Fill(new Color4(.21f, .21f, .24f, 1), new Color4(.10f, .10f, .12f, 1)); } }
    }
    public static void Folder(Surface on, float x, float y, float s)
    {
        if (Style == "Dotted") { Dots(on, x, y, s, folder[3..], 11); return; } if (Style == "Pixel") { Squares(on, x, y, s, files, 11, (i, j) => j < 3 ? new(.86f, .57f, .10f, 1) : j > 6 && i is > 2 and < 8 ? new(.16f, .52f, .93f, 1) : new(1, .78f, .28f, 1)); return; }
        if (Style is "Outline" or "Neon") { Lines(on, x, y, s, u => { u(24, 30, 22, 14, 5); u(24, 36, 52, 36, 6); }); return; }
        const float big = 1.24f; x -= s * (big - 1) / 2; y -= s * (big - 1) / 2; float u = s * big / 100; Color4 back = Colour ? new(.93f, .66f, .14f, 1) : Ink(.68f), front = Colour ? new(1, .80f, .30f, 1) : Ink(.98f), lip = Colour ? new(.16f, .52f, .93f, 1) : Ink(.60f);
        on.FillPublic(x + 21 * u, y + 27 * u, 30 * u, 20 * u, 5 * u, back); on.FillPublic(x + 21 * u, y + 32 * u, 58 * u, 38 * u, 6 * u, back);
        on.FillPublic(x + 21 * u, y + 39 * u, 58 * u, 35 * u, 6 * u, front); on.FillPublic(x + 37 * u, y + 61 * u, 26 * u, 13 * u, 4 * u, lip);
    }
    /// <summary>A picture made of rounded boxes, as lines only. In the Neon style they glow.</summary>
    static void Lines(Surface on, float x, float y, float s, Action<Action<float, float, float, float, float>> draw)
    {
        float u = s / 100; bool neon = Style == "Neon"; if (neon) for (int k = 4; k >= 1; k--) draw((a, b, w, h, r) => on.StrokePublic(x + a * u, y + b * u, w * u, h * u, r * u, Hue(1.2f, .13f), s * (.04f + k * .035f))); var c = Hue(1); draw((a, b, w, h, r) => on.StrokePublic(x + a * u, y + b * u, w * u, h * u, r * u, neon ? new(.65f + .35f * c.R, .65f + .35f * c.G, .65f + .35f * c.B, 1) : new(1, 1, 1, .96f), s * .038f));
    }
    public static void Grid(Surface on, float x, float y, float s)
    {
        if (Style == "Dotted") { Dots(on, x, y, s, grid, 11); return; } if (Style is "Outline" or "Neon") { Lines(on, x, y, s, q => { for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++) q(24 + i * 29, 24 + j * 29, 23, 23, 6); }); return; }
        const float big = 1.24f; int[] cols = { 0xFF5F57, 0xFFBD2E, 0x28C840, 0x2F7CF6, 0xA259FF, 0xFF6FB1, 0x34C7F3, 0xFF9F0A, 0x8E8E93 };
        if (Style == "Pixel") { Squares(on, x, y, s, grid, 11, (i, j) => { int k = cols[j / 4 * 3 + i / 4]; return new Color4(((k >> 16) & 255) / 255f, ((k >> 8) & 255) / 255f, (k & 255) / 255f, 1); }); return; } x -= s * (big - 1) / 2; y -= s * (big - 1) / 2; float u = s * big / 100;
        for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++) { int k = cols[j * 3 + i]; var c = Colour ? new Color4(((k >> 16) & 255) / 255f, ((k >> 8) & 255) / 255f, (k & 255) / 255f, 1) : Ink(.98f - .10f * j); on.FillPublic(x + (22 + i * 20) * u, y + (22 + j * 20) * u, 16 * u, 16 * u, 4.6f * u, c); }
    }
    static Color4 W_(float a = 1) => new(1, 1, 1, a);
    static Color4 InkHex(int hex, float k = 1, float a = 1) => new(Math.Clamp(((hex >> 16) & 255) / 255f * k, 0, 1), Math.Clamp(((hex >> 8) & 255) / 255f * k, 0, 1), Math.Clamp((hex & 255) / 255f * k, 0, 1), a);
    static Color4 Toward(int hex, float white, float a = 1) => new(((hex >> 16) & 255) / 255f * (1 - white) + white, ((hex >> 8) & 255) / 255f * (1 - white) + white, (hex & 255) / 255f * (1 - white) + white, a);
    /// <summary>The apps button on the left of the dock: the classic grid, a Windows logo or a Finder face, in the colour picked in Settings.</summary>
    public static void Launcher(Surface on, float x, float y, float s)
    {
        int col = Config.I.LauncherColour;
        switch (Config.I.LauncherIcon)
        {
            case "Windows":
                { float u = s * .60f, x0 = x + (s - u) / 2, y0 = y + (s - u) / 2, gap = u * .085f, q = (u - gap) / 2; float[] k = { .96f, .78f, .86f, .66f };
                  for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++) on.FillPublic(x0 + i * (q + gap), y0 + j * (q + gap), q, q, q * .10f, InkHex(col, k[j * 2 + i])); }
                break;
            case "Finder":
                { float u = s * .66f, x0 = x + (s - u) / 2, y0 = y + (s - u) / 2, r = u * .22f; var dc = Gpu.Dc;
                  on.FillPublic(x0, y0, u, u, r, Toward(col, .58f));
                  dc.PushAxisAlignedClip(new Vortice.RawRectF(x0 - 1, y0 - 1, x0 + u * .5f, y0 + u + 1), Vortice.Direct2D1.AntialiasMode.PerPrimitive); on.FillPublic(x0, y0, u, u, r, InkHex(col, .95f)); dc.PopAxisAlignedClip();
                  on.FillPublic(x0 + u * .5f - .45f, y0 + u * .20f, .9f, u * .60f, .45f, W_(.26f));
                  on.FillPublic(x0 + u * .28f, y0 + u * .25f, u * .065f, u * .15f, u * .033f, new Color4(.07f, .09f, .15f, .92f)); on.FillPublic(x0 + u * .625f, y0 + u * .25f, u * .065f, u * .15f, u * .033f, new Color4(.07f, .09f, .15f, .86f));
                  var pts = new Vector2[11]; for (int i = 0; i < pts.Length; i++) { float t = i / 10f; pts[i] = new Vector2(x0 + u * (.27f + .46f * t), y0 + u * (.55f + .22f * t - .21f * t * t)); }
                  for (int i = 1; i < pts.Length; i++) dc.DrawLine(pts[i - 1], pts[i], on.BrushPublic(new Color4(.05f, .07f, .12f, .74f)), u * .034f); }
                break;
            default:
                { float u = s * .62f, x0 = x + (s - u) / 2, y0 = y + (s - u) / 2, cell = u / 3f, gap = cell * .26f, q = cell - gap;
                  for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++) on.FillPublic(x0 + i * cell + gap / 2, y0 + j * cell + gap / 2, q, q, q * .30f, InkHex(col, .76f + (i + j) * .058f)); }
                break;
        }
    }
    /// <summary>A folder with a downward arrow for the Downloads shortcut.</summary>
    public static void Downloads(Surface on, float x, float y, float s)
    {
        int col = Config.I.LauncherColour; float u = s / 100f, big = 1.12f, bx = x - s * (big - 1) / 2, by = y - s * (big - 1) / 2, v = u * big;
        on.FillPublic(bx + 18 * v, by + 24 * v, 34 * v, 20 * v, 5 * v, InkHex(col, .68f)); on.FillPublic(bx + 18 * v, by + 31 * v, 64 * v, 43 * v, 6 * v, InkHex(col, .76f));
        on.FillPublic(bx + 18 * v, by + 38 * v, 64 * v, 36 * v, 6 * v, InkHex(col, 1f));
        var dc = Gpu.Dc; var old = dc.Transform; dc.Transform = Matrix3x2.CreateScale(v) * Matrix3x2.CreateTranslation(bx, by) * old;
        dc.FillGeometry(Poly("downloadArrow", 39, 55, 50, 70, 61, 55, 55, 55, 55, 43, 45, 43, 45, 55), on.BrushPublic(W_(.97f))); dc.Transform = old;
        on.FillPublic(bx + 46 * v, by + 41 * v, 8 * v, 17 * v, 2.5f * v, W_(.97f));
    }
    public static void Bin(Surface on, float x, float y, float s, bool full)
    {
        if (Style == "Dotted") { Dots(on, x, y, s, full ? new[] { "....##.##....", "...#######...", "#############", "", ".###########.", ".##.##.##.##.", ".##.##.##.##.", ".##.##.##.##.", "..#.##.##.#..", "..#.##.##.#..", "..#.##.##.#..", "..#########.." } : new[] { "#############", "", ".###########.", ".##.##.##.##.", ".##.##.##.##.", ".##.##.##.##.", "..#.##.##.#..", "..#.##.##.#..", "..#.##.##.#..", "..#########.." }, 13); return; }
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
    class Card { public IntPtr H; public WinCapture Cap; public Spring In = new(0, 230, 21), Lift = new(0, 380, 30); public float W, Ht; public string Title; public float Delay; public bool Gone; public Spring X = new(float.NaN, 300, 32); public ID3D11ShaderResourceView Demo; }
    public AppItem Item; public Dock From; readonly List<Card> cards = new(); long closeAt; const float Strip = 24, G = 14;
    public override bool UsesBackdrop => false;
    public Preview() : base("Flipside Previews", Gpu.Mon.L, Gpu.Mon.B - 400, 600, 260) { }

    bool ticking; public override void Show() { base.Show(); if (!ticking) { ticking = true; Ui.After(80, Tick); } }
    void Tick()
    {
        if (!Visible) { ticking = false; return; } Ui.After(80, Tick); if (App.Hold) return;
        N.GetCursorPos(out var p); float side = Beside == 0 ? 0 : 20 * S; bool on = p.X >= X - side && p.X < X + W + side && p.Y >= Y && p.Y < Y + H + 20 * S || (From ?? App.Dock).Inside && Item != null;
        if (on && !soon) closeAt = 0; else if (closeAt == 0) closeAt = Clock.Now + 260; else if (Clock.Now > closeAt) Hide();
        if (Inside) soon = false;
        foreach (var c in cards) if (!c.Gone && !N.IsWindow(c.H)) { c.Gone = true; c.In.K = 620; c.In.D = 50; c.In.To = 0; Dirty = true; } if (cards.All(c => c.Gone)) Hide(); // a closed one shrinks away and the others move up
    }
    AppItem shown; bool soon; int center; public void HideSoon() { soon = true; }

    public void Open(AppItem it, int cx, Dock from = null)
    {
        from ??= App.Dock; soon = false; closeAt = 0; if (Item == it && Visible && From == from) return; if (Closing || Visible && From != from) HideNow(); From = from; D = from.D; bool again = Visible; Clear(); Item = shown = it; center = cx; int k = 0; if (it.Wins.Count > 0) Tips.Did("peek"); // from one app to the next they're already half there
        foreach (var h in it.Wins.Take(6))
        {
            var f = N.Frame(h); float fw = Math.Max(200, f.W), fh = Math.Max(120, f.H); if (N.IsIconic(h)) { fw = 1600; fh = 900; }
            float sc = Math.Min(236 / fw, 150 / fh); var c = new Card { H = h, Title = N.Text(h), W = Math.Max(130, fw * sc), Ht = Math.Max(80, fh * sc) + Strip, Delay = again ? 0 : k++ * .045f }; if (again) c.In.Snap(.62f);
            c.Cap = WinCapture.For(h, () => Dirty = true); c.In.To = 1; cards.Add(c);
        }
        if (cards.Count == 0) return; Layout(cx); if (Visible) Dirty = true; else Show();
    }
    int Beside => (From ?? App.Dock).Side;
    void Layout(int cx)
    {
        float w = cards.Sum(c => c.W + G) + 50, h = cards.Max(c => c.Ht) + 56; int pw = (int)(w * S), ph = (int)(h * S);
        if (Beside != 0) { var b = From.Bounds; int over = (int)(14 * S), top = D.Mon.T + (int)(MenuBar.BarH * S); Place(Math.Clamp(Beside == 1 ? b.R - over : b.L - pw + over, D.Mon.L, Math.Max(D.Mon.L, D.Mon.R - pw)), Math.Clamp(cx - ph / 2, top, Math.Max(top, D.Mon.B - ph)), pw, ph); return; }
        Place(Math.Clamp(cx - pw / 2, D.Mon.L, Math.Max(D.Mon.L, D.Mon.R - pw)), (From ?? App.Dock).Bounds.T - ph + (int)(12 * S), pw, ph);
    }
    /// <summary>Preview cards made from pictures, used when filming.</summary>
    public void OpenDemo(AppItem it, int cx, params (string title, ID3D11ShaderResourceView srv)[] w)
    {
        if (Closing) HideNow(); Clear(); Item = shown = it; center = cx; int k = 0;
        foreach (var q in w) { var c = new Card { Title = q.title, W = 236, Ht = 148 + Strip, Delay = k++ * .05f, Demo = q.srv }; c.In.To = 1; cards.Add(c); }
        Layout(cx); Show();
    }
    internal void Lose(int k) { var c = cards[k]; c.Gone = true; c.In.K = 620; c.In.D = 50; c.In.To = 0; Dirty = true; } // only for the test script
    void Clear() { foreach (var c in cards) c.Cap?.Dispose(); cards.Clear(); }
    protected override bool ClosesSoftly => true; protected override bool Closed => cards.All(c => c.In.V < .04f);
    protected override void BeginClose() { Item = null; foreach (var c in cards) { c.Delay = 0; c.In.K = 620; c.In.D = 50; c.In.To = 0; } }
    protected override void AfterClose() => Clear();

    protected override void Draw(float dt)
    {
        float need = 0; foreach (var c in cards) if (!c.Gone) need += c.W + G; float at = G / 2 + (Beside == 0 ? (W / S - need) / 2 : Beside == 1 ? 25 : W / S - 25 - need), floor = H / S - 30; int k = 0;
        foreach (var c in cards)
        {
            if (float.IsNaN(c.X.V)) c.X.Snap(at); if (!c.Gone) c.X.To = at; Ease(c.X, dt); float x = c.X.V;
            if (c.Delay > 0) { c.Delay -= dt; Animating = true; } else Ease(c.In, dt);
            bool hot = Hot != null && Hot.EndsWith("#" + k); c.Lift.To = hot ? 1 : 0; Ease(c.Lift, dt);
            float p = c.In.V, sc = .55f + .45f * p + c.Lift.V * .035f, w = c.W * sc, h = c.Ht * sc, cx = x + c.W / 2 + (Beside == 0 ? 0 : (1 - p) * (Beside == 1 ? -24 : 24)), cy = floor - c.Ht / 2 + (Beside == 0 ? (1 - p) * 46 : 0) - c.Lift.V * 5;
            float rot = (1 - p) * (k % 2 == 0 ? -.22f : .16f); A = Math.Clamp(p * 1.3f, 0, 1); bool light = Theme.Light;
            var strip = light ? new Color4(.97f, .97f, .97f, 1) : new Color4(.15f, .15f, .16f, 1); var tex = c.Demo ?? c.Cap?.Srv;
            Add(new Glass { X = cx - w / 2, Y = cy - h / 2, W = w, H = h, R = 11 * sc, Corner = 2.3f, Alpha = A, ShadowA = .24f, ShadowS = 18, Rot = rot, Strip = Strip * sc, Outline = hot ? 2.5f : 0, Fill = White(1), Tint = strip, Tex = tex ?? Blank });
            NextLayer();
            var dc = Gpu.Dc; var old = dc.Transform; dc.Transform = Matrix3x2.CreateTranslation(-c.W / 2, -c.Ht / 2) * Matrix3x2.CreateScale(sc) * Matrix3x2.CreateRotation(rot) * Matrix3x2.CreateTranslation(cx, cy) * old;
            bool over = hot && Hot[0] is 'c' or 'm'; Dot(13, 12, 5, Rgb(0xFF5F57)); Dot(28, 12, 5, Rgb(0xFEBC2E));
            if (Hot == "c#" + k) Sym("\uE8BB", 13, 12, 6, Black(.7f)); if (Hot == "m#" + k) Sym("\uE738", 28, 12, 6, Black(.7f));
            var tc = light ? Black(.8f) : White(.9f); float tw = Math.Min(Measure(c.Title, 11.5f, 600), c.W - 84); L.Raw = true; Text(c.Title, (c.W - tw) / 2, 0, tw + 2, Strip, 11.5f, tc, 600); L.Raw = false;
            if (tex == null) { var ic = Icons.Get(shown?.IconKey, "Default"); if (ic != null) Image(ic, c.W / 2 - 26, Strip + (c.Ht - Strip) / 2 - 26, 52, 52); }
            dc.Transform = old; NextLayer(); var hh = c.H; k++; if (c.Gone) continue; k--;
            Area("w#" + k, x - 4, floor - c.Ht - 8, c.W + 8, c.Ht + 16, () => { Hide(); N.Focus(hh); });
            Area("c#" + k, x + 4, floor - c.Ht, 17, 24, () => N.PostMessage(hh, 0x10, 0, 0)); Area("m#" + k, x + 21, floor - c.Ht, 17, 24, () => { N.ShowWindowAsync(hh, 6); Hide(); });
            at += c.W + G; k++;
        }
        A = 1; for (int i = cards.Count - 1; i >= 0; i--) if (cards[i].Gone && cards[i].In.V < .04f && !Closing) { var c = cards[i]; cards.RemoveAt(i); Ui.Post(() => c.Cap?.Dispose()); }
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
        if (Win.Ten) return Ask(hwnd, changed);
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
    [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
    /// <summary>Windows 10 draws a yellow frame round any window that is being captured, so there the window is asked for its own picture instead, a few times a second.</summary>
    static WinCapture Ask(IntPtr h, Action changed)
    {
        var c = new WinCapture { changed = changed }; new Thread(() => { try { while (!c.dead && N.IsWindow(h) && !N.IsIconic(h)) { c.Take(h); Thread.Sleep(300); } } catch (Exception e) { Log.Write("preview: " + e.Message); } }) { IsBackground = true, Name = "preview" }.Start(); return c;
    }
    unsafe void Take(IntPtr hwnd)
    {
        if (!N.GetWindowRect(hwnd, out var o) || o.W < 8 || o.H < 8) return; var f = N.Frame(hwnd); int x = Math.Max(0, f.L - o.L), y = Math.Max(0, f.T - o.T), nw = Math.Min(f.W, o.W - x), nh = Math.Min(f.H, o.H - y); if (nw < 8 || nh < 8) return;
        var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = o.W, biHeight = -o.H, biPlanes = 1, biBitCount = 32 }; var dc = N.CreateCompatibleDC(0); var bmp = N.CreateDIBSection(dc, ref bi, 0, out var bits, 0, 0); if (bmp == 0) { N.DeleteDC(dc); return; } var was = N.SelectObject(dc, bmp); bool ok = false;
        try
        {
            if (!PrintWindow(hwnd, dc, 2)) return; var p = (uint*)bits; for (long i = 0, n = (long)o.W * o.H; i < n; i++) p[i] |= 0xFF000000;
            lock (Gpu.Lock)
            {
                if (dead) return; if (tex == null || w != nw || h != nh) { Srv?.Dispose(); tex?.Dispose(); w = nw; h = nh; tex = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.GenerateMips)); Srv = Gpu.Dev.CreateShaderResourceView(tex); }
                Gpu.Ctx.UpdateSubresource(tex, 0, null, (IntPtr)(p + (long)y * o.W + x), (uint)(o.W * 4), 0); Gpu.Ctx.GenerateMips(Srv); ok = true;
            }
        }
        finally { N.SelectObject(dc, was); N.DeleteObject(bmp); N.DeleteDC(dc); }
        if (ok) Ui.Post(changed);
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
