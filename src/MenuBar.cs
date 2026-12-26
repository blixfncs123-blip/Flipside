using System.Runtime.InteropServices;
using Vortice.Mathematics;

namespace Flipside;

public class MenuItem
{
    public string Text, Icon, Key; public Action Act; public bool Off, Check, IsLine;
    public MenuItem(string t, Action a, string key = null) { Text = t; Act = a; Key = key; }
    public static MenuItem Line => new(null, null) { IsLine = true };
}

/// <summary>A glass drop-down menu.</summary>
public class Popup : Surface
{
    List<MenuItem> items = new(); readonly Spring open = new(0, 520, 42); bool above; float mw, mh; const float Pad = 22, Row = 25, BarRoom = MenuBar.BarH;
    public Surface Owner; public string Tag;
    public Popup() : base("Flipside Menu", 0, 0, 200, 200) { }
    public void Open(Surface owner, List<MenuItem> m, int x, int y, bool up, string tag = null, int beside = 0)
    {
        if (OnScreen) HideNow(); D = owner.D; Owner = owner; Tag = tag; items = m; above = up; bool checks = m.Any(i => i.Check || i.Icon != null);
        mw = Math.Clamp(m.Where(i => !i.IsLine).Select(i => Measure(i.Text, 13) + (i.Key != null ? Measure(i.Key, 13) + 34 : 0)).DefaultIfEmpty(100).Max() + (checks ? 54 : 36), 170, 380);
        mh = m.Sum(i => i.IsLine ? 11 : Row) + 10; int w = (int)((mw + Pad * 2) * S), h = (int)((mh + Pad * 2) * S);
        int px = up ? x - w / 2 : x - (int)(Pad * S), py = up ? y - h + (int)(Pad * S) : y - (int)(Pad * S);
        if (beside != 0) { px = beside == 1 ? x - (int)(Pad * S) : x - w + (int)(Pad * S); int slack = (int)((Pad - 6) * S), top = D.Mon.T + (int)(BarRoom * S) - slack; py = Math.Clamp(y - h / 2, top, Math.Max(top, D.Mon.B - h + slack)); }
        px = Math.Clamp(px, D.Mon.L - (int)((Pad - 6) * S), D.Mon.R - w + (int)((Pad - 6) * S)); if (OnScreen) HideNow(); Place(px, py, w, h); open.K = 520; open.D = 42; open.Snap(0); open.To = 1; Show(); App.OpenedAt = Clock.Now;
    }
    protected override bool ClosesSoftly => true; protected override bool Closed => open.V < .03f;
    protected override void BeginClose() { open.K = 900; open.D = 60; open.To = 0; }
    protected override void Draw(float dt)
    {
        Ease(open, dt); float p = open.V, a = Math.Clamp(p * 1.3f, 0, 1), y0 = Pad + (1 - p) * (above ? 8 : -8); A = a;
        var g = MakeGlass(Pad, y0, mw, mh, 13); g.Blur = 16; g.Bend *= .6f; g.ShadowS = 18; g.ShadowA = .16f; g.Tint = Theme.Light ? new Color4(.97f, .97f, .98f, .68f) : new Color4(.11f, .115f, .13f, .58f); Add(g); NextLayer();
        bool checks = items.Any(i => i.Check || i.Icon != null); float y = y0 + 5; int k = 0;
        foreach (var i in items)
        {
            if (i.IsLine) { Line(Pad + 14, y + 5.5f, Pad + mw - 14, y + 5.5f, Theme.Light ? Black(.13f) : White(.16f)); y += 11; continue; }
            string id = "m" + k++; bool hot = Hot == id && !i.Off; if (hot) Fill(Pad + 5, y, mw - 10, Row, 7, Theme.Blue);
            var c = i.Off ? new Color4(Fg.R, Fg.G, Fg.B, .32f) : hot ? White() : Fg; float tx = Pad + (checks ? 32 : 16);
            if (i.Check) Sym("\uE73E", Pad + 19, y + Row / 2, 11, c); else if (i.Icon != null) Sym(i.Icon, Pad + 19, y + Row / 2, 11, c);
            Text(i.Text, tx, y - 1, mw - (tx - Pad) - 14, Row, 13, c); if (i.Key != null) Text(i.Key, Pad, y - 1, mw - 16, Row, 13, hot ? White(.8f) : new Color4(c.R, c.G, c.B, c.A * .5f), 400, 2);
            if (!i.Off && !Closing) { var act = i.Act; Area(id, Pad, y, mw, Row, () => { Hide(); act?.Invoke(); }); }
            y += Row;
        }
    }
}

