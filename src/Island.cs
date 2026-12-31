using System.Text.RegularExpressions;
using Vortice.Mathematics;

namespace Flipside;

/// <summary>One countdown at a time. It's kept in the settings file, so it survives Flipside restarting.</summary>
public static class Countdown
{
    public static bool On => Config.I.TimerEnd != 0; public static bool Ringing; static System.Media.SoundPlayer bell;
    static long Now => Film.On ? TimeSpan.TicksPerMillisecond * Clock.Now : DateTime.UtcNow.Ticks;
    public static TimeSpan Left => TimeSpan.FromTicks(Math.Max(0, Config.I.TimerEnd - Now));
    public static float Part => Config.I.TimerLength <= 0 ? 0 : (float)Math.Clamp(Left.TotalSeconds / Config.I.TimerLength, 0, 1);
    public static string Text(TimeSpan t) { t = TimeSpan.FromSeconds(Math.Ceiling(t.TotalSeconds)); return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}"; }
    public static void Start(TimeSpan t) { Quiet(); Config.I.TimerLength = t.TotalSeconds; Config.I.TimerEnd = Now + t.Ticks; Config.Save(); App.Island?.Look(1800); Tips.Did("timer"); }
    public static void Add(TimeSpan t) { if (!On) return; Config.I.TimerEnd += t.Ticks; Config.I.TimerLength += t.TotalSeconds; Config.Save(); }
    public static void Stop() { Quiet(); Config.I.TimerEnd = 0; Config.Save(); }
    static void Quiet() { Ringing = false; try { bell?.Stop(); } catch { } bell = null; }
    /// <summary>Rings once the time is up, for half a minute at most.</summary>
    public static void Check()
    {
        if (!On || Ringing || Left > TimeSpan.Zero) return; Ringing = true; if (Film.On) return; long end = Config.I.TimerEnd;
        try { var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm01.wav"); if (File.Exists(f)) { bell = new System.Media.SoundPlayer(f); bell.PlayLooping(); } else System.Media.SystemSounds.Exclamation.Play(); } catch (Exception e) { Log.Write("timer sound: " + e.Message); }
        Ui.After(30000, () => { if (Ringing && Config.I.TimerEnd == end) Stop(); });
    }
    /// <summary>Understands "timer 5", "10 min timer", "timer 1h 30m" and "timer 90 seconds".</summary>
    public static TimeSpan? Read(string s)
    {
        s = s.ToLowerInvariant(); if (!Regex.IsMatch(s, @"\b(timer|countdown)\b")) return null; double sec = 0; var rest = Regex.Replace(s, @"\b(set|start|a|an|for|timer|countdown|and)\b", " ").Trim(); if (rest.Length == 0) return null;
        var m = Regex.Matches(rest, @"(\d+(?:\.\d+)?)\s*(hours?|hrs?|hr|h|minutes?|mins?|min|m|seconds?|secs?|sec|s)?(?![a-z])"); if (m.Count == 0 || Regex.Replace(rest, @"(\d+(?:\.\d+)?)\s*(hours?|hrs?|hr|h|minutes?|mins?|min|m|seconds?|secs?|sec|s)?(?![a-z])", "").Trim().Length > 0) return null;
        foreach (Match k in m) { double n = double.Parse(k.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture); sec += k.Groups[2].Value switch { "" => n * 60, var u when u[0] == 'h' => n * 3600, var u when u[0] == 's' => n, _ => n * 60 }; }
        return sec is >= 1 and <= 86400 ? TimeSpan.FromSeconds(sec) : null;
    }
    public static string Say(TimeSpan t) { var l = new List<string>(); void P(int n, string w) { if (n > 0) l.Add($"{n} {w}{(n == 1 ? "" : "s")}"); } P((int)t.TotalHours, "hour"); P(t.Minutes, "minute"); P(t.Seconds, "second"); return string.Join(" ", l); }
}

/// <summary>The small pill at the top of the screen. It comes out for music, volume and timers, and opens up under the mouse.</summary>
public partial class Island : Surface
{
    const float WW = 460, HH = 348, Small = 25; readonly Spring w = new(60, 340, 27), h = new(Small, 340, 27), card = new(0, 300, 32), loud = new(0, 420, 38), here = new(0, 340, 30), level = new(0, 420, 40), sung = new(0, 150, 24), tall = new(0, 260, 30);
    long volUntil, lookUntil, playedAt, hoverAt; float lastLevel = -1; bool lastMute; string lastTitle; long born = Clock.Now; bool ticking; readonly float[] bars = new float[5]; float? seek;
    public Island() : base("Flipside Island", Gpu.Main.Mon.L + (Gpu.Main.Mon.W - (int)(WW * Gpu.Main.Scale)) / 2, Gpu.Main.Mon.T, (int)(WW * Gpu.Main.Scale), (int)(HH * Gpu.Main.Scale)) { Ui.Every(100, Watch); }
    public override bool UsesBackdrop => card.V > .05f;
    protected override bool ClosesSoftly => true; protected override bool Closed => here.V < .03f; protected override void BeginClose() => here.To = 0;

