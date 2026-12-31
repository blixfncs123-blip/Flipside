namespace Flipside;

/// <summary>Whole looks that go on with one click, and the way back.</summary>
public static class Setups
{
    record Put(string Id, float Ax, float Ay, float Dx, float Dy, string Look = "Glass"); // where a widget goes: 0 to 1 across and down the screen, then this much further
    static Setup Make(string name, string wall, string appearance, float tint, string icons, int colour, string shape, float dock, string side, int music, params Put[] w)
    {
        var m = Gpu.Main.Mon; float sw = m.W / Gpu.Main.Scale, sh = m.H / Gpu.Main.Scale; var s = new Setup { Name = name, Wallpaper = wall, Appearance = appearance, GlassTint = tint, IconStyle = icons, IconColour = colour, IconShape = shape, DockSize = dock, DockSide = side, MusicColour = music };
        foreach (var q in w) { var p = sw < 1500 && side == "Bottom" && q.Ay == 1 && q.Ax != .5f ? q with { Dy = q.Dy - 92 } : q; var k = Widget.Find(p.Id).Value; s.Widgets.Add(p.Id); s.WidgetSpots[p.Id] = new[] { Math.Clamp(p.Ax * (sw - k.w) + p.Dx, 16, sw - k.w - 16), Math.Clamp(p.Ay * (sh - k.h) + p.Dy, 44, sh - k.h - 16) }; var l = Widget.Looks.First(x => x.name == p.Look); if (l.back >= 0) s.WidgetLooks[p.Id] = new WidgetLook { Ink = l.ink, Back = l.back }; }
        return s;
    }
    static Setup With(Setup s, Action<Setup> more) { s.Looks = new(); more(s); return s; }
    static Setup[] ready;
    public static Setup[] Ready => ready ??= new[]
    {
        Make("After hours", "own:blackhole", "Dark", .10f, "Dotted", 0xF58A3C, "Circles", 50, "Bottom", 0xFFC46B, new Put("music", 0, 1, 28, -28, "Ink"), new Put("clock", 1, 0, -28, 56), new Put("focus", 1, 0, -28, 232)),
        Make("Sunday paper", "own:paper", "Light", .60f, "Default", 0x2F7CF6, "Glass tiles", 50, "Bottom", 0xFF7D6B, new Put("calendar", 1, 0, -28, 56, "Paper"), new Put("world", 1, 0, -28, 236, "Paper"), new Put("focus", 1, 0, -28, 416, "Red")),
        Make("Sherbet", "own:petals", "Light", .45f, "Default", 0xEC4F93, "Circles", 54, "Bottom", 0xFF8FC1, new Put("clock", 0, 0, 28, 56, "Butter"), new Put("focus", 0, 0, 204, 56, "Mint"), new Put("music", 0, 0, 28, 232, "Rose"), new Put("calendar", 0, 0, 28, 412, "Lilac")),
        Make("Deep end", "own:tide", "Dark", .15f, "Transparent", 0x2F7CF6, "Glass tiles", 48, "Bottom", 0x6FB4FF, new Put("world", 1, 0, -28, 56), new Put("music", 1, 0, -28, 236, "Navy"), new Put("lyrics", 1, 0, -28, 416)),
        Make("Record shop", "own:vrecord", "Dark", .20f, "Dark", 0xEF4B4B, "Circles", 46, "Left", -1, new Put("music", 1, 1, -28, -28, "Paper"), new Put("clock", 1, 0, -28, 56, "Red")),
        Make("Greenhouse", "own:fern", "Dark", .25f, "Tinted", 0x3DB35F, "Glass tiles", 50, "Bottom", 0x86E0A6, new Put("calendar", 0, 0, 28, 56, "Forest"), new Put("clock", 0, 0, 28, 236, "Mint"), new Put("stats", 0, 0, 204, 236)),
        Make("Arcade", "own:retro", "Dark", .30f, "Default", 0xF2C12E, "Glass tiles", 56, "Bottom", 0xFFC46B, new Put("stats", 1, 0, -28, 56, "Ink"), new Put("clock", 1, 0, -204, 56, "Butter"), new Put("music", 1, 0, -28, 232, "Red")),
        Make("Far out", "own:galaxy", "Dark", .08f, "Dotted", 0x8B5CF6, "Glass tiles", 48, "Bottom", 0xB59CFF, new Put("world", .5f, 1, 0, -120), new Put("clock", 0, 0, 28, 56, "Lilac")),
        Make("Bare", "own:graphite", "Dark", .10f, "Transparent", 0x949497, "No tile", 42, "Bottom", 0xE8E6E1),
        With(Make("Late shift", "own:eclipse", "Dark", .10f, "Neon", 0xF58A3C, "Glass tiles", 52, "Bottom", 0xFFC46B, new Put("clock", 0, 0, 28, 56), new Put("bars", 0, 0, 204, 56)), s => { s.Mark = "Glow"; s.MarkColour = 0xF58A3C; s.ClockFace = "Rings"; s.Looks["dock"] = new() { Style = "Clear", Round = 1.6f }; s.Looks["widgets"] = new() { Style = "Outline" }; s.Looks["bar"] = new() { Style = "None" }; s.Looks["island"] = new() { Style = "Black" }; }),
        With(Make("Cartridge", "own:dunes", "Dark", .20f, "Pixel", 0x3DB35F, "Squares", 52, "Bottom", 0xFFC46B, new Put("clock", 1, 0, -28, 56), new Put("stats", 1, 0, -204, 56)), s => { s.Mark = "Lines"; s.ClockFace = "Dotted"; s.Font = "Typewriter"; s.DockWide = true; foreach (var k in new[] { "dock", "bar", "widgets", "menus" }) s.Looks[k] = new() { Style = "Solid", Round = .15f }; s.Looks["island"] = new() { Style = "Black" }; }),
        With(Make("Soft play", "own:petals", "Light", .50f, "Pastel", 0xEC4F93, "Flowers", 56, "Bottom", 0xFF8FC1, new Put("clock", 1, 0, -28, 56), new Put("calendar", 1, 0, -28, 232)), s => { s.ClockFace = "Minimal"; s.Font = "Friendly"; s.Looks["dock"] = new() { Style = "Frosted", Round = 1.6f }; s.Looks["widgets"] = new() { Style = "Frosted", Round = 1.4f }; s.Looks["bar"] = new() { Style = "Pills" }; s.Looks["island"] = new() { Style = "Cover" }; }),
    };

