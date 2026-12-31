using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Mathematics;

namespace Flipside;

/// <summary>A piece of glass that lies on the desktop, behind every window. It stays put until you choose "Edit widgets".</summary>
public partial class Widget : Surface
{
    public static readonly (string id, string name, string sub, float w, float h)[] Kinds = { ("clock", "Clock", "The time on a glass dial.", 160, 160), ("stats", "PC stats", "Processor, memory and storage.", 160, 160), ("calendar", "Calendar", "Today and the month around it.", 336, 164),
        ("music", "Now playing", "The song, its cover and buttons, with bars that follow the sound.", 336, 164), ("lyrics", "Lyrics", "The words, in time with the song.", 336, 220), ("bars", "Visualizer", "Just the bars, moving to your music.", 336, 110), ("focus", "Focus timer", "Click to start. Scroll on it to change the minutes.", 160, 160), ("world", "World clocks", "The time in three places.", 336, 164), ("photo", "Photo", "One of your pictures, on your desktop.", 336, 220) };
    const float Pad = 20, Gap = 16; public readonly string Id; float ww, hh; bool under, touched, inked_; // inked_: light or dark writing has been picked. A window half over it doesn't change that
    (int x, int y)? held; string shown;
    protected override bool Behind => true;
    /// <summary>While this is on, widgets can be dragged about or hidden. Never saved, so they're always locked after a restart.</summary>
    public static bool Editing { get; private set; }
    public static void Edit(bool on) { if (Editing == on) return; Editing = on; foreach (var w in App.Widgets) { w.held = null; w.Dirty = true; } }
    /// <summary>With a window right on top there's nothing to see. With one half over it, the half you can see still follows the wallpaper.</summary>
    public override bool UsesBackdrop => !under;

    public Widget(string id) : base("Flipside Widget", 0, 0, 100, 100)
    {
        Id = id; Settle(); if (id == "peek") return; if (!Film.On) Ui.Every(400, Check); Ui.Every(id switch { "stats" => 2000, "music" or "lyrics" or "bars" or "focus" => 200, _ => 1000 }, Fresh);
    }
    /// <summary>Goes to where it was left, or to its own place in the top right corner. Always somewhere on the screen.</summary>
    public void Settle()
    {
        if (Find(Id) is { } k) (ww, hh) = (k.w, k.h); else if (ww == 0) (ww, hh) = (160, 160); var m = D.Mon; int w = (int)((ww + Pad * 2) * S), h = (int)((hh + Pad * 2) * S); float x = Id == "stats" ? 336 - 160 : 0, y = Id == "calendar" ? 160 + Gap : 0; float px = m.W / S - 24 - 336 + x, py = 30 + 24 + y;
        if (Config.I.WidgetSpots.TryGetValue(Id, out var q) && q is { Length: 2 }) (px, py) = (q[0], q[1]); else if (Id is not ("clock" or "stats" or "calendar" or "peek")) { (px, py) = Free(); Config.I.WidgetSpots[Id] = new[] { px, py }; Config.Save(); }
        Place(m.L + (int)(Math.Clamp(px, 4, Math.Max(4, m.W / S - ww - 4)) * S) - (int)(Pad * S), m.T + (int)(Math.Clamp(py, 4, Math.Max(4, m.H / S - hh - 4)) * S) - (int)(Pad * S), w, h);
    }
    RECT Box => new(X + (int)(Pad * S), Y + (int)(Pad * S), X + W - (int)(Pad * S), Y + H - (int)(Pad * S));

