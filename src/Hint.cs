using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace Flipside;

/// <summary>One thing Flipside can point out: where to find it, what to say, and how to tell it has been used already.</summary>
public class Tip
{
    public string Id, Sym, Head, Say, Do = "Try it", Spot = "logo", Page; public Action Act; public Func<bool> Used, Fits;
    /// <summary>Takes people there.</summary>
    public void Go() { if (Page != null) App.OpenSettings(Page); else Act?.Invoke(); }
    public bool Tried => Config.I.Tried.Contains(Id) || Used?.Invoke() == true;
}

/// <summary>Everything worth pointing out, in the order it's brought up. The same list is on the Tips page in Settings.</summary>
public static class Tips
{
    public static readonly Tip[] All =
    {
        new() { Id = "wallpapers", Sym = "\uE91B", Head = "Wallpapers that move", Say = "Twenty of them, and some dance to your music.", Do = "Pick one", Act = () => App.Picker.Open() },
        new() { Id = "search", Sym = "\uE721", Spot = "search", Head = "Search everything", Say = "Tap the Windows key and start typing. Apps, files and settings all turn up.", Act = () => App.Search.Toggle() },
        new() { Id = "peek", Sym = "\uE7F4", Spot = "dock", Head = "Peek at open windows", Say = "Rest your mouse on an app in the dock to see its windows live.", Do = null, Fits = () => Config.I.DockOn && Config.I.Previews },
        new() { Id = "control", Sym = "\uE9E9", Spot = "cc", Head = "Wi-Fi, sound and brightness", Say = "They're all behind this button, with dark mode and screenshots.", Do = "Open it", Act = () => App.Bar.OpenControl() },
        new() { Id = "setups", Sym = "\uE771", Head = "A whole new look in one click", Say = "A setup changes the wallpaper, icons, dock and widgets together.", Do = "See them", Page = "Setups" },
        new() { Id = "timer", Sym = "\uE916", Spot = "search", Head = "Set a timer by typing", Say = "Open search and type “timer 10” for ten minutes.", Act = () => App.Search.Demo("timer 10") },
        new() { Id = "widgets", Sym = "\uE809", Head = "Put a clock on your desktop", Say = "Or a calendar, a photo, your PC's stats, or one you make yourself.", Do = "Choose widgets", Page = "Widgets", Used = () => Config.I.Widgets.Count > 0 },
        new() { Id = "folder", Sym = "\uE8B7", Spot = "dock", Head = "Make a folder in the dock", Say = "Drag one app onto another and hold it there for a moment.", Do = null, Used = () => Config.I.Pins?.Any(p => p.Items != null) == true, Fits = () => Config.I.DockOn },
        new() { Id = "styles", Sym = "\uE790", Head = "Change every part", Say = "Icons, dock, top bar, clock and font each have their own styles.", Do = "Open Styles", Page = "Styles", Used = () => Config.I.Looks.Count > 0 || Config.I.IconStyle != "Transparent" || Config.I.Font != "Normal" || Config.I.ClockFace != "Classic" },
        new() { Id = "volume", Sym = "\uE995", Spot = "vol", Head = "Scroll to change the volume", Say = "Put your mouse on the speaker and turn the wheel. Right-click mutes it.", Do = null },
        new() { Id = "corners", Sym = "\uE7C4", Head = "Hot corners", Say = "Push your mouse into a corner of the screen to make something happen.", Do = "Set one up", Act = CornerTour.Open, Used = () => Config.I.Corners.Any(c => c != "Nothing") },
        new() { Id = "copied", Sym = "\uE77F", Spot = "search", Head = "Find what you copied earlier", Say = "Search looks through the things you've copied too.", Act = () => App.Search.Toggle("Clipboard"), Fits = () => Config.I.SearchClipboard },
        new() { Id = "awake", Sym = "\uEC32", Spot = "cc", Head = "Keep your PC awake", Say = "Turn on Keep Awake for a long download, and it won't go to sleep.", Do = "Show me", Act = () => App.Bar.OpenControl() },
        new() { Id = "side", Sym = "\uE90E", Spot = "dock", Head = "The dock can go on the side", Say = "Left or right leaves more room for tall windows.", Do = "Move it", Page = "Desktop & Dock", Used = () => Config.I.DockSide != "Bottom", Fits = () => Config.I.DockOn },
        new() { Id = "sums", Sym = "\uE8EF", Spot = "search", Head = "Do sums in search", Say = "Type something like 18*24 and press Enter to copy the answer.", Act = () => App.Search.Demo("18*24") },
        new() { Id = "lyrics", Sym = "\uE8D6", Head = "Sing along", Say = "The Island at the top can show the words in time with your music.", Do = "Turn on lyrics", Page = "Island", Used = () => Config.I.Lyrics, Fits = () => Config.I.Island },
        new() { Id = "bigwords", Sym = "\uE8D2", Head = "Lyrics all over your desktop", Say = "Big moving words, in time with your music. Five styles to pick from.", Do = "Pick a style", Page = "Lyrics", Used = () => Config.I.LyricLook != "Off" },
        new() { Id = "dockmenu", Sym = "\uE712", Spot = "dock", Head = "Right-click for more", Say = "Right-click anything in the dock to pin it, close it or open a new window.", Do = null, Fits = () => Config.I.DockOn },
        new() { Id = "ai", Sym = "\uE8BD", Spot = "ai", Head = "Ask an AI from the top bar", Say = "Connect the one you already use. Nothing is sent until you ask something.", Do = "Choose one", Page = "AI", Used = () => Config.I.Ai != "", Fits = () => Config.I.AiButton },
    };
    public static int Count => All.Count(t => t.Tried);
    /// <summary>Somebody used this, so it doesn't need pointing out any more.</summary>
    public static void Did(string id) => Ui.Post(() =>
    {
        if (Film.On || Config.I.Tried.Contains(id)) return; Config.I.Tried.Add(id); Config.Save(); if (App.Hint?.On == id) App.Hint.Done();
    });
    /// <summary>The next one that's new to them.</summary>
    public static Tip Next(string not = null) => All.FirstOrDefault(t => t.Id != not && !t.Tried && !Config.I.TipsSeen.Contains(t.Id) && t.Fits?.Invoke() != false);
}

