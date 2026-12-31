using System.Runtime.InteropServices;
using Vortice.Mathematics;

namespace Flipside;

/// <summary>One kind of tile that can sit in the Control Centre, its place in the picker and how many columns it takes.</summary>
public sealed class ControlInfo { public string Id, Name, Desc, Sym; public int Span = 1; }

/// <summary>The floating glass tiles under the top bar, plus the smaller sound, media and Bluetooth panels.</summary>
public class ControlCenter : Surface
{
    const float U = 68, G = 12, M = 26, Full = U * 4 + G * 3, Wide = U * 2 + G;
    public string Page = "main", Tag; float t; int anchor; readonly Dictionary<string, Spring> press = new(), lits = new(), overs = new();
    public static readonly ControlInfo[] Catalog =
    {
        new() { Id = "bt", Name = "Bluetooth", Desc = "Pair and manage Bluetooth devices.", Sym = "\uE702", Span = 2 },
        new() { Id = "net", Name = "Network", Desc = "Wi-Fi and network status at a glance.", Sym = "\uE701", Span = 2 },
        new() { Id = "media", Name = "Now Playing", Desc = "Album art and playback buttons for the current song.", Sym = "\uE8D6", Span = 2 },
        new() { Id = "dark", Name = "Dark Mode", Desc = "Switch Windows and Flipside between light and dark.", Sym = "\uE793" },
        new() { Id = "night", Name = "Night Light", Desc = "Warm the screen colour for the evening.", Sym = "\uF08C" },
        new() { Id = "views", Name = "All Windows", Desc = "Open Task View to see every window and desktop.", Sym = "\uE7C4" },
        new() { Id = "project", Name = "Second Screen", Desc = "Project or extend to another display.", Sym = "\uEBC6" },
        new() { Id = "shot", Name = "Screenshot", Desc = "Start a screen clipping.", Sym = "\uE722" },
        new() { Id = "rec", Name = "Screen Recording", Desc = "Start and stop a Game Bar recording.", Sym = "\uE7C8" },
        new() { Id = "awake", Name = "Keep Awake", Desc = "Stop the PC going to sleep until you turn it off.", Sym = "\uEC32" },
        new() { Id = "focus", Name = "Focus", Desc = "Open notifications and focus settings.", Sym = "\uE708", Span = 2 },
        new() { Id = "bright", Name = "Display", Desc = "A full-width brightness slider.", Sym = "\uE706", Span = 4 },
        new() { Id = "sound", Name = "Sound", Desc = "A full-width volume slider with an output picker.", Sym = "\uE995", Span = 4 },
        new() { Id = "lock", Name = "Lock Screen", Desc = "Lock this PC straight away.", Sym = "\uE72E" },
        new() { Id = "clip", Name = "Clipboard History", Desc = "Open Windows clipboard history (Win+V).", Sym = "\uE77F" },
        new() { Id = "emoji", Name = "Emoji & Symbols", Desc = "Open the emoji and symbols panel (Win+.).", Sym = "\uE76E" },
        new() { Id = "timer", Name = "Start Timer", Desc = "Start a countdown using the length set under Control adjustments.", Sym = "\uE916" },
        new() { Id = "battery", Name = "Battery", Desc = "See the battery level and open battery settings.", Sym = "\uE83F" },
    };
    /// <summary>The order a fresh copy starts with. The newer tiles are in the picker, ready to be added.</summary>
    public static readonly string[] DefaultOrder = { "bt", "net", "media", "dark", "night", "views", "project", "shot", "rec", "awake", "focus", "bright", "sound" };
    public static readonly string[] NewTiles = { "lock", "clip", "emoji", "timer", "battery" };
    public static (string id, string name)[] Tiles => Catalog.Select(c => (c.Id, c.Name)).ToArray();
    public static ControlInfo Find(string id) => Catalog.FirstOrDefault(c => c.Id == id);