    /// <summary>For the test bench: whether this spot on the screen is on the pill itself.</summary>
    public bool Under(float x, float y) => MathF.Abs(x - X - W / 2f) < w.V * S / 2 + 6 && y - Y < (h.V + 8) * S;
    static bool Music => Config.I.Island && Media.Any && !string.IsNullOrEmpty(Media.Title);
    static bool Met => Gadgets.Now != null && Config.I.Island && !Countdown.Ringing; bool Loud => Clock.Now < volUntil && !Met; bool Song => Music && (Media.Playing || Clock.Now - playedAt < 8000 || Visible && Inside);
    bool Open => Countdown.Ringing || Met || !Loud && (Song || Countdown.On) && (Clock.Now < lookUntil || Inside && Clock.Now - hoverAt > 90 || App.Popup.Visible && App.Popup.Owner == this);
    /// <summary>Opens up for a moment by itself, for a new song or a timer that was just set.</summary>
    public void Look(int ms) { lookUntil = Clock.Now + ms; volUntil = 0; Watch(); }
    public void ShowVolume() { bright = -1; volUntil = Clock.Now + 1600; Watch(); }
    float bright = -1; public void ShowBrightness(float v) { if (!Config.I.Island || App.Control.Visible) return; bright = v; volUntil = Clock.Now + 1600; Dirty = true; Watch(); }
    /// <summary>True while the Island is there to show the volume, so the volume keys can be left to Flipside.</summary>
    public static volatile bool Takes;

    static bool Tapped(int k) => (N.GetAsyncKeyState(k) & 0x8001) != 0;
    void Watch()
    {
        Takes = Config.I.Island && !Film.On && !Apps.Fullscreen && App.Welcoming != 1 && Sound.Ready && !Met;
        if (!Film.On && (Tapped(0xAD) | Tapped(0xAE) | Tapped(0xAF))) { Sound.Soon(); bright = -1; if (Config.I.Island) volUntil = Clock.Now + 1600; }
        Countdown.Check(); Lyrics.Check(); if (Media.Playing) playedAt = Clock.Now; bool settled = Clock.Now - born > 3000 || Film.On;
        if (MathF.Abs(Sound.Level - lastLevel) > .004f || Sound.Muted != lastMute) { if (lastLevel >= 0 && settled && Config.I.Island && !App.Control.Visible) { bright = -1; volUntil = Clock.Now + 1600; } lastLevel = Sound.Level; lastMute = Sound.Muted; }
        if (Media.Title != lastTitle) { lastTitle = Media.Title; if (settled && Music && Media.Playing) lookUntil = Clock.Now + 2600; }
        if (!Inside) hoverAt = Clock.Now;
        bool want = (Loud || Met || Song || Countdown.On) && !Apps.Fullscreen && App.Welcoming != 1;
        if (want && !Visible) { if (!Closing) { w.Snap(60); h.Snap(Small); card.Snap(0); loud.Snap(Loud ? 1 : 0); level.Snap(Sound.Level); } here.To = 1; Show(); } else if (!want && Visible) Hide();
        if (!Visible) return; if ((card.To > .5f) != Open || gad.To > .5f != Met || (loud.To > .5f) != Loud) Dirty = true; Tick();
    }
    /// <summary>Keeps the little bars dancing and the seconds counting, and only while something is showing.</summary>
    void Tick()
    {
        if (ticking || !Visible || !(Media.Playing && Music || Countdown.On)) return; ticking = true; bool fast = Media.Playing && Music && !Loud; if (fast) Beat.Want();
        Ui.After(fast ? card.V > .5f ? 33 : 60 : 250, () => { ticking = false; if (!Visible) return; Dirty = true; Tick(); });
    }

