using System.Text.Json;
using Microsoft.Win32;
using Vortice.Mathematics;

namespace Flipside;

public class Pin { public string Name { get; set; } public string Launch { get; set; } public string Exe { get; set; } public string Aumid { get; set; } }

public class Config
{
    public string Appearance { get; set; } = "Dark";          // Light, Dark, Auto
    public float GlassTint { get; set; } = .18f;              // 0 clear .. 1 frosted
    public float GlassOpacity { get; set; } = 0f;
    public string IconStyle { get; set; } = "Transparent";    // Default, Dark, Transparent, Tinted
    public int IconColour { get; set; } = 0x2F7CF6;
    public string IconShape { get; set; } = "Glass tiles";    // Glass tiles, Circles, No tile
    public float DockSize { get; set; } = 48;
    public float Magnify { get; set; } = .36f;
    public string DockSide { get; set; } = "Bottom";          // Bottom, Left, Right
    public string DockHide { get; set; } = "Covered";         // Never, Covered, Always
    public bool Previews { get; set; } = true;
    public bool RunningDots { get; set; } = true;
    public bool ShowRunning { get; set; } = true;
    public bool HideTaskbar { get; set; } = true;
    public bool HideAllTaskbars { get; set; } = false;
    public bool MenuBar { get; set; } = true;
    public bool DockOn { get; set; } = true;
    public bool AllScreens { get; set; } = true;              // the dock and bar on every monitor, not just the main one
    public string WelcomedFor { get; set; } = "";             // the version the welcome screen last played for, so it plays again after every update
    public bool Welcomed { get; set; } = true;                // false only until the first-time setup has been finished
    public bool TrayIcons { get; set; } = true;
    public bool TrayOpen { get; set; } = false;
    public bool Island { get; set; } = true;                  // the pill at the top for music, volume and timers
    public long TimerEnd { get; set; }                        // when the timer rings, 0 for none
    public double TimerLength { get; set; }
    public long AwakeSince { get; set; }                      // Keep Awake: when the PC was turned on, 0 for off
    public bool WallpaperMotion { get; set; } = true;         // off: Flipside's own wallpapers and videos stay still
    public int WallpaperTip { get; set; } = 3;                // how many more times to point out the wallpapers, 0 once they've been looked at
    public List<string> Widgets { get; set; } = new();        // "clock", "stats", "calendar"
    public Dictionary<string, float[]> WidgetSpots { get; set; } = new();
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
    public string Wallpaper { get; set; } = "";               // "" the normal one, "own:silk", or "video:C:\\clip.mp4"
    public List<string> Videos { get; set; } = new();
    public string Ai { get; set; } = "";                      // which AI answers in the top bar; "" until one is picked
    public Dictionary<string, string> AiModels { get; set; } = new();
    public bool AiButton { get; set; } = true;
    public List<string> HiddenControls { get; set; } = new();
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
