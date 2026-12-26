using Vortice.Mathematics;

namespace Flipside;

/// <summary>Asks if you'd like the new version, then fills in Flipside's ring while it downloads.</summary>
public class UpdateCard : Surface
{
    const float WW = 440, HH = 220, CX = 24, CY = 20, CW = 392, CH = 172;
    readonly Spring here = new(0, 260, 24), done = new(0, 90, 19), dot = new(0, 260, 15); enum Say { None, Ask, Get, Sorry, Hello } Say say, last; bool asked; long bye;
    public UpdateCard() : base("Flipside Update", Gpu.Main.Mon.L + (int)((Gpu.Main.Mon.W - WW * Gpu.Main.Scale) / 2), Gpu.Main.Mon.T + (int)((Gpu.Main.Mon.H - HH * Gpu.Main.Scale) * .42f), (int)(WW * Gpu.Main.Scale), (int)(HH * Gpu.Main.Scale)) { Ui.Every(300, Watch); }
    bool ticking; void Tick() { if (ticking || !Visible || say != Say.Get) return; ticking = true; Ui.After(40, () => { ticking = false; Dirty = true; Tick(); }); } // the ring only moves while something is downloading
    protected override bool ClosesSoftly => true; protected override bool Closed => here.V < .03f; protected override void BeginClose() => here.To = 0;

    /// <summary>A new version was found without anyone asking, so this may ask as soon as it's a good moment.</summary>
    public void Offer() => asked = true;
    /// <summary>The first start after an update.</summary>
    public void Welcome() { say = Say.Hello; bye = Clock.Now + 9000; }
    public void Test(string a) { if (a == "off") { Leave(); return; } say = Enum.Parse<Say>(a, true); bye = Clock.Now + 20000; Dirty = true; }
    void Leave() { say = Say.None; if (Visible) Hide(); }
    void Later() { Config.I.UpdateLater = DateTimeOffset.UtcNow.AddDays(3).ToUnixTimeSeconds(); Config.Save(); Leave(); }

    void Watch()
    {
        var was = say;
        bool calm = !Apps.Fullscreen && !App.Popup.Visible && !App.Search.Visible;
        if (Update.Now is Update.Step.Loading or Update.Step.Swapping) { if (say != Say.Get) { say = Say.Get; done.Snap(0); dot.Snap(0); } }
        else if (say == Say.Get && Update.Now == Update.Step.Failed) say = Say.Sorry;
        else if (asked && say == Say.None && Update.Now == Update.Step.Ready && calm) { asked = false; say = Say.Ask; }
        if (say == Say.Hello && Clock.Now > bye && !Inside) Leave();
        if (say != was) Dirty = true;
        bool want = say != Say.None && (!Apps.Fullscreen || say == Say.Get && Visible); if (want && !Visible) { here.To = 1; Show(); } else if (!want && Visible) Hide(); Tick();
    }

    static readonly Color4 Cream = new(.965f, .93f, .87f, 1), Coral1 = new(.96f, .55f, .41f, 1), Coral2 = new(.79f, .25f, .42f, 1);
    static Color4 Mix(Color4 a, Color4 b, float t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, 1);
    /// <summary>The ring from the icon, drawn as far as v goes: first the cream side, then the coral one.</summary>
    void Progress(float x, float y, float r, float t, float v)
    {
        Ring(x, y, r, White(.13f), t * 2); int n = (int)(MathF.Min(1, v) * 180);
        for (int i = 0; i <= n && v > .002f; i++) { float a = (135 + i * 2) * MathF.PI / 180; Dot(x + r * MathF.Cos(a), y + r * MathF.Sin(a), t, i < 90 ? Cream : Mix(Coral2, Coral1, Math.Abs(i - 120) / 60f)); }
    }
    void Button(string id, string s, float x, float y, float w, bool main, Action a)
    {
        bool on = Hot == id; Fill(x, y, w, 34, 17, main ? new Color4(on ? .15f : .04f, on ? .56f : .48f, 1, 1) : White(on ? .22f : .13f)); Text(s, x, y - .5f, w, 34, 13.5f, White(.98f), 600, 1); if (!Closing) Area(id, x, y, w, 34, a);
    }
    protected override void Draw(float dt)
    {
        if (!Closing) here.To = 1; Ease(here, dt); float p = Math.Clamp(here.V, 0, 1.1f), y = CY + (1 - Math.Min(p, 1)) * 16; A = Math.Clamp(p * 1.3f, 0, 1);
        var g = MakeGlass(CX, y, CW, CH, 26); g.Tint = new Color4(.05f, .053f, .066f, .78f); g.Blur = 18; g.Auto = 0; g.Rim = .8f; g.ShadowA = .3f; g.ShadowS = 18; Add(g); NextLayer();
        var f = Update.Found; string name = f?.Name ?? "Flipside " + App.Version; if (say != Say.None) last = say; var say_ = last; float tx = CX + 122, tw = CW - 142, lx = CX + 62, ly = y + 62; string title, sub;
        if (say_ == Say.Get)
        {
            bool full = Update.Now == Update.Step.Swapping; done.To = full ? 1 : Update.Percent / 100f; Ease(done, dt); dot.To = done.V > .985f ? 1 : 0; Ease(dot, dt); Progress(lx, ly, 27, 7.5f, done.V); if (dot.V > .02f) Dot(lx, ly, 9.5f * dot.V, Cream);
            title = full ? "Starting " + name : "Downloading " + name; double mb = (f?.Size ?? 0) / 1048576.0; sub = full ? "Flipside will be back in a moment." : $"{Update.Percent}%  ·  {mb * Update.Percent / 100:0} of {mb:0} MB";
            Text("Your settings stay as they are.", CX, y + 126, CW, 20, 12.5f, White(.5f), 450, 1);
        }
        else
        {
            Image(Logo.Small, lx - 34, ly - 34, 68, 68);
            title = say_ switch { Say.Ask => name + " is out now", Say.Sorry => "The update didn't work", _ => "You're on " + name }; sub = say_ switch { Say.Ask => "Would you like to update?", Say.Sorry => Update.Words, _ => "All your settings are just how you left them." };
            float by = y + CH - 50, bw = (CW - 50) / 2;
            if (say_ == Say.Ask && f?.Beta == true) { Dot(tx + 4, y + 97, 3.2f, new Color4(1, .72f, .28f, 1)); Text("It's a beta, so it might have a few bugs.", tx + 14, y + 87, tw - 14, 20, 12.5f, new Color4(1, .80f, .48f, 1), 550); }
            if (say_ == Say.Ask) { Button("no", "Not now", CX + 20, by, bw, false, Later); Button("yes", "Yes, update", CX + 30 + bw, by, bw, true, Update.Press); }
            else if (say_ == Say.Sorry) { Button("no", "Close", CX + 20, by, bw, false, Leave); Button("yes", "Open GitHub", CX + 30 + bw, by, bw, true, () => { Leave(); N.Open(Update.Page); }); }
            else Button("yes", "Nice", CX + 20, by, CW - 40, true, Leave);
        }
        Text(title, tx, y + 38, tw, 24, 17, White(.98f), 650); Text(sub, tx, y + (sub.Length > 40 ? 62 : 64), tw, sub.Length > 40 ? 40 : 20, 13, White(.68f), 450);
    }
}
