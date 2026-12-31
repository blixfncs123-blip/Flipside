using System.Text.Json;
using Microsoft.Win32;
using Vortice.Mathematics;

namespace Flipside;

public class Pin { public string Name { get; set; } public string Launch { get; set; } public string Exe { get; set; } public string Aumid { get; set; } /* only for a folder: the apps in it */ public List<Pin> Items { get; set; } }
/// <summary>The colours of one widget, -1 for the usual ones.</summary>
public class WidgetLook { public int Ink { get; set; } = -1; public int Back { get; set; } = -1; }
/// <summary>One line of a widget somebody made: what it shows, their own words if it has any, and how big it is.</summary>
public class Piece { public string What { get; set; } = "Time"; public string Say { get; set; } = ""; public string Size { get; set; } = "Medium"; }
public class MyWidget { public string Id { get; set; } public string Name { get; set; } = "My widget"; public string Shape { get; set; } = "Square"; public bool Centre { get; set; } = true; public List<Piece> Pieces { get; set; } = new(); }
/// <summary>A whole look in one: wallpaper, colours, icons, dock and widgets.</summary>
public class Setup
{
    public string Name { get; set; } public string Wallpaper { get; set; } public string Appearance { get; set; } /* only for going back: what Windows itself was set to */ public bool? WindowsLight { get; set; } public float GlassTint { get; set; } public float GlassOpacity { get; set; } public string IconStyle { get; set; } public int IconColour { get; set; } public string IconShape { get; set; }
    public float DockSize { get; set; } public string DockSide { get; set; } public int MusicColour { get; set; } = -1; public Dictionary<string, PartLook> Looks { get; set; } public string Mark { get; set; } public int MarkColour { get; set; } = -1; public bool DockWide { get; set; } public string ClockFace { get; set; } public string Font { get; set; } public List<string> Widgets { get; set; } = new(); public Dictionary<string, float[]> WidgetSpots { get; set; } = new(); public Dictionary<string, WidgetLook> WidgetLooks { get; set; } = new();
    public string DockSpacing { get; set; } = "Normal"; public bool ShowFiles { get; set; } = true; public string DockRight { get; set; } = "Recycle Bin"; public bool DockDividers { get; set; }
    public string MenuBarHide { get; set; } = "Never"; public bool MenuClassicMenus { get; set; } = true; public string MenuIcon { get; set; } = "Flipside"; public bool MenuIconColour { get; set; } = true; public string MenuIconPath { get; set; } = "";
    public string LauncherIcon { get; set; } = "Default"; public int LauncherColour { get; set; } = 0x2F7CF6;
}