    /// <summary>The controls that are on, in their saved order. Older settings files only know which ones were hidden, so those are turned into an order once.</summary>
    public static List<string> VisibleOrder()
    {
        var c = Config.I;
        if (c.ControlOrder == null) { c.ControlOrder = DefaultOrder.Where(id => !c.HiddenControls.Contains(id)).ToList(); c.HiddenControls = Catalog.Where(k => !c.ControlOrder.Contains(k.Id)).Select(k => k.Id).ToList(); }
        var seen = new HashSet<string>(); var list = new List<string>();
        foreach (var id in c.ControlOrder) if (Find(id) != null && seen.Add(id)) list.Add(id);
        return list;
    }
    /// <summary>Replaces the visible list and puts it, and the old hidden list, back into the settings file.</summary>
    public static void ApplyOrder(IEnumerable<string> order)
    {
        var c = Config.I; var list = new List<string>(); var seen = new HashSet<string>();
        foreach (var id in order) if (Find(id) != null && seen.Add(id)) list.Add(id);
        c.ControlOrder = list; c.HiddenControls = Catalog.Where(k => !seen.Contains(k.Id)).Select(k => k.Id).ToList(); Config.Changed();
    }
    /// <summary>Which column and row each tile takes. A tile that does not fit in what is left of a row moves to the next one.</summary>
    public static List<(ControlInfo Info, int Col, int Row)> Pack(IEnumerable<string> order)
    {
        var list = new List<(ControlInfo, int, int)>(); int col = 0, row = 0;
        foreach (var id in order)
        {
            var info = Find(id); if (info == null) continue; int span = Math.Clamp(info.Span, 1, 4); if (col + span > 4) { row++; col = 0; }
            list.Add((info, col, row)); col += span; if (col >= 4) { col = 0; row++; }
        }
        return list;
    }
    static int RowCount(List<(ControlInfo Info, int Col, int Row)> packed) => packed.Count == 0 ? 1 : packed.Max(p => p.Row) + 1;

    public ControlCenter() : base("Flipside Control Centre", 0, 0, (int)((Full + M * 2) * Gpu.Scale), 700) { }
    static bool On(string id) => VisibleOrder().Contains(id);

