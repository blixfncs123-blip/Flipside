using Vortice.Mathematics;

namespace Flipside;

/// <summary>The floating glass tiles under the top bar, plus the smaller sound, media and Bluetooth panels.</summary>
public class ControlCenter : Surface
{
    const float U = 68, G = 12, M = 26, Full = U * 4 + G * 3, Wide = U * 2 + G;
    public string Page = "main", Tag; float t; int anchor; readonly Dictionary<string, Spring> press = new();
    public static readonly (string id, string name)[] Tiles = { ("bt", "Bluetooth"), ("net", "Network"), ("media", "Now Playing"), ("dark", "Dark Mode"), ("night", "Night Light"), ("views", "All Windows"), ("project", "Second Screen"), ("shot", "Screenshot"), ("rec", "Screen Recording"), ("awake", "Keep Awake"), ("focus", "Focus"), ("bright", "Display"), ("sound", "Sound") };
    public ControlCenter() : base("Flipside Control Centre", 0, 0, (int)((Full + M * 2) * Gpu.Scale), 700) { }
    static bool On(string id) => !Config.I.HiddenControls.Contains(id);

    public void Open(string page, string tag, int right, Display on = null)
    {
        on ??= Gpu.Main; if (on != D) { HideNow(); D = on; }
        Page = page; Tag = tag; anchor = right; t = 0; if (page == "main") { Brightness.Read(); night = Actions.NightOn; } if (page == "bluetooth") Radios.List(); if (page == "sound") Sound.List();
        Resize(); Show(); App.OpenedAt = Clock.Now;
    }
    bool night;
    float Height() => Page switch
    {
        "main" => MainHeight() + M * 2,
        "bluetooth" => 96 + Math.Max(1, Math.Min(Radios.Devices.Count, 9)) * 32 + M * 2,
        "sound" => 128 + Math.Max(1, Math.Min(Sound.Outputs.Count, 8)) * 32 + M * 2,
        _ => 176 + M * 2
    };
    static float MainHeight()
    {
        float h = 0; if (On("bt") || On("net") || On("media")) h += U * 2 + G * 2; if (Row1().Any()) h += U + G; if (Row2().Any() || On("focus")) h += U + G; if (On("bright")) h += U + G; if (On("sound")) h += U + G; return h + 30;
    }
    static IEnumerable<string> Row1() => new[] { "dark", "night", "views", "project" }.Where(On);
    static IEnumerable<string> Row2() => new[] { "shot", "rec", "awake" }.Where(On);
    void Resize()
    {
        int w = (int)((Full + M * 2) * S), h = (int)(Height() * S); int edge = D.Mon.R - (int)(10 * S) - Dock.Taken(D, 2), right = Page == "main" ? edge : Math.Clamp(anchor + (int)(60 * S), D.Mon.L + w - (int)(M * 2 * S), edge);
        Place(right - w + (int)(M * S), D.Mon.T + (int)((MenuBar.BarH + 8 - M + Film.Top) * S), w, h);
        Region(new RECT((int)((M - 6) * S), (int)((M - 4) * S), w - (int)((M - 6) * S), h - (int)((M - 8) * S)));
    }

    protected override bool ClosesSoftly => true; protected override bool Closed => closeT > .13f + .008f * order;
    int count;
    float P(int n)
    {
        if (Closing) { float o = Math.Clamp((closeT - Math.Max(0, count - 1 - n) * .008f) / .13f, 0, 1); return 1 - o * o; }
        float x = Math.Clamp((t - n * .018f) / .30f, 0, 1); if (x < 1) Animating = true; float c = 1.35f, y = x - 1; return 1 + (c + 1) * y * y * y + c * y * y;
    } // small overshoot
    int order; float tx, ty, tw, th, ts;
    /// <summary>Places one glass tile and sets up the pop-in scale for what's drawn on it.</summary>
    bool Tile(string id, float x, float y, float w, float h, float r, bool lit = false, Action click = null)
    {
        float p = P(order++); if (!press.TryGetValue(id, out var s)) press[id] = s = new Spring(0, 520, 30); s.To = Pressed == id && click != null ? 1 : 0; Ease(s, last_dt);
        float sc = (.72f + .28f * p) * (1 - .045f * s.V); A = Math.Clamp(p, 0, 1); tx = x + w / 2; ty = y + h / 2; ts = sc; tw = w; th = h;
        var g = MakeGlass(tx - w * sc / 2, ty - h * sc / 2, w * sc, h * sc, r * sc); g.Alpha = A; if (lit) g.Fill = White(.97f); else if (Hot == id && click != null) g.Fill = Theme.Light ? White(.22f) : White(.07f); Add(g);
        if (click != null) Area(id, x, y, w, h, click); return true;
    }
    readonly List<(Action a, float x, float y, float s, float o)> inks = new(); float last_dt;
    /// <summary>Queues text and symbols so they're drawn after all the glass, scaled with their tile.</summary>
    void Ink(Action a) => inks.Add((a, tx, ty, ts, A));