public class Config
{
    public string Appearance { get; set; } = "Dark";          // Light, Dark, Auto
    public float GlassTint { get; set; } = .18f;              // 0 clear .. 1 frosted
    public float GlassOpacity { get; set; } = 0f;
    public string IconStyle { get; set; } = "Transparent";    // one of Styles.Icons
    public int IconColour { get; set; } = 0x2F7CF6;
    public string IconShape { get; set; } = "Glass tiles";    // one of Styles.Shape
    public Dictionary<string, PartLook> Looks { get; set; } = new(); // how the dock, bar, Island, widgets and menus look, if not the usual way
    public string Mark { get; set; } = "Dots";                // under open apps: Dots, Lines, Glow, Frame
    public int MarkColour { get; set; } = -1;                 // -1 for black or white, whichever shows best
    public bool DockWide { get; set; } = false;               // the dock reaches from one side of the screen to the other
    public string ClockFace { get; set; } = "Classic";        // one of Styles.Clocks
    public string Font { get; set; } = "Normal";              // one of Styles.Fonts
    public float DockSize { get; set; } = 48;
    public float Magnify { get; set; } = .36f;
    public string DockSide { get; set; } = "Bottom";          // Bottom, Left, Right
    public string DockHide { get; set; } = "Covered";         // Never, Covered, Always
    public string DockSpacing { get; set; } = "Normal";       // Compact, Normal, Spacious: room between dock icons
    public bool ShowFiles { get; set; } = true;               // show File Explorer at the left end of the dock
    public string DockRight { get; set; } = "Recycle Bin";    // Recycle Bin, Downloads, Downloads & Recycle Bin, None
    public bool DockDividers { get; set; } = false;           // separate pinned apps, open apps and the shortcuts
    public bool Previews { get; set; } = true;
    public bool RunningDots { get; set; } = true;
    public bool ShowRunning { get; set; } = true;
    public int TaskbarWas { get; set; } = -1;                 // how the Windows taskbar was set before Flipside hid it, until it has been put back
    public bool HideTaskbar { get; set; } = true;
    public bool HideAllTaskbars { get; set; } = false;
    public bool MenuBar { get; set; } = true;
    public string MenuBarHide { get; set; } = "Never";        // Never, Covered, Always: the bar's own version of DockHide
    public bool MenuClassicMenus { get; set; } = true;        // show File, Edit, View, Go and Window in the bar
    public string MenuIcon { get; set; } = "Flipside";        // Flipside, Windows, macOS, Custom
    public bool MenuIconColour { get; set; } = true;          // false: black or white to suit what is behind the bar
    public string MenuIconPath { get; set; } = "";            // picture for a custom menu icon
    public bool DockOn { get; set; } = true;
    public bool AllScreens { get; set; } = true;              // the dock and bar on every monitor, not just the main one
    public string WelcomedFor { get; set; } = "";             // the version the welcome screen last played for, so it plays again after every update
    public bool Welcomed { get; set; } = true;                // false only until the first-time setup has been finished
    public bool TrayIcons { get; set; } = true;
    public bool TrayOpen { get; set; } = false;
    public bool Island { get; set; } = true;                  // the pill at the top for music, volume and timers
    public bool RestWhenAway { get; set; } = true;             // moving things stop after five minutes without anyone there
    public string Gadgets { get; set; } = "Any device";       // which ones the Island greets when they connect: Any device, Apple only, Off
    public long TimerEnd { get; set; }                        // when the timer rings, 0 for none
    public double TimerLength { get; set; }
    public long AwakeSince { get; set; }                      // Keep Awake: when the PC was turned on, 0 for off
    public bool WallpaperMotion { get; set; } = true;         // off: Flipside's own wallpapers and videos stay still
    public bool LanguageAsked { get; set; }                   // they have picked a language, so the welcome screen doesn't ask again
    public string Language { get; set; } = "";                // one of L.All, "" for the same as Windows
    public bool Tips { get; set; } = true;                    // point out things that haven't been used yet, one a day
    public List<string> Tried { get; set; } = new();          // which of them have been used
    public List<string> TipsSeen { get; set; } = new();       // and which have been pointed out already
    public long NextTip { get; set; }                         // not before this time
    public List<string> Widgets { get; set; } = new();        // "clock", "stats", "calendar"
    public Dictionary<string, float[]> WidgetSpots { get; set; } = new();
    public Dictionary<string, WidgetLook> WidgetLooks { get; set; } = new();
    public List<MyWidget> MyWidgets { get; set; } = new();    // the ones people made themselves, shown as "mine:<id>"
    public string Photo { get; set; } = "";                   // for the photo widget
    public int FocusMinutes { get; set; } = 25;
    public List<string> Cities { get; set; } = new() { "London", "New York", "Tokyo" }; // for the world clock
    public List<Setup> Setups { get; set; } = new();          // looks people saved
    public Setup Before { get; set; }                         // how everything was before the last setup was picked
    public bool Lyrics { get; set; } = false;                 // off until asked for, as it sends the song's name to a lyrics website
    public int MusicColour { get; set; } = -1;                // for the visualizers, -1 takes it from the cover
    public string Transition { get; set; } = "Circle";        // Circle, Wipe, Slide, Fade, None
    public string[] Corners { get; set; } = { "Nothing", "Nothing", "Nothing", "Nothing" }; // hot corners: top left, top right, bottom left, bottom right
    public bool LookForUpdates { get; set; } = true;          // ask GitHub once a day if there is a newer version
    public long UpdateLater { get; set; }                     // don't bring up a new version again before this time
    public bool Seconds { get; set; } = false;
    public bool Clock24 { get; set; } = true;
    public string SearchKey { get; set; } = "Alt+Space";
    public bool WindowButtons { get; set; } = true;           // red, yellow and green buttons on every window
    public bool WindowAnimations { get; set; } = true;        // windows grow out of and pour back into the dock
    public bool WinKeySearch { get; set; } = true;            // tap the Windows key for search
    public string WebSearch { get; set; } = "https://www.google.com/search?q=";
    public bool SearchFiles { get; set; } = true;
    public bool SearchClipboard { get; set; } = true;
    public bool CountMe { get; set; } = true;                // tell the maker that one more copy is on
    public bool CountAsked { get; set; }                     // they have said yes or no to that. Nothing is sent before they have
    public bool ShowInScreenshots { get; set; } = false;
    public string Wallpaper { get; set; } = "";               // "" the normal one, "own:silk", "video:C:\\clip.mp4", or "steam:" and a project that Wallpaper Engine shows
    public List<string> Videos { get; set; } = new();
    public string Ai { get; set; } = "";                      // which AI answers in the top bar; "" until one is picked
    public Dictionary<string, string> AiModels { get; set; } = new();
    public bool AiButton { get; set; } = true;
    public List<string> HiddenControls { get; set; } = new();
    public List<string> ControlOrder { get; set; } = null;    // visible Control Centre tiles, in their order; null until first use
    public int ControlTimerMinutes { get; set; } = 25;        // how long the Start Timer tile sets
    public string LauncherIcon { get; set; } = "Default";     // Default, Windows, Finder: the apps button in the dock
    public int LauncherColour { get; set; } = 0x2F7CF6;       // its colour
    public List<Pin> Pins { get; set; } = null;