/// <summary>The bar across the top: app menus on the left, status and clock on the right.</summary>
public class MenuBar : Surface
{
    public const float BarH = 30; bool docked; readonly Dictionary<string, (float x, float w)> at = new(); readonly Spring tray = new(0, 300, 32); string clock = "";
    public override bool UsesBackdrop => false; bool wasDark; bool DarkText => D.Brightness(X, Y, W, H) > .64f;
    public MenuBar(Display d) : base("Flipside Menu Bar", d.Mon.L, d.Mon.T, d.Mon.W, (int)(BarH * d.Scale), false, d)
    {
        Apps.Changed += () => Dirty = true; Ui.Every(500, () => { if (ClockText() != clock || DarkText != wasDark) Dirty = true; }); tray.Snap(Config.I.TrayOpen ? 1 : 0);
    }
    static string ClockText() { var n = Film.On ? Film.Time : DateTime.Now; return n.ToString("ddd MMM d") + "  " + n.ToString(Config.I.Clock24 ? Config.I.Seconds ? "HH:mm:ss" : "HH:mm" : Config.I.Seconds ? "h:mm:ss tt" : "h:mm tt"); }

    /// <summary>Asks Windows to keep maximised windows below the bar.</summary>
    public void Reserve(bool on)
    {
        var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = Hwnd, uCallbackMessage = 0x8123, uEdge = 1, rc = new RECT(D.Mon.L, D.Mon.T, D.Mon.R, D.Mon.T + (int)(BarH * S)) };
        if (on && !docked) { Tray.AppBar(0, ref d); Tray.AppBar(2, ref d); d.rc.T = D.Mon.T; d.rc.B = D.Mon.T + (int)(BarH * S); Tray.AppBar(3, ref d); docked = true; }
        else if (!on && docked) { Tray.AppBar(1, ref d); docked = false; }
    }

    protected override void Draw(float dt)
    {
        float w = W / S; at.Clear(); tray.To = Config.I.TrayOpen ? 1 : 0; Ease(tray, dt);
        // dark text over bright pictures, white text over dark ones
        bool dark = wasDark = DarkText; var c = dark ? Black(.86f) : White(.97f); var sh = dark ? White(.25f) : Black(.30f);
        for (int i = 0; i < 6; i++) Fill(0, 0, w, BarH - i * 4.5f, 0, dark ? White(.022f) : Black(.028f)); // a faint shade, so the words stay readable over busy pictures
        Area("bg", 0, 0, w, BarH, App.ClosePopovers);
        void T(string s, float x, float ww, int weight) { Text(s, x, .6f, ww, BarH - 1, 13.2f, sh, weight, 1); Text(s, x, -.4f, ww, BarH - 1, 13.2f, c, weight, 1); }
        void Pill(string id, float x, float ww) { at[id] = (x, ww); bool on = Hot == id || id == "logo" && D.Main && App.Hint is { Visible: true } || App.Popup.Visible && App.Popup.Owner == this && App.Popup.Tag == id || id == App.Control.Tag && App.Control.Visible && App.Control.D == D || id == "ai" && App.Chat is { Visible: true } && App.Chat.D == D; if (on) Fill(x, 3, ww, BarH - 6, (BarH - 6) / 2, dark ? Black(.13f) : White(.20f)); }

        float cx = 8; Pill("logo", cx, 32); Image(Logo.Small, cx + 6, 5, 20, 20); Menu("logo", cx, 32); cx += 34;
        string app = Apps.ActiveName ?? "Desktop"; if (app.Length > 34) app = app[..33] + "…";
        foreach (var m in new[] { "app", "File", "Edit", "View", "Go", "Window" })
        { string s = m == "app" ? app : m; int wt = m == "app" ? 700 : 450; float tw = Measure(s, 13.2f, wt) + 20; Pill(m, cx, tw); T(s, cx, tw, wt); Menu(m, cx, tw); cx += tw; }

        float r = w - 10; clock = ClockText(); float cw = Measure(clock, 13.2f, 500) + 18; r -= cw; Pill("clock", r, cw); T(clock, r, cw, 500); Area("clock", r, 0, cw, BarH, () => { App.ClosePopovers(); Actions.Notifications(); });
        void Ic(string id, float ww, Action<float> draw, Action click, Action right = null) { r -= ww; Pill(id, r, ww); draw(r + ww / 2); Area(id, r, 0, ww, BarH, click).Right = right; }
        Ic("cc", 34, x => { Stroke(x - 7.5f, 8.6f, 15, 5.6f, 2.8f, c, 1.2f); Dot(x + 4.6f, 11.4f, 2.1f, c); Fill(x - 8.1f, 16, 16.2f, 6.8f, 3.4f, c); Dot(x - 4.6f, 19.4f, 2.1f, dark ? White(.95f) : Black(.75f)); }, () => Pop("cc", "main"));
        Ic("search", 32, x => Sym("\uE721", x, 15, 14, c), () => { App.ClosePopovers(); App.Search.Toggle(null, D); });
        if (Config.I.AiButton && (!Film.On || Film.Cine))
        {
            bool add = Ai.Now == null; float aw = add ? Measure("Add AI", 13.2f, 500) + 38 : 32; Ic("ai", aw, x => { Chat.Star(this, add ? r + 17 : x, 15, add ? 7 : 8.2f, c); if (add) T("Add AI", r + 25, aw - 32, 500); }, OpenChat);
        }
        Ic("media", 32, x => { if (Media.Playing) Bars(x, c); else { Ring(x, 15, 7.4f, c, 1.3f); Sym("\uF5B0", x + .6f, 15, 7.5f, c); } }, () => Pop("media", "media"), Media.Toggle);
        var v = Area("volw", 0, 0, 0, 0); Ic("vol", 34, x => Sym(Sound.Muted || Sound.Level <= .001f ? "\uE74F" : Sound.Level < .34f ? "\uE993" : Sound.Level < .67f ? "\uE994" : "\uE995", x, 15, 15, c), () => Pop("vol", "sound"), () => Sound.Mute(!Sound.Muted));
        hits[^1].Wheel = d => { Sound.Set(Sound.Level + Math.Sign(d) * .02f); App.RedrawAll(); };
        if (Awake.On) Ic("awake", 32, x => Sym("\uEC32", x, 15, 15, c), () => { App.ClosePopovers(); Awake.Set(false); }); // only there while it's on, a click turns it off
        if (Config.I.TrayIcons)
        {
            var list = Tray.Icons_.Where(i => !i.Hidden && i.Bmp != null).ToList(); float full = list.Count * 27 * tray.V, right = r; k = 0;
            if (tray.V > .02f) foreach (var i in list)
                {
                    float ix = right - full + k++ * 27 * tray.V; A = Math.Clamp(tray.V, 0, 1); var id = "t" + i.Hwnd + "." + i.Id; if (Hot == id) Fill(ix, 3, 26, BarH - 6, 8, White(.2f)); Image(i.Bmp, ix + 5, 7, 16, 16); A = 1; var ic = i;
                    void S_(bool rt) { App.ClosePopovers(); Tray.Send(ic, rt, false, X + (int)((ix + 13) * S), Y + (int)(BarH * S)); }
                    Area(id, ix, 0, 27, BarH, () => S_(false)).Right = () => S_(true);
                }
            r -= full; Ic("more", 28, x => { float d = tray.V > .5f ? -1 : 1; for (int j = 0; j < 2; j++) { float q = x - 2.5f + j * 6; Line(q + 2 * -d, 15, q + 2 * d, 10.5f, c, 1.4f); Line(q + 2 * -d, 15, q + 2 * d, 19.5f, c, 1.4f); } }, () => { Config.I.TrayOpen = !Config.I.TrayOpen; Config.Save(); foreach (var o in App.Bars) o.Dirty = true; });
        }
        // which tray icon or status is under the mouse
        if (Media.Playing && !Config.I.Island) Ui.After(90, () => { if (Media.Playing && Visible) Dirty = true; });
    }
    int k; float tMusic;
    void Bars(float x, Color4 c) { tMusic += .09f; for (int i = 0; i < 4; i++) { float h = 4 + 5 * MathF.Abs(MathF.Sin(tMusic * (2.6f + i * .7f) + i * 1.3f)); Fill(x - 7.5f + i * 4.2f, 15 - h / 2 - .5f, 2.3f, h + 1, 1.15f, c); } }

    public float SpotOf(string id) => at.TryGetValue(id, out var a) ? a.x + a.w / 2 : 900;
    public void OpenChat() => App.Chat.Toggle(X + (int)((at.TryGetValue("ai", out var a) ? a.x + a.w : W / S - 60) * S), D);
    void Pop(string tag, string page) { bool was = App.Control.Visible && App.Control.Tag == tag && App.Control.D == D; App.ClosePopovers(); if (!was) App.Control.Open(page, tag, X + (int)((at[tag].x + at[tag].w) * S), D); }
    void Menu(string id, float x, float w)
    {
        var a = Area(id, x, 0, w, BarH, () => { bool same = App.Popup.Visible && App.Popup.Owner == this && App.Popup.Tag == id; App.ClosePopovers(); if (!same) Drop(id, x); });
        a.Enter = () => { if (App.Popup.Visible && App.Popup.Owner == this && App.Popup.Tag != id) Drop(id, x); };
    }
    void Drop(string id, float x) => App.Popup.Open(this, Build(id), X + (int)(x * S), Y + (int)((BarH + 4) * S), false, id);

    /// <summary>Extra lines for the Flipside menu, added by special builds.</summary>
    public static Action<List<MenuItem>> More;
    static List<MenuItem> Build(string id)
    {
        var h = Apps.Active; bool win = Apps.IsAppWindow(h); var L = MenuItem.Line;
        MenuItem K(string t, string key, params int[] vk) => new(t, () => N.Keys(vk), key) { Off = !win };
        MenuItem G(string t, string path) => new(t, () => N.Open("explorer.exe", path));
        void Snap(int k) => N.Keys(0x5B, k);
        switch (id)
        {
            case "logo":
                var own = new List<MenuItem> { new(Update.Now == Update.Step.Ready ? "Update Flipside…" : "About Flipside", () => App.OpenSettings("About")), new("Wallpapers…", () => App.OpenSettings("Wallpaper")), L, new("Settings…", () => App.OpenSettings("Appearance")), new("Report a problem…", () => App.OpenSettings("About")), new("Windows Settings…", () => N.Open("ms-settings:")), new("Task Manager", () => N.Open("taskmgr.exe")), L,
                    new("Sleep", Actions.Sleep), new("Restart…", Actions.Restart), new("Shut Down…", Actions.ShutDown), L, new("Lock Screen", Actions.Lock, "Win+L"), L, new("Quit Flipside", App.Quit) }; More?.Invoke(own); return own;
            case "app":
                var it = Apps.ActiveApp; return new() { new("New Window", () => { if (it != null) Apps.Start(it); }) { Off = it == null }, L, new("Hide " + Apps.ActiveName, () => { foreach (var q in it?.Wins.ToArray() ?? Array.Empty<IntPtr>()) N.ShowWindowAsync(q, 6); }) { Off = it == null }, new("Show Desktop", Actions.Desktop, "Win+D"), L, new("Quit " + Apps.ActiveName, () => { foreach (var q in it.Wins.ToArray()) N.PostMessage(q, 0x10, 0, 0); }) { Off = it == null } };
            case "File": return new() { K("New", "Ctrl+N", 0x11, 0x4E), K("New Tab", "Ctrl+T", 0x11, 0x54), K("Open…", "Ctrl+O", 0x11, 0x4F), L, K("Save", "Ctrl+S", 0x11, 0x53), K("Print…", "Ctrl+P", 0x11, 0x50), L, new("Close Window", () => N.PostMessage(h, 0x10, 0, 0), "Alt+F4") { Off = !win } };
            case "Edit": return new() { K("Undo", "Ctrl+Z", 0x11, 0x5A), K("Redo", "Ctrl+Y", 0x11, 0x59), L, K("Cut", "Ctrl+X", 0x11, 0x58), K("Copy", "Ctrl+C", 0x11, 0x43), K("Paste", "Ctrl+V", 0x11, 0x56), K("Select All", "Ctrl+A", 0x11, 0x41), L, K("Find…", "Ctrl+F", 0x11, 0x46), new("Emoji & Symbols", () => N.Keys(0x5B, 0xBE), "Win+.") };
            case "View": return new() { K("Zoom In", "Ctrl++", 0x11, 0xBB), K("Zoom Out", "Ctrl+-", 0x11, 0xBD), K("Actual Size", "Ctrl+0", 0x11, 0x30), K("Reload", "F5", 0x74), L, K("Full Screen", "F11", 0x7A), new("All Windows", Actions.TaskView, "Win+Tab") };
            case "Go": return new() { K("Back", "Alt+Left", 0x12, 0x25), K("Forward", "Alt+Right", 0x12, 0x27), L, G("Home", "shell:Profile"), G("Desktop", "shell:Desktop"), G("Documents", "shell:Personal"), G("Downloads", "shell:Downloads"), G("Pictures", "shell:My Pictures"), G("This PC", "shell:MyComputerFolder"), L, G("Recycle Bin", "shell:RecycleBinFolder") };
            default:
                var l = new List<MenuItem> { new("Minimise", () => N.ShowWindowAsync(h, 6), "Win+Down") { Off = !win }, new(N.IsZoomed(h) ? "Restore Size" : "Fill Screen", () => N.ShowWindowAsync(h, N.IsZoomed(h) ? 9 : 3)) { Off = !win }, L, new("Left Half", () => Snap(0x25), "Win+Left") { Off = !win }, new("Right Half", () => Snap(0x27), "Win+Right") { Off = !win } };
                if (Apps.ActiveApp is { Wins.Count: > 0 } a) { l.Add(L); foreach (var q in a.Wins.Take(10)) { var qq = q; l.Add(new(N.Text(q), () => N.Focus(qq)) { Check = q == h }); } }
                return l;
        }
    }
}