    protected override void Draw(float dt)
    {
        bool big = Open, song = Song, timer = Countdown.On, vol = Loud && !Countdown.Ringing; card.To = big ? 1 : 0; loud.To = vol ? 1 : 0; level.To = bright >= 0 ? bright : Sound.Muted ? 0 : Sound.Level; if (!Closing) here.To = 1;
        string time = timer ? Countdown.Text(Countdown.Left) : null, title = Media.Title ?? "", line = song && !timer && Media.Playing ? Lyrics.Line : null, show = line ?? title; bool full = big && song && !Met && (Inside || seek != null) && !Countdown.Ringing; var (at, len) = full || Closing ? Media.Where() : (0, 0); bool words = Config.I.Lyrics;
        float name = Math.Min(Measure(show, 12.5f, 600), line != null ? 300 : 150), tw = timer ? Measure(time.Length > 5 ? "0:00:00" : "00:00", 12.5f, 650) : 0;
        float small = vol ? 214 : song ? 32 + name + (timer ? tw + 22 : 34) : timer ? tw + 42 : w.To, songH = !full ? 84 : 92 + (len > 0 ? 28 : 0) + 44 + (words ? 100 : 0), rows = (song ? songH : 0) + (timer && !Countdown.Ringing ? 58 : 0);
        if (Countdown.Ringing) { w.To = 330; h.To = 66; } else if (Met) { w.To = 330; h.To = 76; } else if (big && rows > 0) { w.To = full ? 384 : 350; h.To = rows; } else { w.To = small; h.To = Small; }
        Ease(w, dt); Ease(h, dt); Ease(card, dt); Ease(loud, dt); Ease(here, dt); Ease(level, dt); tall.To = full ? 1 : 0; if (card.V < .1f) tall.Snap(tall.To); else Ease(tall, dt); Hear(dt); gad.To = Met || Closing && gad.V > .5f ? 1 : 0; Ease(gad, dt);
        float p = Math.Clamp(here.V, 0, 1.2f), ww = Math.Max(20, w.V * (.35f + .65f * p)), hh = Math.Max(12, h.V * (.6f + .4f * p)), x = (WW - ww) / 2, y = 2.5f + 4 * Math.Clamp(card.V, 0, 1) - (1 - Math.Min(p, 1)) * 16, r = Math.Min(hh / 2, 12.5f + 13 * Math.Clamp(card.V, 0, 1));
        A = Math.Clamp(p * 1.5f, 0, 1); var g = MakeGlass(x, y, ww, hh, r); g.Tint = new Color4(.03f, .033f, .042f, .86f - .16f * Math.Clamp(card.V, 0, 1)); g.Blur = 14; g.Auto = 0; g.Rim = .8f; g.ShadowA = .10f + .14f * card.V; g.ShadowS = 10 + 8 * card.V; string how = Styles.Style("island"); int dye = Styles.Of("island").Colour; if (how == "Cover") dye = Media.Any ? Media.Tone : dye >= 0 ? dye : 0x3A3D46;
        if (how == "Black") { g.Tint = Black(1); g.Bend = 0; g.Fringe = 0; g.Rim = .25f; } else if (how == "Glass") { g.Tint = new Color4(.05f, .055f, .07f, .34f + .16f * Math.Clamp(card.V, 0, 1)); g.Auto = .35f; g.Blur = 9; }
        if (dye >= 0) { var q = Rgb(dye); float lum = q.R * .299f + q.G * .587f + q.B * .114f, dim = Math.Min(1, .40f / Math.Max(.05f, lum)); g.Tint = new Color4(q.R * dim, q.G * dim, q.B * dim, how == "Glass" ? .55f : how == "Black" ? 1 : .88f); g.Auto = 0; } // dark enough for white words
        Add(g); NextLayer();
        int Px(float v) => (int)(v * S); Region(new RECT(Px(x - 16 - 12 * Math.Clamp(card.V, 0, 1)), 0, Px(x + ww + 16 + 12 * Math.Clamp(card.V, 0, 1)), Px(y + hh + 26 * Math.Clamp(card.V, 0, 1) + 6)));
        if (!Closing) { var back = Area("bg", x, y, ww, hh); back.Right = Menu; back.Wheel = d => { Sound.Set(Sound.Level + Math.Sign(d) * .02f); ShowVolume(); }; }
        Gpu.Dc.PushAxisAlignedClip(new Vortice.RawRectF(x, y, x + ww, y + hh), Vortice.Direct2D1.AntialiasMode.PerPrimitive);
        float a0 = A, cd = Math.Clamp(card.V, 0, 1), ld = Math.Clamp(loud.V, 0, 1); var c = White(.96f); var c2 = White(.60f); float my = y + Small / 2;
        if (gad.V > .01f && Gadgets.Last is { } met) { A = a0 * Math.Clamp(gad.V * 2 - 1, 0, 1) * cd; if (A > .01f) DrawGadget(met, x, y, ww, hh, dt); a0 *= Math.Clamp(1 - gad.V * 2, 0, 1); }

        A = a0 * Math.Clamp(1 - cd * 2, 0, 1) * Math.Clamp(1 - ld * 2, 0, 1); if (A > .01f)
        {
            if (song)
            {
                Cover(x + 4.5f, y + 4.5f, 16, 5); Text(show, x + 27, y - .5f, name + 2, Small, 12.5f, c, 600);
                if (timer) Text(time, x + ww - tw - 12, y - .5f, tw + 4, Small, 12.5f, Rgb(0xFFB340), 650, 2); else Wave(x + ww - 17, my, 1);
            }
            else if (timer) { Sym("\uE916", x + 16, my, 13, Rgb(0xFFB340)); Text(time, x + 25, y - .5f, ww - 37, Small, 12.5f, c, 650, 2); }
        }
        A = a0 * Math.Clamp(ld * 2 - 1, 0, 1); if (A > .01f)
        {
            Sym(bright >= 0 ? "\uE706" : Sound.Muted || Sound.Level <= .001f ? "\uE74F" : Sound.Level < .34f ? "\uE993" : Sound.Level < .67f ? "\uE994" : "\uE995", x + 17, my, 14, c);
            float bx = x + 32, bw = ww - 76; Fill(bx, my - 2.5f, bw, 5, 2.5f, White(.22f)); Fill(bx, my - 2.5f, Math.Max(5, bw * Math.Clamp(level.V, 0, 1)), 5, 2.5f, c); Text($"{MathF.Round((bright >= 0 ? bright : Sound.Muted ? 0 : Sound.Level) * 100)}%", x + ww - 46, y - .5f, 36, Small, 12, c2, 600, 2);
        }
        A = a0 * Math.Clamp(cd * 2 - 1, 0, 1); if (A > .01f)
        {
            float cy = y;
            if (Countdown.Ringing)
            {
                Sym("\uE916", x + 34, y + 33, 24, Rgb(0xFFB340)); Text("Time's up", x + 62, y + 12, 130, 22, 15, c, 650); Text(Countdown.Say(TimeSpan.FromSeconds(Config.I.TimerLength)), x + 62, y + 32, 120, 20, 12.5f, c2);
                Btn("again", "Again", x + ww - 146, y + 18, 60, White(.16f), c, () => Countdown.Start(TimeSpan.FromSeconds(Config.I.TimerLength))); Btn("stop", "Stop", x + ww - 78, y + 18, 60, Rgb(0xFF9F0A), Black(.9f), Countdown.Stop);
            }
            else
            {
                if (song && tall.V > .5f) { A *= Math.Clamp(tall.V * 2 - 1, 0, 1); Player(x, cy, ww, title, at, len, words, dt); A = a0 * Math.Clamp(cd * 2 - 1, 0, 1); cy += songH; }
                else if (song)
                {
                    A *= Math.Clamp(1 - tall.V * 2, 0, 1); Cover(x + 13, cy + 13, 58, 12); float bx = x + ww - 74; L.Raw = true; Text(title, x + 84, cy + 20, bx - x - 128, 22, 14.5f, c, 650); Text(Media.Artist ?? "", x + 84, cy + 41, bx - x - 128, 20, 12.5f, c2); L.Raw = false;
                    void B(string id, string s, float at, float size, Action act) { if (Hot == id) Dot(at, cy + 42, 16, White(.14f)); Sym(s, at, cy + 42, size, c); Area(id, at - 17, cy + 24, 34, 36, act); }
                    B("prev", "\uEB9E", bx - 18, 16, Media.Prev); B("play", Media.Playing ? "\uF8AE" : "\uF5B0", bx + 18, 20, Media.Toggle); B("next", "\uEB9D", bx + 53, 16, Media.Next); A = a0 * Math.Clamp(cd * 2 - 1, 0, 1); cy += songH;
                }
                if (timer)
                {
                    if (song) Line(x + 14, cy, x + ww - 14, cy, White(.12f)); Text(time, x + 17, cy + 9, 110, 30, 22, c, 650); float bw = ww - 34; Fill(x + 17, cy + 44, bw, 4, 2, White(.18f)); Fill(x + 17, cy + 44, Math.Max(4, bw * Countdown.Part), 4, 2, Rgb(0xFFB340));
                    Btn("more", "+1 min", x + ww - 146, cy + 9, 66, White(.16f), c, () => Countdown.Add(TimeSpan.FromMinutes(1))); Btn("stop", "Stop", x + ww - 74, cy + 9, 58, White(.16f), c, Countdown.Stop);
                }
            }
        }
        A = a0; Gpu.Dc.PopAxisAlignedClip();
    }
    void Btn(string id, string s, float x, float y, float w, Color4 back, Color4 ink, Action act) { Fill(x, y, w, 29, 14.5f, back); if (Hot == id) Fill(x, y, w, 29, 14.5f, White(.12f)); Text(s, x, y - .5f, w, 29, 12.5f, ink, 600, 1); Area(id, x, y, w, 29, act); }
    void Cover(float x, float y, float s, float r) { Fill(x, y, s, s, r, White(.16f)); if (Media.Art != null) RoundImage(Media.Art, x, y, s, s, r); else Sym("\uE8D6", x + s / 2, y + s / 2, s * .52f, White(.85f)); }
    /// <summary>Five little bars that follow the real sound: bass in the middle, treble at the ends.</summary>
    void Hear(float dt) { for (int i = 0; i < 5; i++) { int b = i switch { 0 => 21, 1 => 11, 2 => 3, 3 => 7, _ => 16 }; float v = Media.Playing ? Math.Max(Beat.Bands[b], Math.Max(Beat.Bands[b - 1], Beat.Bands[b + 1])) : 0; bars[i] += (v - bars[i]) * (1 - MathF.Exp(-dt * 26)); } }
    static Color4 Tone => Rgb(Config.I.MusicColour >= 0 ? Config.I.MusicColour : Media.Tone);
    void Wave(float x, float y, float s) { for (int i = 0; i < 5; i++) { float h = (3 + 11 * Math.Clamp(bars[i], 0, 1)) * s; Fill(x + (-9 + i * 4.1f) * s, y - h / 2, 2.5f * s, h, 1.25f * s, Tone); } }
    static string Clock_(double s) { int t = (int)Math.Max(0, s); return $"{t / 60}:{t % 60:00}"; }
    /// <summary>The whole player: cover, where you are in the song, the buttons and the words.</summary>
    void Player(float x, float y, float ww, string title, double at, double len, bool words, float dt)
    {
        var c = White(.96f); var c2 = White(.60f); Cover(x + 15, y + 15, 66, 14); L.Raw = true; Text(title, x + 95, y + 24, ww - 150, 24, 16, c, 650); Text(string.IsNullOrEmpty(Media.Album) || Media.Album == title ? Media.Artist ?? "" : $"{Media.Artist} · {Media.Album}", x + 95, y + 47, ww - 150, 22, 13, c2); L.Raw = false; Wave(x + ww - 32, y + 47, 1.5f); float cy = y + 92;
        if (len > 0)
        {
            float bx = x + 56, bw = ww - 112, part = seek ?? (float)Math.Clamp(at / len, 0, 1); bool hot = Hot == "slideseek" || seek != null; float th = hot ? 7 : 5; Text(Clock_(part * len), x + 12, cy + 1, 38, 18, 11.5f, c2, 550, 2); Text("-" + Clock_(len - part * len), x + ww - 50, cy + 1, 40, 18, 11.5f, c2, 550);
            Fill(bx, cy + 10 - th / 2, bw, th, th / 2, White(.20f)); Fill(bx, cy + 10 - th / 2, Math.Max(th, bw * part), th, th / 2, White(.92f)); if (hot) Dot(bx + bw * part, cy + 10, 6.5f, White());
            var a = Area("slideseek", bx - 6, cy - 2, bw + 12, 24); a.Drag = (mx, _) => { seek = Math.Clamp((mx - bx) / bw, 0, 1); }; a.Click = a.Drop = () => { if (seek is { } q) Media.Seek(q * len); Ui.After(350, () => { seek = null; Dirty = true; }); }; cy += 28;
        }
        else seek = null;
        void B(string id, string s, float ax, float size, Action act) { if (Hot == id) Dot(ax, cy + 18, 18, White(.13f)); Sym(s, ax, cy + 18, size, c); Area(id, ax - 20, cy - 1, 40, 38, act); }
        float mid = x + ww / 2; B("prev", "\uEB9E", mid - 58, 18, Media.Prev); B("play", Media.Playing ? "\uF8AE" : "\uF5B0", mid, 24, Media.Toggle); B("next", "\uEB9D", mid + 58, 18, Media.Next);
        float lw = Measure("Lyrics", 12, 600) + 22; Fill(x + ww - lw - 14, cy + 6, lw, 24, 12, words ? White(.92f) : Hot == "words" ? White(.24f) : White(.13f)); Text("Lyrics", x + ww - lw - 14, cy + 5.5f, lw, 24, 12, words ? Black(.88f) : c, 600, 1); Area("words", x + ww - lw - 14, cy + 2, lw, 32, () => Lyrics.Switch(!Config.I.Lyrics)); cy += 44;
        if (!words) return; Line(x + 16, cy, x + ww - 16, cy, White(.10f)); if (Lyrics.Now != Lyrics.Step.Timed || len <= 0) { Text(Lyrics.Now == Lyrics.Step.Timed ? "This player doesn't say where it is in the song" : Lyrics.Say, x + 16, cy + 36, ww - 32, 24, 13.5f, c2, 500, 1); return; }
        Words(x + 18, cy + 5, ww - 36, 92, at, 27, 15.5f, dt, sung, 1);
    }
    void Words(float x, float y, float w_, float h_, double at, float row, float size, float dt, Spring s, int align) { int i = Lyrics.At(at); if (MathF.Abs(s.V - i) > 4) s.Snap(i); s.To = i; Ease(s, dt); LyricLines(x, y, w_, h_, s.V, i, row, size, align); }
    void Menu()
    {
        N.GetCursorPos(out var p); var m = new List<MenuItem>(); if (Countdown.On) m.Add(new("Stop the timer", Countdown.Stop)); if (Music) { m.Add(new("Lyrics", () => Lyrics.Switch(!Config.I.Lyrics)) { Check = Config.I.Lyrics }); m.Add(new("Big words on the desktop…", () => App.OpenSettings("Lyrics"))); m.Add(new("Music wallpapers…", () => App.Picker.Open("Music"))); m.Add(MenuItem.Line); } m.Add(new("Hide the Island", () => { Config.I.Island = false; Config.Changed(); })); m.Add(MenuItem.Line); m.Add(new("Island Settings…", () => App.OpenSettings("Island"))); App.Popup.Open(this, m, p.X, p.Y + 8, false);
    }
}