    /// <summary>Everything the way it is right now.</summary>
    public static Setup Now(string name)
    {
        var c = Config.I; var d = new Dictionary<string, float[]>(); foreach (var w in c.Widgets) if (c.WidgetSpots.TryGetValue(w, out var q)) d[w] = q.ToArray(); return new Setup { Name = name, Wallpaper = c.Wallpaper, Appearance = c.Appearance, WindowsLight = Theme.WindowsLight, GlassTint = c.GlassTint, GlassOpacity = c.GlassOpacity, IconStyle = c.IconStyle, IconColour = c.IconColour, IconShape = c.IconShape, DockSize = c.DockSize, DockSide = c.DockSide, MusicColour = c.MusicColour, Looks = Styles.Copy(c.Looks), Mark = c.Mark, MarkColour = c.MarkColour, DockWide = c.DockWide, ClockFace = c.ClockFace, Font = c.Font, Widgets = c.Widgets.ToList(), WidgetSpots = d, WidgetLooks = c.WidgetLooks.ToDictionary(k => k.Key, k => new WidgetLook { Ink = k.Value.Ink, Back = k.Value.Back }), DockSpacing = c.DockSpacing, ShowFiles = c.ShowFiles, DockRight = c.DockRight, DockDividers = c.DockDividers, MenuBarHide = c.MenuBarHide, MenuClassicMenus = c.MenuClassicMenus, MenuIcon = c.MenuIcon, MenuIconColour = c.MenuIconColour, MenuIconPath = c.MenuIconPath, LauncherIcon = c.LauncherIcon, LauncherColour = c.LauncherColour };
    }
    public static bool Same(Setup s) { var c = Config.I; return s.Wallpaper == c.Wallpaper && s.IconStyle == c.IconStyle && s.IconShape == c.IconShape && s.Appearance == c.Appearance && s.DockSide == c.DockSide && Styles.Print(s.Looks) == Styles.Print(c.Looks) && (s.Mark ?? "Dots") == c.Mark && (s.ClockFace ?? "Classic") == c.ClockFace && (s.Font ?? "Normal") == c.Font && s.DockWide == c.DockWide && s.Widgets.OrderBy(x => x).SequenceEqual(c.Widgets.OrderBy(x => x)) && (s.DockSpacing ?? "Normal") == (c.DockSpacing ?? "Normal") && s.ShowFiles == c.ShowFiles && (s.DockRight ?? "Recycle Bin") == (c.DockRight ?? "Recycle Bin") && s.DockDividers == c.DockDividers && (s.MenuBarHide ?? "Never") == (c.MenuBarHide ?? "Never") && s.MenuClassicMenus == c.MenuClassicMenus && (s.MenuIcon ?? "Flipside") == (c.MenuIcon ?? "Flipside") && s.MenuIconColour == c.MenuIconColour && (s.MenuIconPath ?? "") == (c.MenuIconPath ?? "") && (s.LauncherIcon ?? "Default") == (c.LauncherIcon ?? "Default") && s.LauncherColour == c.LauncherColour; }
    /// <summary>Puts one on. Call on the main thread.</summary>
    public static void Use(Setup s) { var was = Now("Before"); Wear(s); Config.I.Before = was; Config.Changed(); Tips.Did("setups"); Log.Write("setup " + s.Name); }
    public static void Back() { if (Config.I.Before is { } b) { Config.I.Before = null; Wear(b); Config.Changed(); } }
    static void Wear(Setup s)
    {
        var c = Config.I; bool wall = c.Wallpaper != s.Wallpaper; c.Appearance = s.Appearance ?? "Dark"; c.GlassTint = s.GlassTint; c.GlassOpacity = s.GlassOpacity; c.IconStyle = s.IconStyle; c.IconColour = s.IconColour; c.IconShape = s.IconShape; c.DockSize = Math.Clamp(s.DockSize, 34, 72); c.DockSide = s.DockSide; c.MusicColour = s.MusicColour;
        c.Looks = Styles.Copy(s.Looks); c.Mark = s.Mark ?? "Dots"; c.MarkColour = s.MarkColour; c.DockWide = s.DockWide; c.ClockFace = s.ClockFace ?? "Classic"; c.Font = s.Font ?? "Normal";
        c.DockSpacing = s.DockSpacing ?? "Normal"; c.ShowFiles = s.ShowFiles; c.DockRight = s.DockRight ?? "Recycle Bin"; c.DockDividers = s.DockDividers; c.MenuBarHide = s.MenuBarHide ?? "Never"; c.MenuClassicMenus = s.MenuClassicMenus; c.MenuIcon = s.MenuIcon ?? "Flipside"; c.MenuIconColour = s.MenuIconColour; c.MenuIconPath = s.MenuIconPath ?? ""; c.LauncherIcon = s.LauncherIcon ?? "Default"; c.LauncherColour = s.LauncherColour;
        c.Widgets = s.Widgets.ToList(); foreach (var w in c.Widgets) c.WidgetSpots.Remove(w); foreach (var k in s.WidgetSpots) c.WidgetSpots[k.Key] = k.Value.ToArray(); foreach (var w in c.Widgets) c.WidgetLooks.Remove(w); foreach (var k in s.WidgetLooks) c.WidgetLooks[k.Key] = new WidgetLook { Ink = k.Value.Ink, Back = k.Value.Back };
        if (Film.On) { c.Wallpaper = s.Wallpaper ?? ""; return; } bool light = s.WindowsLight ?? s.Appearance == "Light"; if (s.Appearance != "Auto" && light != Theme.WindowsLight || s.WindowsLight != null && light != Theme.WindowsLight) Theme.SetWindows(light);
        if (!wall) return; if (s.Wallpaper?.StartsWith("steam:") == true) { var p = s.Wallpaper[6..]; Task.Run(() => { if (Live.SteamItems().Find(i => i.Project.Equals(p, StringComparison.OrdinalIgnoreCase)) is { } i) Live.OpenSteam(i); else Ui.Post(() => Live.Choose("")); }); } else Live.Choose(s.Wallpaper ?? "");
    }
    public static IEnumerable<Setup> Everything => Config.I.Setups.Concat(Ready);
    public static void Save(string name) { name = string.IsNullOrWhiteSpace(name) ? "My setup " + (Config.I.Setups.Count + 1) : name.Trim(); Config.I.Setups.RemoveAll(s => s.Name == name); Config.I.Setups.Add(Now(name)); Config.Save(); }
    /// <summary>The list under the Flipside logo.</summary>
    public static List<MenuItem> List()
    {
        var l = Config.I.Setups.Select(s => new MenuItem(s.Name, () => Use(s)) { Check = Same(s) }).ToList(); if (l.Count > 0) l.Add(MenuItem.Line); l.AddRange(Ready.Select(s => new MenuItem(s.Name, () => Use(s)) { Check = Same(s) })); l.Add(MenuItem.Line); l.Add(new("Go back to how it was", Back) { Off = Config.I.Before == null }); l.Add(new("Save this one…", () => App.OpenSettings("Setups"))); return l;
    }
}