    /// <summary>Next to the program if settings are already there (a portable copy), otherwise in the user's own app data.</summary>
    public static readonly string Dir = FindDir();
    static string FindDir()
    {
        var here = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory; if (File.Exists(Path.Combine(here, "config.json"))) return here;
        var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Flipside"); try { Directory.CreateDirectory(d); return d; } catch { return here; }
    }
    static readonly string PathName = Path.Combine(Dir, "config.json");
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };
    public static bool HadBeta; // the settings are from 1.01 beta or newer, which already had the moving wallpapers
    public static Config I = Load();
    static Config Load()
    {
        try { if (File.Exists(PathName)) { var t = File.ReadAllText(PathName); HadBeta = t.Contains("\"WallpaperMotion\""); var c = JsonSerializer.Deserialize<Config>(t) ?? new(); c.Wallpaper = Live.Renamed(c.Wallpaper); return c; } }
        catch (Exception e) { Log.Write("config unreadable, using defaults: " + e.Message); try { File.Copy(PathName, PathName + ".bad", true); } catch { } }
        return new() { Welcomed = File.Exists(PathName) };
    }
    static readonly object L = new();
    public static void Save()
    {
        if (Film.On) return;
        lock (L) try { var t = PathName + ".tmp"; File.WriteAllText(t, JsonSerializer.Serialize(I, Opt)); File.Move(t, PathName, true); }
            catch (Exception e) { Log.Write("config save: " + e.Message); }
    }
    /// <summary>Call after any change: saves, then redraws everything.</summary>
    public static void Changed() { Save(); Ui.Post(App.Refresh); }
}

public static class Theme
{
    const string K = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public static bool WindowsLight { get { using var k = Registry.CurrentUser.OpenSubKey(K); return k?.GetValue("AppsUseLightTheme") is int i && i == 1; } }
    public static bool Light;
    public static void Update() => Light = Config.I.Appearance switch { "Light" => true, "Dark" => false, _ => WindowsLight };
    public static Color4 Accent => new(((Config.I.IconColour >> 16) & 255) / 255f, ((Config.I.IconColour >> 8) & 255) / 255f, (Config.I.IconColour & 255) / 255f, 1);
    public static readonly Color4 Blue = new(.04f, .48f, 1f, 1);

    /// <summary>Switches Flipside and Windows between light and dark together.</summary>
    public static void Set(bool light)
    {
        Config.I.Appearance = light ? "Light" : "Dark"; SetWindows(light); Config.Changed();
    }
    public static void SetWindows(bool light)
    {
        Task.Run(() =>
        {
            using (var k = Registry.CurrentUser.CreateSubKey(K)) { k.SetValue("AppsUseLightTheme", light ? 1 : 0); k.SetValue("SystemUsesLightTheme", light ? 1 : 0); }
            N.SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, 0, "ImmersiveColorSet", 2, 200, out _);
        });
    }
}