    protected override void Draw(float dt)
    {
        t += dt; last_dt = dt; order = 0; inks.Clear();
        if (Math.Abs(Height() * S - H) > 2) Ui.Post(() => { if (Visible) Resize(); });
        if (Page == "main") Main(); else Detail();
        count = order; A = 1; NextLayer(); var dc = Gpu.Dc; var old = dc.Transform;
        foreach (var (a, x, y, s, o) in inks) { dc.Transform = System.Numerics.Matrix3x2.CreateTranslation(-x, -y) * System.Numerics.Matrix3x2.CreateScale(s) * System.Numerics.Matrix3x2.CreateTranslation(x, y) * old; A = o; a(); }
        dc.Transform = old; A = 1;
    }

    void Main()
    {
        float x = M, y = M; var fg = Fg; var fg2 = Fg2;
        if (On("bt") || On("net") || On("media"))
        {
            bool media = On("media"); float lw = media ? Wide : Full; if (!On("bt") && !On("net")) lw = 0; float py = y;
            if (On("bt")) { Pill("bt", x, py, lw, "\uE702", "Bluetooth", !Radios.HasBt ? "Not available" : Radios.BtOn ? "On" : "Off", Radios.BtOn, () => { Page = "bluetooth"; t = 0; Radios.List(); Resize(); }, Radios.Toggle); py += U + G; }
            if (On("net")) Pill("net", x, py, lw, Radios.NetWifi ? "\uE701" : "\uE839", Radios.NetKind, Radios.Net, Radios.NetOn, () => { Hide(); N.Open("ms-availablenetworks:"); }, () => { Hide(); N.Open("ms-settings:network"); });
            if (media) MediaTile(x + (lw > 0 ? Wide + G : 0), y, lw > 0 ? Wide : Full, U * 2 + G);
            y += U * 2 + G * 2;
        }
        float cx = x; void Circle(string id, string sym, bool lit, Action a) { Tile(id, cx, y, U, U, U / 2, lit, a); float mx = cx + U / 2, my = y + U / 2; Ink(() => Sym(sym, mx, my, 22, lit ? Black(.88f) : fg)); cx += U + G; }
        if (Row1().Any())
        {
            if (On("dark")) { bool l = !Theme.Light; Tile("dark", cx, y, U, U, U / 2, l, () => Theme.Set(!Theme.Light)); float mx = cx + U / 2, my = y + U / 2; Ink(() => HalfMoon(mx, my, 11, l ? Black(.88f) : fg)); cx += U + G; }
            if (On("night")) Circle("night", "\uF08C", night, () => { night = !night; Actions.NightLight(); });
            if (On("views")) Circle("views", "\uE7C4", false, () => { Hide(); Actions.TaskView(); });
            if (On("project")) Circle("project", "\uEBC6", false, () => { Hide(); Actions.Project(); });
            y += U + G; cx = x;
        }
        if (Row2().Any() || On("focus"))
        {
            if (On("shot"))
            {
                float mx = cx + U / 2, my = y + U / 2; Tile("shot", cx, y, U, U, U / 2, false, () => { Hide(); Ui.After(180, Actions.Screenshot); }); cx += U + G;
                Ink(() => { Sym("\uE722", mx, my, 15, fg); foreach (var (i, j) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) }) { Line(mx + i * 13, my + j * 12, mx + i * 13, my + j * 6.5f, fg, 1.8f); Line(mx + i * 13, my + j * 12, mx + i * 7.5f, my + j * 12, fg, 1.8f); } });
            }
            if (On("rec")) { Tile("rec", cx, y, U, U, U / 2, false, () => { Hide(); Ui.After(180, Actions.Record); }); float mx = cx + U / 2, my = y + U / 2; Ink(() => { Ring(mx, my, 11.5f, fg, 2); Dot(mx, my, 5.5f, fg); }); cx += U + G; }
            if (On("awake")) Circle("awake", "\uEC32", Awake.On, Awake.Toggle);
            if (On("focus") && x + Full - cx < U * 2) Circle("focus", "\uE708", false, () => { Hide(); Actions.Notifications(); });
            else if (On("focus")) { float fw = x + Full - cx; Tile("focus", cx, y, fw, U, U / 2, false, () => { Hide(); Actions.Notifications(); }); float fx = cx, fy = y; Ink(() => { Dot(fx + 36, fy + U / 2, 19, White(.20f)); Sym("\uE708", fx + 36, fy + U / 2, 18, fg); Text("Focus", fx + 65, fy, fw - 70, U, 14, fg, 600); }); }
            y += U + G;
        }
        if (On("bright")) { Slider("slide-bright", "Display", x, y, Full, "\uEC8A", "\uE706", Brightness.Works ? Brightness.Level : 0, v => Brightness.Set(v), 0, Brightness.Works ? null : "This screen can't be dimmed from Windows"); y += U + G; }
        if (On("sound"))
        {
            Slider("slide-sound", "Sound", x, y, Full, "\uE992", "\uE995", Sound.Muted ? 0 : Sound.Level, v => Sound.Set(v), 46, null); float bx = x + Full - 34, by = y + 44, sy = y;
            Ink(() => { Dot(bx, by, 15, White(Hot == "out" ? .30f : .20f)); Sym("\uE7F5", bx, by, 14, fg); Sym("\uE76C", x + Full - 22, sy + 17, 10, fg2); }); Area("out", bx - 18, y, 40, U, () => { Page = "sound"; t = 0; Sound.List(); Resize(); });
            y += U + G;
        }
        Tile("edit", x + Full / 2 - 78, y, 156, 28, 14, false, () => { Hide(); App.OpenSettings("Control Centre"); }); float ey = y; Ink(() => Text("Edit Controls", x, ey - 1, Full, 28, 13, fg, 500, 1));
    }
    void HalfMoon(float x, float y, float r, Color4 c)
    {
        Ring(x, y, r, c, 2); var dc = Gpu.Dc; dc.PushAxisAlignedClip(new Vortice.RawRectF(x - r - 2, y - r - 2, x, y + r + 2), Vortice.Direct2D1.AntialiasMode.PerPrimitive); Dot(x, y, r, c); dc.PopAxisAlignedClip();
        Ring(x, y, r * .42f, c, 2); dc.PushAxisAlignedClip(new Vortice.RawRectF(x, y - r, x + r, y + r), Vortice.Direct2D1.AntialiasMode.PerPrimitive); Dot(x, y, r * .42f, c); dc.PopAxisAlignedClip();
    }
    void Pill(string id, float x, float y, float w, string sym, string a, string b, bool on, Action open, Action toggle)
    {
        Tile(id, x, y, w, U, U / 2, false, open); var fg = Fg; var fg2 = Fg2;
        Ink(() => { Dot(x + 35, y + U / 2, 19.5f, on ? White(.98f) : White(.20f)); Sym(sym, x + 35, y + U / 2, 18, on ? Theme.Blue : fg); Text(a, x + 63, y + 14, w - 70, 20, 13.5f, fg, 650); Text(b, x + 63, y + 32, w - 72, 20, 12.5f, fg2); });
        Area(id + "!", x + 12, y + 8, 46, U - 16, toggle);
    }
    void MediaTile(float x, float y, float w, float h)
    {
        Tile("mediabox", x, y, w, h, 28, false, () => { if (Media.Any) { Page = "media"; t = 0; Resize(); } }); var fg = Fg; var fg2 = Fg2;
        Ink(() =>
        {
            Fill(x + 16, y + 15, 44, 44, 9, White(.14f)); if (Media.Art != null && Media.Any) RoundImage(Media.Art, x + 16, y + 15, 44, 44, 9); else Sym("\uE8D6", x + 38, y + 37, 20, fg2);
            Text(Media.Any ? Media.Title : "Not Playing", x + 16, y + 66, w - 30, 19, 13.5f, fg, 650); Text(Media.Any ? Media.Artist : "", x + 16, y + 84, w - 30, 18, 12.5f, fg2); Buttons(x + w / 2, y + h - 25, 42, 17);
        });
        ButtonAreas(x + w / 2, y + h - 25, 42);
    }
    void Buttons(float cx, float cy, float gap, float s)
    {
        var c = Media.Any ? Fg : new Color4(Fg.R, Fg.G, Fg.B, .35f); Color4 H_(string id) => Hot == id ? c : new Color4(c.R, c.G, c.B, c.A * .82f);
        Sym("\uEB9E", cx - gap, cy, s, H_("prev")); Sym(Media.Playing ? "\uF8AE" : "\uF5B0", cx, cy, s + 3, H_("play")); Sym("\uEB9D", cx + gap, cy, s, H_("next"));
    }
    void ButtonAreas(float cx, float cy, float gap) { Area("prev", cx - gap - 18, cy - 17, 36, 34, Media.Prev); Area("play", cx - 18, cy - 17, 36, 34, Media.Toggle); Area("next", cx + gap - 18, cy - 17, 36, 34, Media.Next); }

    readonly Dictionary<string, Spring> knobs = new();
    void Slider(string id, string name, float x, float y, float w, string lo, string hi, float v, Action<float> set, float right, string note)
    {
        Tile(id + "t", x, y, w, U, 24); var fg = Fg; if (!knobs.TryGetValue(id, out var kn)) knobs[id] = kn = new Spring(0, 420, 30); bool live = note == null; kn.To = live && (Hot == id || Pressed == id) ? 1 : 0; Ease(kn, last_dt);
        float a = x + 40, b = x + w - 40 - right, cy = y + 46;
        Ink(() =>
        {
            Text(name, x + 17, y + 8, w, 20, 13.5f, fg, 650); if (!live) { Text(note, x + 17, y + 34, w - 30, 20, 12, Fg2); return; }
            Sym(lo, x + 23, cy, 14, fg); Sym(hi, b + 18, cy, 16, fg); Fill(a, cy - 2.5f, b - a, 5, 2.5f, Theme.Light ? Black(.16f) : White(.28f)); Fill(a, cy - 2.5f, (b - a) * v, 5, 2.5f, Theme.Light ? Theme.Blue : White(.98f));
            if (kn.V > .02f) { float kw = 23 * kn.V, kh = 16 * kn.V, kx = Math.Clamp(a + (b - a) * v, a + kw / 2, b - kw / 2); Fill(kx - kw / 2, cy - kh / 2 + 1, kw, kh, kh / 2, Black(.16f)); Fill(kx - kw / 2, cy - kh / 2, kw, kh, kh / 2, White(.96f)); }
        });
        if (!live) return; var h = Area(id, a - 14, cy - 16, b - a + 28, 32); h.Drag = (mx, _) => { set(Math.Clamp((mx - a) / (b - a), 0, 1)); App.RedrawAll(); }; h.Wheel = d => { set(v + Math.Sign(d) * .04f); App.RedrawAll(); };
    }

    void Detail()
    {
        float x = M, y = M, w = Full, h = Height() - M * 2; var fg = Fg; var fg2 = Fg2; Tile("panel", x, y, w, h, 22); var line = Theme.Light ? Black(.12f) : White(.15f);
        void Head(string s) { Ink(() => { if (Tag == "cc") Sym("\uE76B", x + 20, y + 23, 11, fg2); Text(s, x + (Tag == "cc" ? 34 : 18), y + 10, w - 100, 26, 14.5f, fg, 650); }); if (Tag == "cc") Area("back", x, y, 190, 44, () => { Page = "main"; t = .12f; Resize(); }); }
        void Row(string id, float yy, string sym, string s, bool on, Action a) { Ink(() => { if (Hot == id) Fill(x + 8, yy, w - 16, 31, 9, White(.14f)); Dot(x + 30, yy + 15.5f, 12, on ? Theme.Blue : White(.18f)); Sym(sym, x + 30, yy + 15.5f, 12, on ? White() : fg); Text(s, x + 52, yy, w - 74, 30, 13.5f, fg); }); Area(id, x + 8, yy, w - 16, 31, a); }
        if (Page == "bluetooth")
        {
            Head("Bluetooth"); bool on = Radios.BtOn; Ink(() => { Fill(x + w - 58, y + 12, 42, 22, 11, on ? Theme.Blue : White(.25f)); Fill(on ? x + w - 41 : x + w - 56, y + 14, 23, 18, 9, White()); Line(x + 16, y + 46, x + w - 16, y + 46, line); }); Area("sw", x + w - 66, y + 4, 60, 38, Radios.Toggle);
            float yy = y + 53; if (Radios.Devices.Count == 0) { float q = yy; Ink(() => Text(on ? "No paired devices" : "Bluetooth is off", x + 18, q, w, 30, 13, fg2)); yy += 32; }
            int n = 0; foreach (var d in Radios.Devices.Take(9)) { Row("d" + n++, yy, d.icon, d.name, d.on && on, () => { Hide(); N.Open("ms-settings:bluetooth"); }); yy += 32; }
            float e = yy + 5; Ink(() => { Line(x + 16, e - 2, x + w - 16, e - 2, line); if (Hot == "more") Fill(x + 8, e + 1, w - 16, 30, 9, White(.14f)); Text("Bluetooth Settings…", x + 18, e + 1, w, 29, 13.5f, fg); }); Area("more", x, e, w, 34, () => { Hide(); N.Open("ms-settings:bluetooth"); });
        }
        else if (Page == "sound")
        {
            Head("Sound"); float a = x + 42, b = x + w - 44, cy = y + 58; float v = Sound.Muted ? 0 : Sound.Level;
            Ink(() => { Sym("\uE992", x + 25, cy, 14, fg); Sym("\uE995", b + 20, cy, 16, fg); Fill(a, cy - 2.5f, b - a, 5, 2.5f, White(.28f)); Fill(a, cy - 2.5f, (b - a) * v, 5, 2.5f, Theme.Light ? Theme.Blue : White()); float kx = a + (b - a) * v; Fill(kx - 11, cy - 8, 23, 16, 8, White(.97f)); Line(x + 16, y + 82, x + w - 16, y + 82, line); Text("Output", x + 18, y + 86, w, 22, 12, fg2, 600); });
            var hh = Area("slide-s2", a - 12, cy - 16, b - a + 24, 32); hh.Drag = (mx, _) => { Sound.Set((mx - a) / (b - a)); App.RedrawAll(); }; hh.Wheel = d => { Sound.Set(Sound.Level + Math.Sign(d) * .02f); App.RedrawAll(); };
            float yy = y + 110; int n = 0; if (Sound.Outputs.Count == 0) { float q = yy; Ink(() => Text("Looking for speakers…", x + 18, q, w, 30, 13, fg2)); }
            foreach (var d in Sound.Outputs.Take(8)) { var id = d.id; Row("o" + n++, yy, d.name.Contains("ead") ? "\uE7F6" : "\uE7F5", d.name, d.id == Sound.DeviceId, () => Sound.Use(id)); yy += 32; }
        }
        else
        {
            Head("Now Playing"); Ink(() => { Fill(x + 18, y + 46, 74, 74, 13, White(.13f)); if (Media.Art != null && Media.Any) RoundImage(Media.Art, x + 18, y + 46, 74, 74, 13); else Sym("\uE8D6", x + 55, y + 83, 30, fg2); Text(Media.Any ? Media.Title : "Nothing playing", x + 106, y + 60, w - 124, 22, 15, fg, 650); Text(Media.Any ? Media.Artist : "Play something and it shows up here", x + 106, y + 82, w - 124, 20, 13, fg2); Buttons(x + w / 2, y + 147, 58, 20); }); ButtonAreas(x + w / 2, y + 147, 58);
        }
    }
}