/// <summary>A small glass note that points at something people haven't used yet. One a day at most, and each one only once.</summary>
public class Hint : Surface
{
    const float WW = 392, HH = 178, CX = 14, CW = 364, TX = 82; static readonly string[] Shown = { "blackhole", "paper", "tide", "marble", "petals" };
    readonly Spring here = new(0, 300, 28), fade = new(1, 60, 16); readonly ID2D1Bitmap1[] pics = new ID2D1Bitmap1[Shown.Length]; long born = Clock.Now, until; bool loading, test, turning; int at, before; Tip tip; float ch = 100;
    public Hint() : base("Flipside Hint", Gpu.Main.Mon.L, Gpu.Main.Mon.T, (int)(WW * Gpu.Main.Scale), (int)(HH * Gpu.Main.Scale)) { Ui.Every(300, Watch); }
    protected override bool ClosesSoftly => true; protected override bool Closed => here.V < .03f; protected override void BeginClose() => here.To = 0;

    /// <summary>What it's pointing at right now, "" for nothing.</summary>
    public string On => Visible && tip != null ? tip.Id : ""; public string Spot => Visible && tip != null ? tip.Spot : "";
    public void Done() { until = 0; if (Visible) { Hide(); App.RedrawAll(); } }
    public void Test(string a)
    {
        if (a == "state") { Log.Write($"hint visible {Visible} on [{On}] seen {Config.I.TipsSeen.Count} tried {string.Join(",", Tips.All.Where(t => t.Tried).Select(t => t.Id))}"); return; }
        if (a == "real") { test = false; if (Tips.Next() is { } r) Open(r, 25000); return; } if (a == "off") { test = false; Done(); return; } test = true; if (Visible) HideNow(); Open(Tips.All.FirstOrDefault(t => t.Id == a) ?? Tips.All[0], 25000);
    }