    // ---------- staying on the desktop ----------

    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint c); [DllImport("user32")] static extern IntPtr GetTopWindow(IntPtr h);
    static bool Desktop(IntPtr h) => N.Class(h) is "Progman" or "WorkerW" && N.IsWindowVisible(h);
    /// <summary>Goes just above the wallpaper and desktop icons, below everything else. Showing the desktop with Win+D lifts it along.</summary>
    void Sink(bool always) => Sink(Hwnd, always);
    public static void Sink(IntPtr Hwnd, bool always)
    {
        IntPtr prev = 0, at = GetTopWindow(0); bool above = false; for (int n = 0; at != 0 && n < 4000; n++, at = GetWindow(at, 2)) { if (at == Hwnd) { above = true; continue; } if (Desktop(at)) break; prev = at; }
        if (at != 0 && (always || !above)) N.SetWindowPos(Hwnd, prev, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE);
    }
    readonly Spring here = new(1, 250, 24); float later;
    protected override bool ClosesSoftly => Moves && !under; protected override bool Closed => here.V < .04f; protected override void BeginClose() { (here.K, here.D) = (520, 46); here.To = 0; }
    public override void Show() { if (Visible) return; if (Moves) { if (!Closing) { here.Snap(0); later = Math.Max(0, Config.I.Widgets.IndexOf(Id)) * .05f; } (here.K, here.D) = (250, 24); here.To = 1; } base.Show(); if (!Film.On) Sink(true); }
    static readonly HashSet<IntPtr> afloat = new(); static long afloatAt = -999;
    /// <summary>Whether it's still above the desktop. Going through every window on the PC takes a while, so all widgets share one look.</summary>
    bool Afloat() { if (Clock.Now - afloatAt is < 0 or >= 150) { afloatAt = Clock.Now; afloat.Clear(); var at = GetTopWindow(0); for (int n = 0; at != 0 && n < 4000 && !Desktop(at); n++, at = GetWindow(at, 2)) afloat.Add(at); } return afloat.Contains(Hwnd); }
    static readonly List<RECT> frames = new(); static long framesAt = -999;
    /// <summary>Where every open window is. All widgets share one look.</summary>
    static List<RECT> Frames() { if (Clock.Now - framesAt is >= 0 and < 150) return frames; framesAt = Clock.Now; frames.Clear(); foreach (var i in Apps.Items) foreach (var h in i.Wins) if (!N.IsIconic(h) && N.IsWindow(h)) frames.Add(N.Frame(h)); return frames; }
    void Check()
    {
        if (!Visible) return; if (!Afloat()) Sink(false); var b = Box; bool u = false, t = false; foreach (var f in Frames()) { if (!f.Hits(b)) continue; t = true; u |= f.L <= b.L && f.T <= b.T && f.R >= b.R && f.B >= b.B; }
        if ((u, t) != (under, touched)) { bool back = under && !u; (under, touched) = (u, t); if (!t || back) Dirty = true; }
    }

    // ---------- what they show ----------

    static DateTime Now => Film.On ? Film.Time : DateTime.Now; static float cpu, mem, disk; static long idle0, all0, readAt; static bool read;
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user); [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref MEM m);
    [StructLayout(LayoutKind.Sequential)] struct MEM { public uint size, load; public ulong a, b, c, d, e, f, g; }
    static void Read()
    {
        if (Film.On) { cpu = .34f + .10f * MathF.Sin(Clock.Now / 900f); mem = .52f; disk = .61f; read = true; return; }
        if (read && Clock.Now - readAt < 1500) return; readAt = Clock.Now; GetSystemTimes(out var i, out var k, out var u); long all = k + u; if (all0 != 0 && all > all0) cpu = Math.Clamp(1 - (i - idle0) / (float)(all - all0), 0, 1); (idle0, all0) = (i, all);
        var m = new MEM { size = (uint)Marshal.SizeOf<MEM>() }; if (GlobalMemoryStatusEx(ref m)) mem = m.load / 100f; try { var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)); disk = 1 - d.AvailableFreeSpace / (float)d.TotalSize; } catch { } read = true;
    }
    string Text_() { if (Id == "stats") { Read(); return $"{cpu * 100:0} {mem * 100:0} {disk * 100:0}"; } return Id is "clock" or "calendar" ? Now.ToString(Id == "clock" ? "HH:mm" : "yyyy-MM-dd") : More(); }
    readonly Spring s1 = new(0, 90, 19), s2 = new(0, 90, 19), s3 = new(0, 90, 19);
    void Fresh() { if (Visible && !under && Text_() != shown) Dirty = true; Turn(); }

    protected override void Draw(float dt)
    {
        if (later > 0) { later -= dt; Animating = true; } else EaseShort(here, dt); float sc = .84f + .16f * here.V, mx = Pad + ww / 2, my = Pad + hh / 2; A = Math.Clamp(here.V * 1.4f, 0, 1); // pops up in its place, one after the other
        shown = Text_(); float x = Pad, y = Pad; var g = MakeGlass(mx - ww / 2 * sc, my - hh / 2 * sc, ww * sc, hh * sc, 30 * sc); g.Blur = Math.Max(g.Blur, 9); g.Tint = new Color4(g.Tint.R, g.Tint.G, g.Tint.B, Math.Max(g.Tint.A, Theme.Light ? .46f : .36f)); if (Paint_ is { Back: >= 0 } pc) { g.Tint = Rgb(pc.Back, .90f); g.Auto = 0; g.Lift = 0; } g.ShadowS = 16; g.ShadowA = .16f; if (Paint_ is { Back: >= 0 }) { g.R = sc * Math.Min(Math.Min(ww, hh) / 2, 30 * Styles.Of("widgets").Round); Add(g); Halo = 0; dark = null; } else { Add(g, "widgets"); string how = Styles.Style("widgets"); if (!touched || !inked_) dark = how == "Glass" && Styles.Of("widgets").Colour < 0 || how == "Frosted" && Styles.Of("widgets").Colour < 0 ? null : DarkInk("widgets", Box.L, Box.T, Box.W, Box.H); inked_ = true; Halo = how is "Clear" or "Outline" or "None" ? .45f : 0; } NextLayer(); if (Paint_ is not { Back: >= 0 }) Edge("widgets", Fg); if (sc != 1) Gpu.Dc.Transform = Matrix3x2.CreateScale(sc, new Vector2(mx, my)) * Gpu.Dc.Transform;
        var a = Area("w", x, y, ww, hh, () => { if (Editing) return; if (Id == "stats") N.Open("taskmgr.exe"); else if (Id == "calendar") Actions.Notifications(); else if (Id == "photo" && photo == null) ChoosePhoto(); }); a.Right = Menu; a.Drag = (_, _) => { if (Editing) Drag(); }; a.Drop = () => { if (held != null) Drop(); };
        if (Id == "clock") Dial(x + ww / 2, y + hh / 2, ww / 2 - 13); else if (Id == "stats") Bars(x + 17, y + 17, ww - 34, dt); else if (Id == "calendar") Month(x, y); else DrawMore(x, y, dt);
        if (!Editing) return;
        Stroke(x + 1, y + 1, ww - 2, hh - 2, Round_ - 1, Rgb(0x2F7CF6), 2); NextLayer();
        Badge("hide", x + 8, y + 8, "\uE738", Rgb(0xEF4B4B), Remove); Badge("done", x + ww - 8, y + 8, "\uE73E", Rgb(0x2F7CF6), () => Edit(false));
    }
    void Badge(string id, float cx, float cy, string s, Color4 c, Action act) { Dot(cx, cy, Hot == id ? 14 : 12.5f, c); Sym(s, cx, cy, 11, White(), 700); Area(id, cx - 15, cy - 15, 30, 30, act).Right = Menu; }
    void Remove() { Config.I.Widgets.Remove(Id); if (Config.I.Widgets.Count == 0) Edit(false); Config.Changed(); }
    bool? dark; float Round_ => Math.Min(Math.Min(ww, hh) / 2, 30 * Styles.Of("widgets").Round); bool Lit => dark ?? Theme.Light;
    static readonly string[] roman = { "XII", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI" };
    static readonly string[] digits = { "###|#.#|#.#|#.#|###", ".#.|##.|.#.|.#.|###", "###|..#|###|#..|###", "###|..#|.##|..#|###", "#.#|#.#|###|..#|..#", "###|#..|###|..#|###", "###|#..|###|#.#|###", "###|..#|..#|.#.|.#.", "###|#.#|###|#.#|###", "###|#.#|###|..#|###" };
    void Dial(float cx, float cy, float r)
    {
        string face = Config.I.ClockFace; var now = Now; int hour = Config.I.Clock24 ? now.Hour : (now.Hour + 11) % 12 + 1; string hh_ = Config.I.Clock24 ? hour.ToString("00") : hour.ToString(), mm_ = now.Minute.ToString("00"); var hot = Paint_ is { Ink: >= 0 } ? Fg : Rgb(0xFF9F0A);
        if (face == "Digital") { Text(hh_, cx - 70, cy - 61, 140, 66, 60, Fg, 650, 1); Text(mm_, cx - 70, cy - 5, 140, 66, 60, Soft(.55f), 650, 1); return; }
        if (face == "Dotted")
        {
            const float c = 10.4f; void Row(string s, float y0, Color4 k) { float x0 = cx - (s.Length * 4 - 1) * c / 2; foreach (var ch in s) { var rows = digits[ch - '0'].Split('|'); for (int j = 0; j < 5; j++) for (int i = 0; i < 3; i++) Dot(x0 + (i + .5f) * c, y0 + (j + .5f) * c, c * .42f, rows[j][i] == '#' ? k : Soft(.09f)); x0 += 4 * c; } }
            Row(hour.ToString("00"), cy - 5 * c - 6, Fg); Row(mm_, cy + 6, hot); return;
        }
        if (face == "Rings")
        {
            void Arc(float q, float part, float w, Color4 k) { int n = (int)(q * 2.2f), lit = (int)MathF.Round(n * part); for (int i = 0; i < n; i++) { float an = i * MathF.Tau / n; Dot(cx + q * MathF.Sin(an), cy - q * MathF.Cos(an), w, i <= lit && part > 0 ? k : Soft(.12f)); } }
            Arc(r - 4, now.Minute / 60f, 3.4f, hot); Arc(r - 16, (now.Hour % 12 + now.Minute / 60f) / 12, 3.4f, Fg); Text(hh_ + ":" + mm_, cx - 50, cy - 16, 100, 32, 23, Fg, 650, 1); return;
        }
        var dc = Gpu.Dc; var old = dc.Transform; Dot(cx, cy, r, Paint_ != null ? Soft(.09f) : Lit ? White(.30f) : Black(.16f)); void Turn(float deg) => dc.Transform = Matrix3x2.CreateRotation(deg * MathF.PI / 180, new Vector2(cx, cy)) * old;
        if (face == "Minimal") for (int i = 0; i < 4; i++) { Turn(i * 90); Fill(cx - 1.5f, cy - r + 7, 3, 11, 1.5f, Soft(.9f)); } else for (int i = 0; i < 60; i++) { Turn(i * 6); bool big = i % 5 == 0; Fill(cx - (big ? 1.2f : .5f), cy - r + 4, big ? 2.4f : 1, big ? 8 : 4, big ? 1.2f : .5f, new Color4(Fg.R, Fg.G, Fg.B, big ? .9f : .34f)); }
        dc.Transform = old; if (face != "Minimal") for (int i = 1; i <= 12; i++) { float an = i * MathF.PI / 6, q = r - 21; Text(face == "Roman" ? roman[i % 12] : i.ToString(), cx + q * MathF.Sin(an) - 14, cy - q * MathF.Cos(an) - 10.5f, 28, 20, face == "Roman" ? 10.5f : 12.5f, Fg, 600, 1); }
        var t = now; float m = t.Minute, h = t.Hour % 12 + m / 60; void Hand(float deg, float len, float w, Color4 c) { Turn(deg); Fill(cx - w / 2, cy - len, w, len + 9, w / 2, c); }
        Hand(h * 30, r * .50f, 5.4f, Fg); Hand(m * 6, r * .76f, 3.8f, Fg); dc.Transform = old; Dot(cx, cy, 5, Rgb(0xFF9F0A)); Dot(cx, cy, 2, Black(.75f));
    }
    void Bars(float x, float y, float w, float dt)
    {
        s1.To = cpu; s2.To = mem; s3.To = disk; Ease(s1, dt); Ease(s2, dt); Ease(s3, dt); int k = 0;
        foreach (var (n, v, s, c) in new[] { ("Processor", cpu, s1, 0x4AA8FF), ("Memory", mem, s2, 0x7ED957), ("Storage", disk, s3, 0xFFB340) }) { float at = y + k++ * 44; Text(n, x, at - 2, w - 38, 20, 12.5f, Fg2, 500); Text($"{v * 100:0}%", x + w - 50, at - 2, 50, 20, 13, Fg, 650, 2); Fill(x, at + 21, w, 7, 3.5f, Soft(.15f)); Fill(x, at + 21, Math.Max(7, w * Math.Clamp(s.V, 0, 1)), 7, 3.5f, Styles.Of("widgets").Colour >= 0 && Paint_ is not { Back: >= 0 } ? Fg : Rgb(c)); }
    }
    void Month(float x, float y)
    {
        var t = Now.Date; var cu = L.Culture; int first = (int)cu.DateTimeFormat.FirstDayOfWeek; bool dyed = Styles.Of("widgets").Colour >= 0 && Paint_ is not { Back: >= 0 }; var red = Rgb(0xFF5A52); string month = t.ToString("MMMM", cu);
        Text(t.ToString("dddd", cu).ToUpper(cu), x + 20, y + 20, 104, 18, 11.5f, dyed ? Fg : red, 700); Text(t.Day.ToString(), x + 18, y + 38, 104, 62, 54, Fg, 350); Text(month, x + 20, y + 106, 104, 20, 14, Fg, 600); Text(t.Year.ToString(), x + 20, y + 124, 104, 18, 12, Fg2);
        float gx = x + 134, gy = y + 15, cw = 26.4f; var start = new DateTime(t.Year, t.Month, 1); int lead = ((int)start.DayOfWeek - first + 7) % 7, n = DateTime.DaysInMonth(t.Year, t.Month), rows = (lead + n + 6) / 7; float ch = (164 - 30 - 17) / (float)rows;
        for (int i = 0; i < 7; i++) Text(cu.DateTimeFormat.AbbreviatedDayNames[(first + i) % 7][..1].ToUpper(cu), gx + i * cw, gy - 1, cw, 16, 10.5f, Fg2, 650, 1);
        for (int d = 1; d <= n; d++) { int at = lead + d - 1; float cx = gx + at % 7 * cw + cw / 2, cy = gy + 17 + at / 7 * ch + ch / 2; bool today = d == t.Day; if (today) Dot(cx, cy, Math.Min(ch, cw) / 2 + .5f, red); Text(d.ToString(), cx - 15, cy - 10.5f, 30, 20, 11.5f, today ? White() : (at + first) % 7 is 0 or 6 ? Fg2 : Fg, today ? 700 : 500, 1); }
    }

    // ---------- moving and hiding ----------

    void Drag() { var p = Cursor; held ??= (p.X - X, p.Y - Y); var m = D.Mon; int step = Math.Max(1, (int)(8 * S)), pad = (int)(Pad * S), nx = p.X - held.Value.x + pad - m.L, ny = p.Y - held.Value.y + pad - m.T; nx = Math.Clamp((nx + step / 2) / step * step, 4, m.W - (int)(ww * S) - 4); ny = Math.Clamp((ny + step / 2) / step * step, 4, m.H - (int)(hh * S) - 4); if (nx - pad + m.L != X || ny - pad + m.T != Y) Place(nx - pad + m.L, ny - pad + m.T, W, H); }
    void Drop() { held = null; Config.I.WidgetSpots[Id] = new[] { (Box.L - D.Mon.L) / S, (Box.T - D.Mon.T) / S }; Config.Save(); }
    void Menu() { N.GetCursorPos(out var p); var m = new List<MenuItem>(); MoreMenu(m); m.AddRange(new MenuItem[] { new(Editing ? "Done editing" : "Edit widgets", () => Edit(!Editing)), new("Hide this widget", Remove), new("Put widgets back in the corner", () => { Config.I.WidgetSpots.Clear(); Config.Save(); foreach (var w in App.Widgets) w.Settle(); }), MenuItem.Line, new("Widget Settings…", () => App.OpenSettings("Widgets")) }); App.Popup.Open(this, m, p.X, p.Y, false); }
}