    public void Open(string page, string tag, int right, Display on = null)
    {
        on ??= Gpu.Main; if (on != D) { HideNow(); D = on; }
        Page = page; Tag = tag; anchor = right; t = 0; if (page == "main") { Brightness.Read(); night = Actions.NightOn; _ = VisibleOrder(); } if (page == "bluetooth") Radios.List(); if (page == "sound") Sound.List();
        Resize(); Show(); App.OpenedAt = Clock.Now;
    }
    bool night;
    float Height() => Page switch
    {
        "main" => M + RowCount(Pack(VisibleOrder())) * (U + G) + 28 + M,
        "bluetooth" => 96 + Math.Max(1, Math.Min(Radios.Devices.Count, 9)) * 32 + M * 2,
        "sound" => 128 + Math.Max(1, Math.Min(Sound.Outputs.Count, 8)) * 32 + M * 2,
        _ => 176 + M * 2
    };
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
    int order; float tx, ty, ts; float last_dt;
    /// <summary>Places one glass tile and sets up the pop-in scale for what's drawn on it.</summary>
    bool Tile(string id, float x, float y, float w, float h, float r, bool lit = false, Action click = null)
    {
        float p = P(order++); if (!press.TryGetValue(id, out var s)) press[id] = s = new Spring(0, 520, 30); s.To = Pressed == id && click != null ? 1 : 0; Ease(s, last_dt);
        float sc = (.72f + .28f * p) * (1 - .045f * s.V); A = Math.Clamp(p, 0, 1); tx = x + w / 2; ty = y + h / 2; ts = sc;
        var g = MakeGlass(tx - w * sc / 2, ty - h * sc / 2, w * sc, h * sc, r * sc); g.Alpha = A; if (!lits.TryGetValue(id, out var li)) { lits[id] = li = new Spring(0, 520, 42); li.Snap(lit ? 1 : 0); } if (!overs.TryGetValue(id, out var ov)) overs[id] = ov = new Spring(0, 420, 40); if (t < .02f) li.Snap(lit ? 1 : 0); li.To = lit ? 1 : 0; ov.To = Hot == id && click != null ? 1 : 0; EaseShort(li, last_dt, .02f); EaseShort(ov, last_dt, .02f); float lv = Math.Clamp(li.V, 0, 1), fill = .97f * lv + (1 - lv) * Math.Clamp(ov.V, 0, 1) * (Theme.Light ? .22f : .07f); if (fill > .002f) g.Fill = White(fill); Add(g, "menus");
        if (click != null) Area(id, x, y, w, h, click); return true;
    }
    readonly List<(Action a, float x, float y, float s, float o)> inks = new();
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
        float x = M, y = M; var fg = Fg; var fg2 = Fg2; var packed = Pack(VisibleOrder()); int rows = RowCount(packed);
        if (packed.Count == 0)
        {
            Tile("empty", x, y, Full, U, 24, false, () => { Hide(); App.OpenSettings("Control Centre"); }); float qx = x, qy = y;
            Ink(() => { Sym("\uE710", qx + 34, qy + U / 2, 18, fg); Text("No controls yet. Add some in Settings.", qx + 60, qy, Full - 74, U, 13, fg, 500); });
        }
        foreach (var (info, col, row) in packed)
        {
            float ix = x + col * (U + G), iy = y + row * (U + G), w = info.Span * U + (info.Span - 1) * G;
            switch (info.Id)
            {
                case "bt": Pill("bt", ix, iy, w, "\uE702", "Bluetooth", !Radios.HasBt ? "Not available" : Radios.BtOn ? "On" : "Off", Radios.BtOn, () => { Page = "bluetooth"; t = 0; Radios.List(); Resize(); }, Radios.Toggle); break;
                case "net": Pill("net", ix, iy, w, Radios.NetWifi ? "\uE701" : "\uE839", Radios.NetKind, Radios.Net, Radios.NetOn, () => { Hide(); N.Open("ms-availablenetworks:"); }, () => { Hide(); N.Open("ms-settings:network"); }); break;
                case "media": MediaTile(ix, iy, w); break;
                case "dark": { bool l = !Theme.Light; Tile("dark", ix, iy, U, U, U / 2, l, () => Theme.Set(!Theme.Light)); float mx = ix + U / 2, my = iy + U / 2; Ink(() => HalfMoon(mx, my, 11, l ? Black(.88f) : fg)); break; }
                case "night": Circle("night", ix, iy, "\uF08C", night, () => { night = !night; Actions.NightLight(); }); break;
                case "views": Circle("views", ix, iy, "\uE7C4", false, () => { Hide(); Actions.TaskView(); }); break;
                case "project": Circle("project", ix, iy, "\uEBC6", false, () => { Hide(); Actions.Project(); }); break;
                case "shot":
                    {
                        float mx = ix + U / 2, my = iy + U / 2; Tile("shot", ix, iy, U, U, U / 2, false, () => { Hide(); Ui.After(180, Actions.Screenshot); });
                        Ink(() => { Sym("\uE722", mx, my, 15, fg); foreach (var (i, j) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) }) { Line(mx + i * 13, my + j * 12, mx + i * 13, my + j * 6.5f, fg, 1.8f); Line(mx + i * 13, my + j * 12, mx + i * 7.5f, my + j * 12, fg, 1.8f); } });
                    }
                    break;
                case "rec": { Tile("rec", ix, iy, U, U, U / 2, false, () => { Hide(); Ui.After(180, Actions.Record); }); float mx = ix + U / 2, my = iy + U / 2; Ink(() => { Ring(mx, my, 11.5f, fg, 2); Dot(mx, my, 5.5f, fg); }); break; }
                case "awake": Circle("awake", ix, iy, "\uEC32", Awake.On, Awake.Toggle); break;
                case "focus":
                    if (w < U * 2) Circle("focus", ix, iy, "\uE708", false, () => { Hide(); Actions.Notifications(); });
                    else { Tile("focus", ix, iy, w, U, w / 2, false, () => { Hide(); Actions.Notifications(); }); float fx = ix, fy = iy, fw = w; Ink(() => { Dot(fx + 36, fy + U / 2, 19, White(.20f)); Sym("\uE708", fx + 36, fy + U / 2, 18, fg); Text("Focus", fx + 65, fy, fw - 70, U, 14, fg, 600); }); }
                    break;
                case "bright": Slider("slide-bright", "Display", ix, iy, w, "\uEC8A", "\uE706", Brightness.Works ? Brightness.Level : 0, v => Brightness.Set(v), 0, Brightness.Works ? null : "This screen can't be dimmed from Windows"); break;
                case "sound":
                    {
                        Slider("slide-sound", "Sound", ix, iy, w, "\uE992", "\uE995", Sound.Muted ? 0 : Sound.Level, v => Sound.Set(v), 46, null); float bx = ix + w - 34, by = iy + 44, sy = iy;
                        Ink(() => { Dot(bx, by, 15, White(Hot == "out" ? .30f : .20f)); Sym("\uE7F5", bx, by, 14, fg); Sym("\uE76C", ix + w - 22, sy + 17, 10, fg2); }); Area("out", bx - 18, iy, 40, U, () => { Page = "sound"; t = 0; Sound.List(); Resize(); });
                    }
                    break;
                case "lock": Circle("lock", ix, iy, "\uE72E", false, () => { Hide(); Actions.Lock(); }); break;
                case "clip": Circle("clip", ix, iy, "\uE77F", false, () => { Hide(); Ui.After(180, () => N.Keys(0x5B, 0x56)); }); break;
                case "emoji": Circle("emoji", ix, iy, "\uE76E", false, () => { Hide(); Ui.After(180, () => N.Keys(0x5B, 0xBE)); }); break;
                case "timer":
                    {
                        bool running = Countdown.On; Tile("timer", ix, iy, U, U, U / 2, running, () => { Hide(); Countdown.Start(TimeSpan.FromMinutes(Math.Clamp(Config.I.ControlTimerMinutes, 1, 180))); }); float mx = ix + U / 2, my = iy + U / 2;
                        Ink(() => { Sym("\uE916", mx, my, 21, running ? Black(.88f) : fg); });
                    }
                    break;
                case "battery":
                    {
                        var (level, charging) = Battery.Now(); Tile("battery", ix, iy, U, U, U / 2, level >= 0 && level <= .2 && !charging, () => { Hide(); N.Open("ms-settings:batterysaver"); }); float mx = ix + U / 2, my = iy + U / 2;
                        Ink(() => BatteryGlyph(mx, my, level, charging, fg));
                    }
                    break;
            }
        }
        float ey = y + rows * (U + G), ew = Math.Clamp(Measure("Edit Controls", 13, 500) + 36, 156, Full);
        Tile("edit", x + (Full - ew) / 2, ey, ew, 28, 14, false, () => { Hide(); App.OpenSettings("Control Centre"); }); float edx = x, edy = ey;
        Ink(() => Text("Edit Controls", edx, edy - 1, Full, 28, 13, fg, 500, 1));
    }

    void Circle(string id, float x, float y, string sym, bool lit, Action a)
    {
        Tile(id, x, y, U, U, U / 2, lit, a); float mx = x + U / 2, my = y + U / 2; Ink(() => Sym(sym, mx, my, 22, lit ? Black(.88f) : Fg));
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
    /// <summary>A compact now-playing card that fits a half-width tile: cover on the left, title and buttons beside it.</summary>
    void MediaTile(float x, float y, float w)
    {
        Tile("mediabox", x, y, w, U, 26, false, () => { if (Media.Any) { Page = "media"; t = 0; Resize(); } }); var fg = Fg; var fg2 = Fg2; float cx = x + w - 39, cy = y + 51;
        Ink(() =>
        {
            Fill(x + 10, y + 14, 40, 40, 9, White(.14f)); if (Media.Art != null && Media.Any) RoundImage(Media.Art, x + 10, y + 14, 40, 40, 9); else Sym("\uE8D6", x + 30, y + 34, 18, fg2);
            Text(Media.Any ? Media.Title : "Not Playing", x + 58, y + 8, w - 64, 18, 12.5f, fg, 650); Text(Media.Any ? Media.Artist : "", x + 58, y + 24, w - 64, 17, 11.5f, fg2);
            Buttons(cx, cy, 15, 11);
        });
        ButtonAreas(cx, cy, 15);
    }
    void Buttons(float cx, float cy, float gap, float s)
    {
        var c = Media.Any ? Fg : new Color4(Fg.R, Fg.G, Fg.B, .35f); Color4 H_(string id) => Hot == id ? c : new Color4(c.R, c.G, c.B, c.A * .82f);
        Sym("\uEB9E", cx - gap, cy, s, H_("prev")); Sym(Media.Playing ? "\uF8AE" : "\uF5B0", cx, cy, s + 2, H_("play")); Sym("\uEB9D", cx + gap, cy, s, H_("next"));
    }
    void ButtonAreas(float cx, float cy, float gap) { Area("prev", cx - gap - 14, cy - 14, 28, 28, Media.Prev); Area("play", cx - 14, cy - 14, 28, 28, Media.Toggle); Area("next", cx + gap - 14, cy - 14, 28, 28, Media.Next); }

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

    // ---------- battery ----------

    [StructLayout(LayoutKind.Sequential)] struct SystemPower { public byte AC, Flag, Percent, Saver; public int Life, Full; }
    [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out SystemPower s);
    static class Battery
    {
        /// <summary>Level from 0 to 1, -1 when there is no battery, and whether it is charging.</summary>
        public static (float level, bool charging) Now()
        {
            try { if (GetSystemPowerStatus(out var s) && s.Percent != 255) return (Math.Clamp(s.Percent / 100f, 0, 1), (s.Flag & 8) != 0 || s.AC == 1 && s.Percent < 100); } catch { }
            return (-1, false);
        }
    }
    void BatteryGlyph(float cx, float cy, float level, bool charging, Color4 fg)
    {
        float bw = 24, bh = 12, x = cx - bw / 2 - 1, y = cy - bh / 2; Stroke(x, y, bw, bh, 3.4f, fg, 1.7f); Fill(x + bw + 1.2f, cy - 2.5f, 2.4f, 5, 1.2f, fg);
        if (level < 0) { Text("AC", cx - 14, cy - 9, 28, 18, 10, fg, 700, 1); return; }
        float fw = Math.Max(.08f, (bw - 5) * level); Fill(x + 2.5f, y + 2.5f, fw, bh - 5, 1.5f, level <= .2f ? new Color4(1f, .42f, .36f, 1) : fg);
        if (charging) { var dc = Gpu.Dc; float px = cx - 1, py = cy; using var path = Gpu.D2F.CreatePathGeometry(); using (var s = path.Open()) { s.BeginFigure(new System.Numerics.Vector2(px + 2.5f, py - 6.5f), Vortice.Direct2D1.FigureBegin.Filled); s.AddLine(new System.Numerics.Vector2(px - 3.5f, py + .8f)); s.AddLine(new System.Numerics.Vector2(px - .3f, py + .8f)); s.AddLine(new System.Numerics.Vector2(px - 2.3f, py + 6.5f)); s.AddLine(new System.Numerics.Vector2(px + 4f, py - 1.2f)); s.AddLine(new System.Numerics.Vector2(px + .6f, py - 1.2f)); s.EndFigure(Vortice.Direct2D1.FigureEnd.Closed); s.Close(); } dc.FillGeometry(path, Brush(Theme.Light ? new Color4(1, 1, 1, .96f) : new Color4(.07f, .07f, .09f, .96f))); }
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
