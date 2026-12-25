using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace Flipside;

/// <summary>A small note under Flipside's own menu that points out the wallpapers. It comes up on the first few starts, until they've been looked at once.</summary>
public class Hint : Surface
{
    const float WW = 336, HH = 96, CX = 10, CY = 7, CW = 304, CH = 64; static readonly string[] Shown = { "blackhole", "paper", "tide", "marble", "petals" };
    readonly Spring here = new(0, 300, 28), fade = new(1, 60, 16); readonly ID2D1Bitmap1[] pics = new ID2D1Bitmap1[Shown.Length]; long born = Clock.Now, until; bool started, loading, test; int at, before;
    public Hint() : base("Flipside Hint", Gpu.Main.Mon.L, Gpu.Main.Mon.T + (int)(MenuBar.BarH * Gpu.Main.Scale), (int)(WW * Gpu.Main.Scale), (int)(HH * Gpu.Main.Scale)) { Ui.Every(300, Watch); }
    protected override bool ClosesSoftly => true; protected override bool Closed => here.V < .03f; protected override void BeginClose() => here.To = 0;

    /// <summary>The wallpapers have been seen, so this never needs to come back.</summary>
    public void Done() { test = false; until = 0; if (Config.I.WallpaperTip != 0) { Config.I.WallpaperTip = 0; Config.Save(); } if (Visible) Hide(); }
    public void Test(string a) { if (a == "state") { Log.Write($"hint visible {Visible} left {Config.I.WallpaperTip}"); return; } test = a != "off"; until = Clock.Now + 25000; started = true; if (!test) { until = 0; if (Visible) Hide(); } }

    void Watch()
    {
        bool calm = App.Welcoming == 0 && Config.I.Welcomed && Config.I.MenuBar && !Apps.Fullscreen && !App.Popup.Visible && !App.Search.Visible;
        if (!started) { if (Config.I.WallpaperTip <= 0) return; if (!calm) { born = Clock.Now; return; } if (Clock.Now - born < 2500) return; started = true; until = Clock.Now + 25000; Config.I.WallpaperTip--; Config.Save(); }
        if (Inside) until = Math.Max(until, Clock.Now + 4000);
        bool want = calm && Clock.Now < until; if (want && !Visible) { if (!loading) { loading = true; Task.Run(Load); } here.To = 1; Show(); App.Bar.Dirty = true; Turn(); } else if (!want && Visible) { Hide(); App.Bar.Dirty = true; }
    }
    void Load()
    {
        for (int i = 0; i < Shown.Length; i++) try { var b = Live.Still(Shown[i], 288, 176); var px = new byte[288 * 176 * 4]; b.CopyPixels(px, 288 * 4, 0); lock (Gpu.Lock) pics[i] = Icons.Upload(px, 288, 176); if (i < 2) Ui.Post(() => Dirty = true); } catch (Exception e) { Log.Write("hint picture: " + e.Message); }
    }
    bool turning; void Turn() { if (turning) return; turning = true; Ui.After(2400, () => { turning = false; if (!Visible) return; int n = (at + 1) % Shown.Length; if (pics[n] != null) { before = at; at = n; fade.Snap(0); fade.To = 1; Dirty = true; } Turn(); }); }

    protected override void Draw(float dt)
    {
        if (!Closing) here.To = 1; Ease(here, dt); Ease(fade, dt); float p = Math.Clamp(here.V, 0, 1.1f), y = CY - (1 - Math.Min(p, 1)) * 14; A = Math.Clamp(p * 1.3f, 0, 1);
        var g = MakeGlass(CX, y, CW, CH, 18); g.Tint = new Color4(.05f, .053f, .066f, .74f); g.Blur = 16; g.Auto = 0; g.Rim = .8f; g.ShadowA = .22f; g.ShadowS = 14; Add(g); NextLayer();
        if (!Closing) Area("open", CX, y, CW, CH, () => { Done(); App.OpenSettings("Wallpaper"); }); if (Hot == "open") Fill(CX, y, CW, CH, 18, White(.06f));
        float a0 = A, px = CX + 9, py = y + 9, pw = 75, ph = 46; Fill(px, py, pw, ph, 10, White(.10f)); if (pics[before] != null && fade.V < .99f) RoundImage(pics[before], px, py, pw, ph, 10); A = a0 * Math.Clamp(fade.V, 0, 1); if (pics[at] != null) RoundImage(pics[at], px, py, pw, ph, 10); A = a0;
        Text("New wallpapers", px + pw + 13, y + 12, 170, 20, 14, White(.97f), 650); Text("Click to pick one", px + pw + 13, y + 32, 170, 18, 12.5f, White(.66f));
        if (Hot == "x") Fill(CX + CW - 33, y + 20, 24, 24, 12, White(.16f)); Sym("\uE711", CX + CW - 21, y + 32, 10, White(Hot == "x" ? .95f : .6f)); if (!Closing) Area("x", CX + CW - 37, y + 14, 34, 36, Done);
    }
}