    static bool Calm => App.Welcoming == 0 && Config.I.Welcomed && !Apps.Fullscreen && !App.Popup.Visible && !App.Search.Visible && !App.Control.Visible && !App.Picker.Visible && App.Chat is not { Visible: true };
    void Watch()
    {
        if (Film.On) return; if (Inside) until = Math.Max(until, Clock.Now + 5000);
        if (Visible) { if (!Calm || Clock.Now > until) Done(); return; }
        // the first look comes a moment after Flipside starts, and never while somebody is away from the PC
        if (test || !Config.I.Tips || Closing) return; if (!Calm || !Config.I.MenuBar) { born = Clock.Now; return; }
        if (Clock.Now - born < 4000 || DateTime.UtcNow.Ticks < Config.I.NextTip || Lean.Still > 4000 || Tips.Next() is not { } t) return; Open(t, 25000);
    }
    void Open(Tip t, int ms)
    {
        tip = t; until = Clock.Now + ms; if (!test) { if (!Config.I.TipsSeen.Contains(t.Id)) Config.I.TipsSeen.Add(t.Id); Config.I.NextTip = DateTime.UtcNow.AddHours(20).Ticks; Config.Save(); }
        ch = 80 + Lines(L.T(t.Say)).Count * 17; Put(); if (t.Id == "wallpapers" && !loading) { loading = true; Task.Run(Load); } here.Snap(0); here.To = 1; if (!Visible) Show(); Dirty = true; App.RedrawAll(); Pulse(); if (t.Id == "wallpapers") Turn();
    }
    /// <summary>Next to the thing it's about: under that part of the top bar, or beside the dock.</summary>
    void Put()
    {
        var d = Gpu.Main; int w = (int)(WW * S), h = (int)(HH * S), x, y; var dock = App.Dock;
        if (tip.Spot == "dock" && dock is { Visible: true }) { var b = dock.Bounds; (x, y) = dock.Side switch { 1 => (b.R, (b.T + b.B - (int)((ch + 14) * S)) / 2), 2 => (b.L - w, (b.T + b.B - (int)((ch + 14) * S)) / 2), _ => ((b.L + b.R - w) / 2, b.T - (int)((ch + 24) * S)) }; }
        else { x = d.Mon.L + (int)((App.Bar.SpotOf(tip.Spot) - WW / 2) * S); y = d.Mon.T + (int)(MenuBar.BarH * S); }
        Place(Math.Clamp(x, d.Mon.L, d.Mon.R - w), y, w, h);
    }
    static List<string> Lines(string s)
    {
        var l = new List<string>(); string now = ""; foreach (var k in s.Split(' ')) { var more = now == "" ? k : now + " " + k; if (now != "" && Measure(more, 12.8f) > CW - TX - 16) { l.Add(now); now = k; } else now = more; }
        if (now != "") l.Add(now); return l;
    }
    /// <summary>Keeps the button it points at gently glowing.</summary>
    void Pulse() { if (!Visible) return; if (tip.Spot != "dock") App.Bar.Dirty = true; Ui.After(50, Pulse); }
    void Load()
    {
        for (int i = 0; i < Shown.Length; i++) try { var b = Live.Still(Shown[i], 288, 176); var px = new byte[288 * 176 * 4]; b.CopyPixels(px, 288 * 4, 0); lock (Gpu.Lock) pics[i] = Icons.Upload(px, 288, 176); if (i < 2) Ui.Post(() => Dirty = true); } catch (Exception e) { Log.Write("hint picture: " + e.Message); }
    }
    void Turn() { if (turning) return; turning = true; Ui.After(2400, () => { turning = false; if (On != "wallpapers") return; int n = (at + 1) % Shown.Length; if (pics[n] != null) { before = at; at = n; fade.Snap(0); fade.To = 1; Dirty = true; } Turn(); }); }

    protected override void Draw(float dt)
    {
        if (tip == null) return; if (!Closing) here.To = 1; Ease(here, dt); Ease(fade, dt); float p = Math.Clamp(here.V, 0, 1.1f); bool low = tip.Spot == "dock"; float cy = 7 + (1 - Math.Min(p, 1)) * (low ? 14 : -14); A = Math.Clamp(p * 1.3f, 0, 1);
        var g = MakeGlass(CX, cy, CW, ch, 20); g.Tint = new Color4(.05f, .053f, .066f, .80f); g.Blur = 18; g.Auto = 0; g.Rim = .8f; g.ShadowA = .24f; g.ShadowS = 14; if (low && App.Dock.Side == 0) g.TailS = 9; Add(g); NextLayer();
        if (!Closing) Area("bg", CX, cy, CW, ch, () => { });
        float a0 = A, px = CX + 12, py = cy + 14, pw = 56, ph = 44;
        if (tip.Id == "wallpapers" && pics[at] != null) { if (pics[before] != null && fade.V < .99f) RoundImage(pics[before], px, py, pw, ph, 11); A = a0 * Math.Clamp(fade.V, 0, 1); RoundImage(pics[at], px, py, pw, ph, 11); A = a0; }
        else { Fill(px, py, pw, ph, 12, White(.13f)); Sym(tip.Sym, px + pw / 2, py + ph / 2, 21, White(.95f)); }
        float x = CX + TX, y = cy + 11; Text(tip.Head, x, y, CW - TX - 38, 21, 14.2f, White(.98f), 650); y += 21; foreach (var l in Lines(L.T(tip.Say))) { Text(l, x, y, CW - TX - 8, 17, 12.8f, White(.74f)); y += 17; }
        y += 7; float bx = x; if (tip.Do != null) { float w = Measure(tip.Do, 12.8f, 600) + 26; Fill(bx, y, w, 27, 13.5f, White(Hot == "go" ? 1 : .92f)); Text(tip.Do, bx, y - .5f, w, 27, 12.8f, Black(.88f), 600, 1); if (!Closing) { var to = tip; Area("go", bx, y, w, 27, () => { Done(); to.Go(); }); } bx += w + 7; }
        string more = Tips.Next(tip.Id) != null ? "Another tip" : "Got it"; { float w = Measure(more, 12.8f, 500) + 24; Fill(bx, y, w, 27, 13.5f, White(Hot == "more" ? .22f : .13f)); Text(more, bx, y - .5f, w, 27, 12.8f, White(.92f), 500, 1); if (!Closing) Area("more", bx, y, w, 27, () => { var n = Tips.Next(tip.Id); if (n == null) Done(); else { HideNow(); Open(n, 40000); } }); }
        if (Hot == "x") Fill(CX + CW - 33, cy + 10, 24, 24, 12, White(.16f)); Sym("\uE711", CX + CW - 21, cy + 22, 10, White(Hot == "x" ? .95f : .6f)); if (!Closing) Area("x", CX + CW - 38, cy + 4, 36, 34, Done);
    }
}
