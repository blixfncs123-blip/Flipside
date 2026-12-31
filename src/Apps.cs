using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Vortice.Direct2D1;
using Vortice.DXGI;

namespace Flipside;

public enum Kind { App, Files, Launcher, Trash, Folder }

public class AppItem
{
    public Kind Kind; public string Key, Name, Exe, Aumid, Launch, Args, Own /* a picture picked for this one */, Who = "" /* which profile or web app of a browser */; public bool Pinned;
    public List<IntPtr> Wins = new(); public bool Gone;
    public Spring Appear = new(0, 260, 26), Shift = new(0, 420, 34), Drop = new(0, 420, 34), Press = new(0, 900, 50); public float BounceT = -1; /* Land: come down from this hop, then one small one. Loose: let go away from the dock */ public bool Land, Settling, Loose; public long Asked = -99999; /* when it was last opened from here */ public void Jump() { Asked = Environment.TickCount64; Land = Settling = false; BounceT = Config.I.Hop == "Never" ? -1 : 0; } public readonly Spring Mark = new(0, 300, 28), Glow = new(0, 260, 28);
    /// <summary>The apps in it, for a folder.</summary>
    public List<AppItem> Inside;
    /// <summary>Every picture it needs, more than one for a folder.</summary>
    public IEnumerable<string> Pictures => Kind == Kind.Folder ? Inside.Take(4).Select(i => i.IconKey) : Kind == Kind.App ? new[] { IconKey } : Array.Empty<string>();
    public string IconKey => OwnIcon.Of(this) ?? Own ?? (Aumid != null && Apps.Known.TryGetValue(Aumid, out var nm) ? Apps.Resolve(Aumid, nm).icon : Exe != null && File.Exists(Exe) ? Exe : Launch);
}

/// <summary>Keeps the list of open windows, grouped by app.</summary>
public static class Apps
{
    public static readonly List<AppItem> Items = new();
    /// <summary>Every app on the dock, the ones in folders too.</summary>
    public static IEnumerable<AppItem> All => Items.SelectMany(i => i.Inside ?? (IEnumerable<AppItem>)new[] { i });
    public static readonly ConcurrentDictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase); // app id -> name
    public static readonly AppItem Files = new() { Kind = Kind.Files, Key = "files", Name = "File Explorer", Pinned = true };
    public static readonly AppItem Launcher = new() { Kind = Kind.Launcher, Key = "launcher", Name = "Apps", Pinned = true };
    public static readonly AppItem Trash = new() { Kind = Kind.Trash, Key = "trash", Name = "Recycle Bin", Pinned = true };
    public static IntPtr Active; public static string ActiveName = "Desktop"; public static AppItem ActiveApp; public static bool TrashFull;
    public static bool Fullscreen, Game; /* Game: and it isn't just a maximised window */ public static event Action Changed;
    static readonly ConcurrentDictionary<IntPtr, (string exe, string aumid)> ident = new(); /* the window buttons ask from a thread of their own */
    static readonly N.WinEventProc hook = OnEvent; static bool queued; static HashSet<IntPtr> seen = new(); static int lastSig;
    static readonly int me = Environment.ProcessId;

    public static void Start()
    {
        foreach (var i in new[] { Files, Launcher, Trash }) i.Appear.Snap(1);
        Items.Add(Files); Items.Add(Launcher);
        if (Config.I.Pins == null) { Config.I.Pins = SeedPins(); Config.Save(); }
        foreach (var p in Config.I.Pins) Items.Add(FromPin(p));
        N.SetWinEventHook(3, 3, 0, hook, 0, 0, 2);              // foreground
        N.SetWinEventHook(0x16, 0x17, 0, hook, 0, 0, 2);        // minimise
        N.SetWinEventHook(0x8000, 0x8003, 0, hook, 0, 0, 2);    // created, destroyed, shown, hidden
        N.SetWinEventHook(0x800C, 0x800C, 0, hook, 0, 0, 2);    // title
        N.SetWinEventHook(0x8017, 0x8018, 0, hook, 0, 0, 2);    // cloaked
        Ui.Every(2500, Refresh); Ui.Every(4000, () => Task.Run(Bin)); Task.Run(Bin);
        var t = new Thread(LoadKnown) { IsBackground = true, Name = "app list" }; t.SetApartmentState(ApartmentState.STA); t.Start();
        Refresh();
    }
    static void OnEvent(IntPtr h, uint ev, IntPtr hwnd, int obj, int child, uint th, uint time)
    {
        if (obj != 0 || child != 0) return;
        if (ev == 0x800C && hwnd != Active) return;
        // Windows reports every tooltip and button here; only react to real app windows opening, closing or changing
        bool mine = seen.Contains(hwnd); if (ev == 0x8001) ident.TryRemove(hwnd, out _); if (ev == 0x8000 || ev != 3 && !mine && (ev is 0x8001 or 0x8003 or 0x8017 || !IsAppWindow(hwnd))) return;
        if (ev == 3) Live.Front(); if (queued) return; queued = true; Ui.After(ev == 3 ? 15 : 90, () => { queued = false; Refresh(); });
    }

    public static void LoadKnown()
    {
        try
        {
            FindLinks(); // first, so apps never show up with the wrong icon
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic items = sh.NameSpace("shell:AppsFolder").Items(); int n = items.Count;
            for (int i = 0; i < n; i++) { dynamic it = items.Item(i); string path = it.Path, name = it.Name; if (!string.IsNullOrEmpty(path)) Known[path] = name; }
            Ui.Post(() => { foreach (var i in All) if (i.Aumid != null && Known.TryGetValue(i.Aumid, out var nm)) i.Name = nm; Icons.Reset(); Changed?.Invoke(); App.Search.AppsLoaded(); Log.Write("apps " + Known.Count); });
        }
        catch (Exception e) { Log.Write("app list: " + e.Message); }
    }

    // Start menu shortcuts by name: where to find the icon, and what to open. Steam games and older programs need these.
    static string bins; static int binBusy;
    /// <summary>Is there anything in the Recycle Bin? Counting it means Windows reads all of it, so that's only done after its folders have changed.</summary>
    static void Bin()
    {
        if (Interlocked.Exchange(ref binBusy, 1) == 1) return;
        try
        {
            using var me = System.Security.Principal.WindowsIdentity.GetCurrent(); var s = ""; foreach (var d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed) s += Directory.GetLastWriteTimeUtc(d.Name + "$Recycle.Bin\\" + me.User.Value).Ticks + "|"; if (s == bins) return;
            var i = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() }; if (N.SHQueryRecycleBin(null, ref i) != 0) return; bins = s; if (TrashFull != i.i64NumItems > 0) { TrashFull = i.i64NumItems > 0; Ui.Post(() => Changed?.Invoke()); }
        }
        catch (Exception e) { if (bins != "") { bins = ""; Log.Write("recycle bin: " + e.Message); } }
        finally { binBusy = 0; }
    }
    static readonly ConcurrentDictionary<string, (string icon, string open)> links = new(StringComparer.OrdinalIgnoreCase);
    static void FindLinks()
    {
        foreach (var root in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu })
            try
            {
                foreach (var f in Directory.EnumerateFiles(Environment.GetFolderPath(root), "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                {
                    var n = Path.GetFileNameWithoutExtension(f); var e = Path.GetExtension(f).ToLowerInvariant();
                    if (e == ".lnk") links.TryAdd(n, (Alive(f) ? f : null, f));
                    else if (e == ".url")
                    {
                        var l = File.ReadLines(f).Take(40).ToList(); string V(string k) => l.FirstOrDefault(x => x.StartsWith(k, StringComparison.OrdinalIgnoreCase))?[k.Length..].Trim();
                        var ic = V("IconFile="); var id = Regex.Match(V("URL=") ?? "", @"rungameid/(\d+)").Groups[1].Value; links.TryAdd(n, (File.Exists(ic) ? ic : SteamIcon(id), f));
                    }
                }
            }
            catch (Exception e) { Log.Write("start menu: " + e.Message); }
    }
    static bool Alive(string lnk) { var (exe, id) = ReadLink(lnk); return id != null || exe != null && (File.Exists(exe) || Directory.Exists(exe)); }
    static readonly string steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
    /// <summary>Steam keeps each game's small icon in its library cache under a long hashed name.</summary>
    static string SteamIcon(string id)
    {
        var d = steam == null || id == "" ? null : Path.Combine(steam.Replace('/', '\\'), @"appcache\librarycache", id); if (d == null || !Directory.Exists(d)) return null;
        return Directory.EnumerateFiles(d, "*.jpg").FirstOrDefault(p => Regex.IsMatch(Path.GetFileNameWithoutExtension(p), "^[0-9a-f]{40}$"));
    }
    /// <summary>Best icon and launch target for an installed app.</summary>
    public static (string icon, string open) Resolve(string id, string name) => !id.Contains('!') && links.TryGetValue(name, out var l) ? l : (@"shell:AppsFolder\" + id, @"shell:AppsFolder\" + id);

    // ---------- windows ----------

    public static bool IsAppWindow(IntPtr h)
    {
        if (!N.IsWindowVisible(h) || N.GetWindowTextLength(h) == 0 || N.Cloaked(h)) return false;
        long ex = (long)N.GetWindowLongPtr(h, -20);
        if ((ex & 0x40000) == 0 && ((ex & 0x80) != 0 || (ex & 0x08000000) != 0 || N.GetWindow(h, 4) != 0)) return false;
        N.GetWindowThreadProcessId(h, out uint pid); if (pid == me) return N.Class(h).StartsWith("HwndWrapper");
        var c = N.Class(h); return c is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow");
    }

    public static (string exe, string aumid) Identify(IntPtr h)
    {
        if (ident.TryGetValue(h, out var r)) return r;
        N.GetWindowThreadProcessId(h, out uint pid);
        if (N.Class(h) == "ApplicationFrameWindow") N.EnumChildWindows(h, (c, _) => { N.GetWindowThreadProcessId(c, out uint p2); if (p2 != pid) { pid = p2; return false; } return true; }, 0);
        string exe = null, id = null;
        var p = N.OpenProcess(0x1000, false, pid);
        if (p != 0)
        {
            var s = new StringBuilder(1024); int n = 1024; if (N.QueryFullProcessImageName(p, 0, s, ref n)) exe = s.ToString();
            var a = new StringBuilder(260); n = 260; if (N.GetApplicationUserModelId(p, ref n, a) == 0) id = a.ToString();
            N.CloseHandle(p);
        }
        id = WindowAppId(h) ?? id;
        return ident[h] = (Opener(exe), id);
    }
    /// <summary>Steam's window belongs to a helper that can't open Steam by itself, so what goes in the dock is Steam.</summary>
    static string Opener(string exe)
    {
        if (exe == null || !exe.EndsWith(@"\steamwebhelper.exe", StringComparison.OrdinalIgnoreCase)) return exe;
        for (var d = Path.GetDirectoryName(exe); d != null; d = Path.GetDirectoryName(d)) { var f = Path.Combine(d, "Steam.exe"); if (File.Exists(f)) return f; } return exe;
    }
    static PROPERTYKEY idKey = new() { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
    static string WindowAppId(IntPtr h)
    {
        var g = typeof(IPropertyStore).GUID; if (N.SHGetPropertyStoreForWindow(h, ref g, out var s) != 0 || s == null) return null;
        try { return Str(s); } finally { Marshal.ReleaseComObject(s); }
    }
    static string Str(IPropertyStore s) => Str(s, idKey);
    static string Str(IPropertyStore s, PROPERTYKEY key) { if (s.GetValue(ref key, out var v) != 0) return null; string r = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null; N.PropVariantClear(ref v); return string.IsNullOrEmpty(r) ? null : r; }

    static string NameOf(string exe, string aumid)
    {
        if (aumid != null && Known.TryGetValue(aumid, out var n)) return n;
        if (exe == null) return "App";
        try { var d = FileVersionInfo.GetVersionInfo(exe).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d.Trim(); } catch { }
        return Path.GetFileNameWithoutExtension(exe);
    }
    /// <summary>Browsers give each profile and each web app its own id: the browser's, then ".UserData.Profile1" or "._crx_" and more. This is that last part, or nothing for the browser itself.</summary>
    static string Who(string id) => id == null || id.Contains('!') ? "" : Regex.Match(id, @"\.(UserData\.|_crx_).+$", RegexOptions.IgnoreCase).Value;
    /// <summary>What such a window says about itself: its name, its picture and how to open it again. Only believed if that starts the same program, or one right beside it.</summary>
    static (string name, string open, string args, string pic) Self(IntPtr h, string exe)
    {
        var g = typeof(IPropertyStore).GUID; if (exe == null || N.SHGetPropertyStoreForWindow(h, ref g, out var s) != 0 || s == null) return default;
        try
        {
            string Get(int pid) { var k = new PROPERTYKEY { fmtid = idKey.fmtid, pid = (uint)pid }; return Str(s, k); } string name = Get(4), pic = Regex.Replace(Get(3) ?? "", @",-?\d+$", ""); var m = Regex.Match(Get(2) ?? "", @"^\s*(?:""([^""]+)""|(\S+))\s*(.*)$");
            var open = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value; if (!m.Success || !string.Equals(Path.GetDirectoryName(open), Path.GetDirectoryName(exe), StringComparison.OrdinalIgnoreCase) || !open.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(open)) return default;
            return (string.IsNullOrWhiteSpace(name) || name[0] == '@' ? null : name.Trim(), open, m.Groups[3].Value, pic.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) && File.Exists(pic) ? pic : null);
        }
        catch (Exception e) { Log.Write("window's own name: " + e.Message); return default; }
        finally { Marshal.ReleaseComObject(s); }
    }
    static string Squash(string s) => s == null ? "" : Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]", "");

    static bool Same(AppItem i, string exe, string id, string name)
    {
        if (i.Kind != Kind.App) return false;
        if (id != null && string.Equals(i.Aumid, id, StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.Equals(i.Who, Who(id), StringComparison.OrdinalIgnoreCase)) return false;
        if (exe != null && string.Equals(i.Exe, exe, StringComparison.OrdinalIgnoreCase)) return id == null || i.Aumid == null || !id.Contains('!');
        if (!i.Pinned) return false;
        var a = Squash(i.Name); return a.Length > 2 && (a == Squash(name) || exe != null && a == Squash(Path.GetFileNameWithoutExtension(exe)));
    }

    public static void Refresh()
    {
        var wins = new List<IntPtr>(); N.EnumWindows((h, _) => { if (IsAppWindow(h)) wins.Add(h); return true; }, 0);
        Rounding.Sync(wins); seen = new HashSet<IntPtr>(wins); foreach (var i in Items) i.Wins.Clear(); foreach (var i in All) i.Wins.Clear();
        foreach (var h in wins)
        {
            var cls = N.Class(h);
            if (cls is "CabinetWClass" or "ExploreWClass") { Files.Wins.Add(h); continue; }
            var (exe, id) = Identify(h); if (exe == null && id == null) continue;
            var name = NameOf(exe, id); var it = All.FirstOrDefault(i => Same(i, exe, id, name));
            if (it == null)
            {
                if (!Config.I.ShowRunning) { continue; }
                var self = Who(id) != "" ? Self(h, exe) : default;
                it = new AppItem { Key = id ?? exe, Name = self.name ?? name, Exe = exe, Aumid = id, Who = Who(id), Launch = id != null && id.Contains('!') ? @"shell:AppsFolder\" + id : self.open ?? exe, Args = self.args, Own = self.pic };
                Items.Add(it);
            }
            it.Exe ??= exe; it.Gone = false; it.Appear.To = 1; it.Wins.Add(h);
        }
        foreach (var i in Items) if (i.Inside != null) i.Wins.AddRange(i.Inside.SelectMany(k => k.Wins));
        foreach (var i in Items) { if (i.Wins.Count > 0 && i.BounceT >= 0 && !i.Settling) i.Land = true; if (i.Kind == Kind.App && !i.Pinned && i.Wins.Count == 0 && !i.Gone) { i.Gone = true; i.Appear.To = 0; } }

        var fg = N.GetForegroundWindow(); N.GetWindowThreadProcessId(fg, out uint fp);
        if (fp != me || N.Class(fg).StartsWith("HwndWrapper"))
        {
            Active = fg; ActiveApp = All.FirstOrDefault(i => i.Wins.Contains(fg));
            var c = fg == 0 ? "" : N.Class(fg);
            if (fp == me) ActiveName = "Flipside";
            else if (ActiveApp != null) ActiveName = ActiveApp.Name;
            else if (c is "Progman" or "WorkerW" or "Shell_TrayWnd" or "") ActiveName = "File Explorer";
            else if (IsAppWindow(fg)) { var (e, a) = Identify(fg); ActiveName = NameOf(e, a); }
        }
        if (IsFullscreen(fg) && !(NoSpace && OnlyMaximised(fg))) { Fullscreen = true; Game |= IsGame(fg); }
        var sig = new HashCode(); sig.Add(Active); sig.Add(ActiveName); foreach (var i in Items) { sig.Add(i.Key); sig.Add(i.Name); sig.Add(i.Gone); sig.Add(i.Appear.Moving); foreach (var h in i.Wins) sig.Add(h); }
        int now = sig.ToHashCode(); if (now != lastSig) { lastSig = now; Changed?.Invoke(); }
    }

    public static bool IsFullscreen(IntPtr h, Display on = null)
    {
        if (h == 0 || !N.IsWindowVisible(h) || N.IsIconic(h)) return false; N.GetWindowThreadProcessId(h, out uint pid); if (pid == Environment.ProcessId) return false;
        var c = N.Class(h); if (c is "Progman" or "WorkerW" or "Shell_TrayWnd" or "FlipsideSurface" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow" or "MultitaskingViewFrame" or "ForegroundStaging") return false;
        N.GetWindowRect(h, out var r); var m = (on ?? Gpu.Main).Now; if (!(r.L <= m.L && r.T <= m.T && r.R >= m.R && r.B >= m.B)) return false;
        return !N.IsZoomed(h) || ((long)N.GetWindowLongPtr(h, -16) & 0xC00000) == 0;
    }

    /// <summary>Some apps draw their own title bar and cover the whole screen when maximised. They look like a game, but they aren't one.</summary>
    static bool NoSpace => !Config.I.MenuBar || Config.I.BarHide != "Never"; // with no space kept for the bar those really do reach the top, and the bar and dock still have to come when the mouse asks
    static bool OnlyMaximised(IntPtr h) => N.IsZoomed(h) && ((long)N.GetWindowLongPtr(h, -16) & 0x40000) != 0;
    public static bool IsGame(IntPtr h) => IsFullscreen(h) && !OnlyMaximised(h);

    /// <summary>Which screens a game or video is covering completely right now. Some apps draw their own title bar and cover the whole screen when maximised: with games on, those don't count.</summary>
    public static HashSet<Display> Filled(bool games = false)
    {
        var full = new HashSet<Display>(); var fg = N.GetForegroundWindow(); bool Fills(IntPtr w, Display s) => IsFullscreen(w, s) && !((games || NoSpace) && OnlyMaximised(w)); foreach (var d in Gpu.Displays) if (Fills(fg, d)) full.Add(d);
        var left = Gpu.Displays.Where(d => !full.Contains(d)).ToList(); if (left.Count == 0) return full;
        // a video can fill one screen while you work on the other, so also look at the top window of each
        N.EnumWindows((h, _) =>
        {
            if (!IsAppWindow(h) || N.IsIconic(h) || N.Class(h) == "FlipsideSurface") return true; N.GetWindowRect(h, out var r); var d = left.Find(x => { var m = x.Now; int cx = (r.L + r.R) / 2, cy = (r.T + r.B) / 2; return cx >= m.L && cx < m.R && cy >= m.T && cy < m.B; });
            if (d == null) return true; left.Remove(d); if (Fills(h, d)) full.Add(d); return left.Count > 0;
        }, 0);
        return full;
    }

    /// <summary>True when an open window on the main screen touches this box.</summary>
    public static bool Covered(RECT box)
    {
        foreach (var i in Items) foreach (var h in i.Wins) if (!N.IsIconic(h) && N.IsWindow(h) && N.Frame(h).Hits(box)) return true;
        return false;
    }

    // ---------- actions ----------

    public static void Click(AppItem i)
    {
        if (i.Kind == Kind.Trash) { N.Open("explorer.exe", "shell:RecycleBinFolder"); return; }
        if (i.Kind == Kind.Launcher) { App.Search.Toggle("Apps"); return; }
        if (i.Wins.Count == 0) { Start(i); return; }
        if (i.Wins.Contains(Active) && !N.IsIconic(Active)) { WinAnim.Lower(Active); foreach (var h in i.Wins) if (h != Active) N.Set(h, 6); return; }
        WinAnim.Raise(i.Wins.FirstOrDefault(h => !N.IsIconic(h), i.Wins[0]));
    }
    public static void Start(AppItem i)
    {
        i.Jump();
        if (i.Kind == Kind.Files) N.Open("explorer.exe");
        else if (i.Launch != null) N.Open(i.Launch, i.Args); else if (i.Exe != null) N.Open(i.Exe);
    }
    /// <summary>The same as Start, but as administrator. It only hops once Windows has been told yes.</summary>
    public static void StartAsAdmin(AppItem i) { if (AsAdmin(i) is { } open) N.OpenAsAdmin(open, App.Host, ok => { if (!ok) return; i.Jump(); App.RedrawAll(); }); }
    /// <summary>What to open to start this app as administrator, or null if Windows can't do that with it.</summary>
    public static string AsAdmin(AppItem i) => i.Kind == Kind.App && string.IsNullOrEmpty(i.Args) ? AsAdmin(i.Launch ?? i.Exe) : null;
    const string Store = @"shell:AppsFolder\"; static PROPERTYKEY hostKey = new() { fmtid = idKey.fmtid, pid = 14 };
    public static string AsAdmin(string open)
    {
        if (string.IsNullOrEmpty(open)) return null; if (open.StartsWith(Store, StringComparison.OrdinalIgnoreCase)) return open.Contains('!') && Desktop(open) ? open : null;
        if (!open.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return Program(open) ? open : null; if (!File.Exists(open)) return null;
        var (exe, id) = ReadLink(open); return exe != null ? Program(exe) ? open : null : id?.Contains('!') == true ? AsAdmin(Store + id) : null; // the shortcut itself, so its arguments and folder still count
    }
    /// <summary>A program, and not a folder, a document, a link to a website or Flipside itself.</summary>
    static bool Program(string f) => Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".com" or ".bat" or ".cmd" or ".msc" && File.Exists(f) && !Path.GetFileName(f).Equals("Flipside.exe", StringComparison.OrdinalIgnoreCase);
    /// <summary>Some apps from the Store are ordinary programs inside, like Terminal. The others, like Calculator, live in a closed box that can't be opened as administrator.</summary>
    static bool Desktop(string app)
    {
        var g = typeof(IPropertyStore).GUID; if (N.SHGetPropertyStoreFromParsingName(app, 0, 0, ref g, out var s) != 0 || s == null) return false;
        try { if (s.GetValue(ref hostKey, out var v) != 0) return false; bool ok = v.vt == 19 && (int)v.p != 1; N.PropVariantClear(ref v); return ok; } finally { Marshal.ReleaseComObject(s); }
    }
    public static void SavePins()
    {
        Config.I.Pins = Items.Where(i => i.Kind is Kind.App or Kind.Folder && i.Pinned).Select(ToPin).ToList(); Config.Save();
    }
    static Pin ToPin(AppItem i) => new() { Name = i.Name, Exe = i.Exe, Aumid = i.Aumid, Launch = i.Launch, Args = i.Args, Own = i.Own, Items = i.Inside?.Select(ToPin).ToList() };
    static AppItem FromPin(Pin p)
    {
        if (Opener(p.Exe) is { } real && real != p.Exe) { if (p.Launch == null || p.Launch == p.Exe) p.Launch = real; p.Exe = real; p.Name = "Steam"; } // kept in the dock before 1.2.2
        var it = p.Items != null ? new AppItem { Kind = Kind.Folder, Key = "folder:" + Guid.NewGuid().ToString("N"), Name = p.Name ?? "Folder", Inside = p.Items.Select(FromPin).ToList(), Pinned = true } : new AppItem { Key = p.Aumid ?? p.Exe ?? p.Launch, Name = p.Name, Exe = p.Exe, Aumid = p.Aumid, Launch = p.Launch, Args = p.Args, Own = p.Own != null && File.Exists(p.Own) ? p.Own : null, Who = Who(p.Aumid), Pinned = true }; if (p.Items == null) Look(it); it.Appear.Snap(1); return it;
    }

    /// <summary>A shortcut can have a picture somebody chose, and say which profile of a browser it opens. Read again at every start, so a new picture shows up here too.</summary>
    static void Look(AppItem i)
    {
        if (i.Launch?.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) != true || !File.Exists(i.Launch)) return;
        try
        {
            var o = new ShellLink(); ((IPersistFile)o).Load(i.Launch, 0); var s = new StringBuilder(1024); ((IShellLinkW)o).GetIconLocation(s, 1024, out int n); var a = new StringBuilder(2048); ((IShellLinkW)o).GetArguments(a, 2048); Marshal.ReleaseComObject(o);
            if (i.Who == "" && Regex.Match(a.ToString(), @"--profile-directory=(?:""([^""]+)""|(\S+))") is { Success: true } m) { var who = Regex.Replace(m.Groups[1].Value + m.Groups[2].Value, "[^A-Za-z0-9]", ""); if (who != "Default") i.Who = ".UserData." + who; }
            var pic = Environment.ExpandEnvironmentVariables(s.ToString()); if (pic.Length == 0 || !File.Exists(pic)) return; string at = Path.GetDirectoryName(pic), home = i.Exe == null ? null : Path.GetDirectoryName(i.Exe);
            bool usual = i.Exe != null && pic.Equals(i.Exe, StringComparison.OrdinalIgnoreCase) ? n == 0 : home != null && ((at + "\\").StartsWith(home + "\\", StringComparison.OrdinalIgnoreCase) || (home + "\\").StartsWith(at + "\\", StringComparison.OrdinalIgnoreCase)) || at.Contains(@"\Windows\Installer", StringComparison.OrdinalIgnoreCase);
            if (!usual || i.Who != "") i.Own = i.Launch; // the ones programs come with are left to the way that finds the sharpest
        }
        catch (Exception e) { Log.Write("shortcut " + i.Launch + ": " + e.Message); }
    }
    /// <summary>Puts everything that is pinned to the Windows taskbar on the dock, except what's there already. Says how many that were.</summary>
    public static int TakePins()
    {
        int n = 0; foreach (var p in SeedPins()) if (Put(p)) n++;
        if (n > 0) { SavePins(); Refresh(); Changed?.Invoke(); } Log.Write($"taskbar apps: {n} added"); return n;
    }
    static AppItem Find(AppItem it)
    {
            bool Is(AppItem i) => i.Kind == Kind.App && (it.Aumid != null && string.Equals(i.Aumid, it.Aumid, StringComparison.OrdinalIgnoreCase) || it.Exe != null && string.Equals(i.Exe, it.Exe, StringComparison.OrdinalIgnoreCase) && string.Equals(i.Who, it.Who, StringComparison.OrdinalIgnoreCase) || it.Launch != null && string.Equals(i.Launch, it.Launch, StringComparison.OrdinalIgnoreCase));
            return All.FirstOrDefault(Is);
    }
    /// <summary>Keeps an app in the dock, unless it's there already.</summary>
    static bool Put(Pin p)
    {
        var it = FromPin(p); if (Find(it) is { } had) { if (had.Pinned) return false; had.Pinned = true; had.Gone = false; had.Appear.To = 1; had.Launch = it.Launch ?? had.Launch; had.Args = it.Args; had.Own ??= it.Own; return true; }
        it.Appear.Snap(0); it.Appear.To = 1; Items.Insert(Items.FindLastIndex(i => i.Pinned && i.Kind != Kind.Trash) + 1, it); return true;
    }
    static Pin PinOf(string id, string name)
    {
        var open = Resolve(id, name).open; if (!open.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return new Pin { Name = name, Launch = open, Aumid = id.StartsWith("steam:") || open.EndsWith(".url", StringComparison.OrdinalIgnoreCase) ? null : id };
        var (exe, own) = ReadLink(open); return new Pin { Name = name, Launch = open, Exe = exe, Aumid = own };
    }
    /// <summary>An app from the list of all apps: whether it's kept in the dock, and putting it there or taking it away.</summary>
    public static bool Kept(string id, string name) => Find(FromPin(PinOf(id, name)))?.Pinned == true;
    public static void Keep(string id, string name, bool on)
    {
        var p = PinOf(id, name); if (on) { if (!Put(p)) return; }
        else { if (Find(FromPin(p)) is not { } it) return; if (Items.FirstOrDefault(f => f.Inside?.Contains(it) == true) is { } f) { f.Inside.Remove(it); if (f.Inside.Count == 0) Items.Remove(f); } else { it.Pinned = false; if (it.Wins.Count == 0) { it.Gone = true; it.Appear.To = 0; } } }
        SavePins(); Refresh(); Changed?.Invoke(); App.RedrawAll();
    }

    // ---------- folders ----------

    /// <summary>Puts an app into a folder, or makes one out of two apps.</summary>
    public static AppItem PutIn(AppItem it, AppItem to)
    {
        if (it == to || it.Kind != Kind.App || to != null && to.Kind is not (Kind.App or Kind.Folder)) return null; int at = Items.IndexOf(to ?? it); if (at < 0) return null; it.Pinned = true; it.Shift.Snap(0); it.Gone = false;
        if (to?.Kind != Kind.Folder) { var f = new AppItem { Kind = Kind.Folder, Key = "folder:" + Guid.NewGuid().ToString("N"), Name = Free(), Inside = new(), Pinned = true }; f.Appear.Snap(1); Items[at] = f; if (to != null) { to.Pinned = true; to.Shift.Snap(0); f.Inside.Add(to); } to = f; }
        Items.Remove(it); to.Inside.Add(it); SavePins(); Refresh(); Changed?.Invoke(); return to;
        static string Free() { var n = "Folder"; for (int k = 2; Items.Any(i => i.Kind == Kind.Folder && i.Name == n); k++) n = "Folder " + k; return n; }
    }
    /// <summary>Puts an app from a folder back on the dock, next to it. A folder that's empty then goes away.</summary>
    public static void TakeOut(AppItem f, AppItem it) { int at = Items.IndexOf(f); if (at < 0 || !f.Inside.Remove(it)) return; it.Appear.Snap(0); it.Appear.To = 1; Items.Insert(at + 1, it); if (f.Inside.Count == 0) Items.Remove(f); SavePins(); Refresh(); Changed?.Invoke(); }
    public static void TakeApart(AppItem f) { int at = Items.IndexOf(f); if (at < 0) return; Items.RemoveAt(at); foreach (var i in f.Inside) { i.Appear.Snap(.3f); i.Appear.To = 1; } Items.InsertRange(at, f.Inside); SavePins(); Refresh(); Changed?.Invoke(); }
    public static void Drop(AppItem f) { Items.Remove(f); SavePins(); Refresh(); Changed?.Invoke(); }

    static List<Pin> SeedPins()
    {
        var l = new List<Pin>();
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        try
        {
            // Store apps pinned to the taskbar only live in this value, as app ids
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband");
            if (k?.GetValue("Favorites") is byte[] b)
                foreach (var off in new[] { 0, 1 })
                    foreach (Match m in Regex.Matches(Encoding.Unicode.GetString(b, off, (b.Length - off) & ~1), @"[A-Za-z0-9.\-]{3,60}_[a-z0-9]{13}![A-Za-z0-9.\-]{1,60}"))
                        if (!l.Any(p => p.Aumid == m.Value) && !m.Value.StartsWith("Microsoft.WindowsStore")) l.Add(new Pin { Name = m.Value.Split('_')[0].Split('.').Last(), Aumid = m.Value, Launch = @"shell:AppsFolder\" + m.Value });
        }
        catch (Exception e) { Log.Write("pins: " + e.Message); }
        if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*.lnk"))
            {
                var n = Path.GetFileNameWithoutExtension(f); if (n == "File Explorer") continue;
                var (exe, id) = ReadLink(f); l.Add(new Pin { Name = n, Launch = f, Exe = exe, Aumid = id });
            }
        return l;
    }
    public static (string exe, string id) ReadLink(string lnk)
    {
        try
        {
            var o = new ShellLink(); ((IPersistFile)o).Load(lnk, 0); var s = new StringBuilder(1024); ((IShellLinkW)o).GetPath(s, 1024, 0, 0);
            string id = Str((IPropertyStore)o); var exe = s.ToString(); var a = new StringBuilder(1024); ((IShellLinkW)o).GetArguments(a, 1024);
            var m = Regex.Match(a.ToString(), @"--processStart[ =]""?([^"" ]+\.exe)");
            if (m.Success && exe.EndsWith("Update.exe", StringComparison.OrdinalIgnoreCase))
            {
                // Discord-style updaters: find the real program in the newest app-x.y.z folder
                var root = Path.GetDirectoryName(exe); var real = Directory.GetDirectories(root, "app-*").OrderByDescending(Directory.GetLastWriteTime).Select(d => Path.Combine(d, m.Groups[1].Value)).FirstOrDefault(File.Exists);
                if (real != null) exe = real;
            }
            Marshal.ReleaseComObject(o); return (exe.Length > 0 ? exe : null, id);
        }
        catch (Exception e) { Log.Write("link " + lnk + ": " + e.Message); return (null, null); }
    }
}

/// <summary>Loads app icons and restyles them (colour, dark, clear glass, tinted).</summary>
public static partial class Icons
{
    public const int Size = 192;
    static readonly ConcurrentDictionary<string, byte[]> raw = new(); static readonly Dictionary<string, ID2D1Bitmap1> done = new();
    // Icons that are on the screen come first, then the ones about to scroll into view, then all the other apps, one at a time in the background.
    class Job { public string Key, Path, Style, Shape; public int Colour, Px, Round; public bool Shown, Taken; }
    static readonly Dictionary<string, Job> busy = new(); static readonly Queue<Job> now = new(), soon = new(), later = new(); static readonly object gate = new(); static int round; static string look;
    static Icons() { for (int i = 0; i < 2; i++) { bool spare = i == 0; var t = new Thread(() => Work(spare)) { IsBackground = true, Name = "icons" }; t.SetApartmentState(ApartmentState.STA); t.Start(); } }

    static void Work(bool spare)
    {
        while (true)
        {
            Job j = null; bool calm = false; lock (gate) while (j == null) { if (now.TryDequeue(out j) || soon.TryDequeue(out j) || spare && (calm = later.TryDequeue(out j))) { if (j.Taken) { j = null; calm = false; } else j.Taken = true; } else Monitor.Wait(gate); }
            if (calm) Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
            byte[] px = null; try { if (j.Round == round) { var r = j.Px == Size ? raw.GetOrAdd(j.Path, Load) : raw.TryGetValue(j.Path, out var had) ? had : Fetch(j.Path); px = r == null ? null : Bake(r, j.Style, j.Colour, j.Shape, j.Px); } } catch (Exception e) { Log.Write("icon " + e.Message); }
            lock (Gpu.Lock) { if (j.Round == round) { done[j.Key] = px == null ? null : Upload(px, j.Px, j.Px); busy.Remove(j.Key); if (j.Shown) Ui.Post(() => { foreach (var s in Surface.All) s.Dirty = true; }); } }
            if (calm) { Thread.CurrentThread.Priority = ThreadPriority.Normal; Thread.Sleep(8); }
        }
    }
    static byte[] Fetch(string path) { try { return Fetcher.Get(path); } catch { return Load(path); } }
    /// <summary>Whether any icon is still being made.</summary>
    public static bool Working { get { lock (gate) return busy.Count > 0; } }
    /// <summary>Lets go of the untouched originals. They're read again if the style changes.</summary>
    public static void Forget() => raw.Clear();
    static void Ask(string path, string style, int px, Queue<Job> q, bool shown)
    {
        var k = path + "|" + style + "|" + Config.I.IconShape + (style == "Tinted" ? Config.I.IconColour : 0) + "|" + px; if (done.ContainsKey(k)) return;
        lock (gate)
        {
            if (!busy.TryGetValue(k, out var j)) busy[k] = j = new Job { Key = k, Path = path, Style = style, Shape = Config.I.IconShape, Colour = Config.I.IconColour, Px = px, Round = round };
            else if (j.Shown || !shown && (q == later || soon.Contains(j))) return;
            if (shown) j.Shown = true; if (!j.Taken) { q.Enqueue(j); Monitor.PulseAll(gate); }
        }
    }

    public static void Reset() { lock (Gpu.Lock) { lock (gate) { round++; now.Clear(); soon.Clear(); later.Clear(); busy.Clear(); } foreach (var b in done.Values) b?.Dispose(); done.Clear(); } }
    /// <summary>After a change in Settings: only starts again if icons really look different now.</summary>
    public static bool Restyle() { var l = $"{Config.I.IconStyle}|{Config.I.IconShape}|{Config.I.IconColour}"; if (l == look) return false; bool first = look == null; look = l; Reset(); return !first; }

    /// <summary>Returns the styled icon, or null while it is still loading. Call with Gpu.Lock held.</summary>
    public static ID2D1Bitmap1 Get(string path, string style = null, int px = Size)
    {
        if (string.IsNullOrEmpty(path)) return null;
        style ??= Config.I.IconStyle; var k = path + "|" + style + "|" + Config.I.IconShape + (style == "Tinted" ? Config.I.IconColour : 0) + "|" + px;
        if (done.TryGetValue(k, out var b)) return b;
        Ask(path, style, px, now, true); return null;
    }
    /// <summary>Gets an icon ready before it is needed: "next" for one that is about to scroll into view. Call with Gpu.Lock held.</summary>
    public static void Prepare(string path, int px, bool next) { if (!string.IsNullOrEmpty(path)) Ask(path, Config.I.IconStyle, px, next ? soon : later, false); }
    public static unsafe ID2D1Bitmap1 Upload(byte[] px, int w, int h)
    {
        fixed (byte* p = px) return Gpu.Dc.CreateBitmap(new Vortice.Mathematics.SizeI(w, h), (IntPtr)p, (uint)(w * 4), new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied)));
    }

    /// <summary>For testing: draws the icon of every path in a list, without needing the dock.</summary>
    public static void Sheet(string list, string folder, string style, string shape)
    {
        int n = 0; foreach (var p in File.ReadAllLines(list)) { int i = n++; byte[] r = null, b = null; try { r = Load(p); b = r == null ? null : Bake(r, style, Config.I.IconColour, shape); } catch { } if (b == null) continue; Save(b, Size, "", true); if (!File.Exists(Path.Combine(folder, "..", "raw", $"{i:000}.png"))) Save(r, 256, "../raw/", false);
            void Save(byte[] px, int s, string sub, bool pre) { var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(s, s, 96, 96, pre ? System.Windows.Media.PixelFormats.Pbgra32 : System.Windows.Media.PixelFormats.Bgra32, null, px, s * 4))); using var f = File.Create(Path.Combine(folder, sub + $"{i:000}.png")); e.Save(f); } }
    }
    static byte[] Photo(string path)
    {
            using var s = File.OpenRead(path); System.Windows.Media.Imaging.BitmapSource b = System.Windows.Media.Imaging.BitmapDecoder.Create(s, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
            b = new System.Windows.Media.Imaging.FormatConvertedBitmap(new System.Windows.Media.Imaging.TransformedBitmap(b, new System.Windows.Media.ScaleTransform(256.0 / b.PixelWidth, 256.0 / b.PixelHeight)), System.Windows.Media.PixelFormats.Bgra32, null, 0); var q = new byte[256 * 256 * 4]; b.CopyPixels(new System.Windows.Int32Rect(0, 0, Math.Min(256, b.PixelWidth), Math.Min(256, b.PixelHeight)), q, 1024, 0); return q;
    }
    internal static byte[] Load(string path)
    {
        if (OwnIcon.Mine(path)) return OwnIcon.Load(path); if (path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)) return Photo(path);
        var g = typeof(IShellItemImageFactory).GUID; N.SHCreateItemFromParsingName(path, 0, ref g, out var f);
        try { if (f.GetImage(new SIZE { W = 256, H = 256 }, 0x4, out var hb) != 0) return null; try { return Bits(hb, 256); } finally { N.DeleteObject(hb); } }
        finally { Marshal.ReleaseComObject(f); }
    }
    static byte[] Bits(IntPtr hb, int want)
    {
        N.GetObject(hb, Marshal.SizeOf<BITMAP>(), out var bm); int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
        var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 }; var b = new byte[w * h * 4];
        var dc = N.CreateCompatibleDC(0); N.GetDIBits(dc, hb, 0, (uint)h, b, ref bi, 0); N.DeleteDC(dc);
        bool any = false; for (int i = 3; i < b.Length && !any; i += 4) any = b[i] != 0; if (!any) for (int i = 3; i < b.Length; i += 4) b[i] = 255;
        if (w == want && h == want) return b;
        var o = new byte[want * want * 4]; float s = Math.Max(w, h) / (float)want;
        for (int y = 0; y < want; y++) for (int x = 0; x < want; x++) { int sx = (int)((x + .5f) * s), sy = (int)((y + .5f) * s); if (sx < w && sy < h) Buffer.BlockCopy(b, (sy * w + sx) * 4, o, (y * want + x) * 4, 4); }
        return o;
    }
    /// <summary>Turns another program's tray icon into pixels.</summary>
    public static byte[] FromHIcon(IntPtr icon, int s)
    {
        var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = s, biHeight = -s, biPlanes = 1, biBitCount = 32 }; var dc = N.CreateCompatibleDC(0);
        var bmp = N.CreateDIBSection(dc, ref bi, 0, out var bits, 0, 0); var old = N.SelectObject(dc, bmp); bool ok = N.DrawIconEx(dc, 0, 0, icon, s, s, 0, 0, 3);
        var b = new byte[s * s * 4]; Marshal.Copy(bits, b, 0, b.Length); N.SelectObject(dc, old); N.DeleteObject(bmp); N.DeleteDC(dc);
        if (!ok) return null; bool any = false; for (int i = 3; i < b.Length && !any; i += 4) any = b[i] != 0;
        if (!any) for (int i = 0; i < b.Length; i += 4) if ((b[i] | b[i + 1] | b[i + 2]) != 0) b[i + 3] = 255;
        return b;
    }

    static float Lum(float r, float g, float b) => r * .299f + g * .587f + b * .114f;
    static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>Turns an icon into a grid of dots, bigger where the picture is stronger.</summary>
    static byte[] Dots(byte[] m, int O)
    {
        if (m == null) return null; const int n = 17; float cell = O / (float)n; var o = new byte[O * O * 4];
        for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
            {
                int x0 = (int)(i * cell), x1 = (int)((i + 1) * cell), y0 = (int)(j * cell), y1 = (int)((j + 1) * cell); double sum = 0; for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) sum += m[(y * O + x) * 4 + 2]; float v = (float)(sum / ((x1 - x0) * (y1 - y0) * 255.0)); if (v < .09f) continue;
                float r = cell * Math.Min(.46f, .50f * MathF.Sqrt(v)), cx = (i + .5f) * cell, cy = (j + .5f) * cell, a = Math.Min(1, .5f + .6f * v); for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) { float d = MathF.Sqrt((x + .5f - cx) * (x + .5f - cx) + (y + .5f - cy) * (y + .5f - cy)); byte q = (byte)(255 * a * Math.Clamp(r - d + .5f, 0, 1)); int k = (y * O + x) * 4; o[k] = o[k + 1] = o[k + 2] = o[k + 3] = q; }
            }
        return o;
    }
    static byte[] Bake(byte[] src, string style, int colour, string shape, int O = Size)
    {
        if (Extra(style)) return BakeExtra(src, style, shape, O); if (style == "Dotted") return Dots(Bake(src, "Transparent", colour, shape, O), O);
        const int N0 = 256;
        int x0 = N0, y0 = N0, x1 = -1, y1 = -1; double cover = 0;
        for (int y = 0; y < N0; y++) for (int x = 0; x < N0; x++) { int a = src[(y * N0 + x) * 4 + 3]; if (a > 20) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); } cover += a / 255.0; }
        if (x1 < x0) return null;
        // Windows puts very small icons in the middle of a thin empty frame: use just the icon
        if (x1 - x0 > 200 && y1 - y0 > 200)
        {
            bool empty = true; int fx0 = x0 + 6, fy0 = y0 + 6, fx1 = x1 - 6, fy1 = y1 - 6, wide = (x1 - x0) / 5; for (int y = fy0; y <= fy1 && empty; y += 2) for (int x = fx0; x <= fx1; x += 2) if ((x < fx0 + wide || x > fx1 - wide || y < fy0 + wide || y > fy1 - wide) && src[(y * N0 + x) * 4 + 3] > 20) { empty = false; break; }
            if (empty) { int a0 = N0, b0 = N0, a1 = -1, b1 = -1; double c2 = 0; for (int y = fy0; y <= fy1; y++) for (int x = fx0; x <= fx1; x++) { int a = src[(y * N0 + x) * 4 + 3]; if (a > 20) { a0 = Math.Min(a0, x); a1 = Math.Max(a1, x); b0 = Math.Min(b0, y); b1 = Math.Max(b1, y); } c2 += a / 255.0; } if (a1 - a0 > 8 && b1 - b0 > 8) { (x0, x1, y0, y1, cover) = (a0, a1, b0, b1, c2); } }
        }
        float bw = x1 - x0 + 1, bh = y1 - y0 + 1; float side = Math.Max(bw, bh), cx = (x0 + x1 + 1) / 2f, cy = (y0 + y1 + 1) / 2f;
        double solid = cover / (bw * bh); bool disc = solid is > .74 and < .83 && bw / bh is > .95f and < 1.05f; // round badge, like Discord's
        if (disc) { int bad = 0, all = 0; for (int y = y0; y <= y1; y += 2) for (int x = x0; x <= x1; x += 2) { float d = MathF.Sqrt((x + .5f - cx) * (x + .5f - cx) + (y + .5f - cy) * (y + .5f - cy)) / (side / 2); all++; bool there = src[(y * N0 + x) * 4 + 3] > 128; if (there ? d > 1.05f : d < .93f) bad++; } disc = bad < all * .02f; } // and not a hexagon or a cube
        bool plate = (solid > .865 || disc) && bw / bh is > .85f and < 1.18f;

        (float r, float g, float b, float a) At(float fx, float fy)
        {
            // straight-alpha bilinear sample
            fx -= .5f; fy -= .5f; int ix = (int)MathF.Floor(fx), iy = (int)MathF.Floor(fy); float tx = fx - ix, ty = fy - iy; float r = 0, g = 0, b = 0, a = 0;
            for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++) { int px = ix + i, py = iy + j; if (px < 0 || py < 0 || px >= N0 || py >= N0) continue; float w = (i == 0 ? 1 - tx : tx) * (j == 0 ? 1 - ty : ty); int k = (py * N0 + px) * 4; b += src[k] * w; g += src[k + 1] * w; r += src[k + 2] * w; a += src[k + 3] * w; }
            if (a < 1) return (0, 0, 0, 0); return (Math.Min(1, r / a), Math.Min(1, g / a), Math.Min(1, b / a), a / 255f);
        }

        bool mono = style is "Transparent" or "Tinted"; bool bare = shape == "No tile" && !mono;
        float lo = 0, hi = 1; (float r, float g, float b)[] bg = null; float far = 1; bool picture = false;
        if (mono)
        {
            var ls = new List<float>(); for (int y = y0; y <= y1; y += 3) for (int x = x0; x <= x1; x += 3) { var c = At(x + .5f, y + .5f); if (c.a > .5f) ls.Add(Lum(c.r, c.g, c.b)); }
            ls.Sort(); if (ls.Count > 0) { lo = ls[(int)(ls.Count * .04f)]; hi = ls[(int)(ls.Count * .96f)]; }
            if (plate)
            {
                // colour of the icon's own background, measured near each of its four sides
                bg = new (float, float, float)[4]; float inset = side * .085f; float spread = 0;
                for (int s = 0; s < 4; s++)
                {
                    var l = new List<(float r, float g, float b)>();
                    for (int q = -6; q <= 6; q++) { float off = q / 6f * side * .24f; var c = s switch { 0 => At(cx + off, y0 + inset), 1 => At(x1 - inset, cy + off), 2 => At(cx + off, y1 - inset), _ => At(x0 + inset, cy + off) }; if (c.a > .6f) l.Add((c.r, c.g, c.b)); }
                    if (l.Count == 0) { picture = true; break; }
                    l.Sort((a, b) => Lum(a.r, a.g, a.b).CompareTo(Lum(b.r, b.g, b.b))); bg[s] = l[l.Count / 2];
                    spread = Math.Max(spread, Lum(l[^1].r, l[^1].g, l[^1].b) - Lum(l[0].r, l[0].g, l[0].b));
                }
                if (spread > .42f) picture = true;
                if (!picture) { var ds = new List<float>(); for (int y = y0; y <= y1; y += 3) for (int x = x0; x <= x1; x += 3) { var c = At(x + .5f, y + .5f); if (c.a > .8f) ds.Add(Dist(c, x, y)); } ds.Sort(); far = ds.Count > 0 ? ds[(int)(ds.Count * .985f)] : 0; if (far < .10f) picture = true; }
                if (disc && picture) { plate = picture = false; }
            }
            else disc = false;
        }
        bool pale = false; if (!mono && !plate) { double sl = 0, sa = 0; for (int y = y0; y <= y1; y += 3) for (int x = x0; x <= x1; x += 3) { var c = At(x + .5f, y + .5f); sl += Lum(c.r, c.g, c.b) * c.a; sa += c.a; } pale = sl / Math.Max(1, sa) > .88; } // white logos need a dark tile
        float Dist((float r, float g, float b, float a) c, float x, float y)
        {
            float u = Math.Clamp((x - x0) / bw, 0, 1), v = Math.Clamp((y - y0) / bh, 0, 1); float wt = 1 - v, wb = v, wl = 1 - u, wr = u;
            float r = (bg[0].r * wt + bg[2].r * wb + bg[3].r * wl + bg[1].r * wr) / 2, g = (bg[0].g * wt + bg[2].g * wb + bg[3].g * wl + bg[1].g * wr) / 2, b = (bg[0].b * wt + bg[2].b * wb + bg[3].b * wl + bg[1].b * wr) / 2;
            return MathF.Sqrt((c.r - r) * (c.r - r) + (c.g - g) * (c.g - g) + (c.b - b) * (c.b - b));
        }

        // a proper rounded square, rather than something like a folder or a shield
        bool block = plate && !disc; if (block) { int bad = 0, all = 0; for (float q = -.6f; q <= .6f; q += .05f) for (int e = 0; e < 4; e++) { float o1 = q * side / 2, inn = side * .02f; var c = e switch { 0 => At(cx + o1, y0 + inn), 1 => At(cx + o1, y1 + 1 - inn), 2 => At(x0 + inn, cy + o1), _ => At(x1 + 1 - inn, cy + o1) }; all++; if (c.a < .8f) bad++; } block = bad <= all * .02f; }
        // an icon with its own background is carried on into the corners of the tile, so no dark edges show
        (float r, float g, float b, float a) Filled(float fx, float fy)
        {
            var c = At(fx, fy); float dx = fx - cx, dy = fy - cy, d = MathF.Sqrt(dx * dx + dy * dy); if (d < side * .3f) return c;
            if (disc) { float lim = side * .455f; if (d <= lim) return c; float k = lim / d; return At(cx + dx * k, cy + dy * k); }
            if (!block || c.a > .985f) return c; float cornerness = Math.Min(Math.Abs(dx), Math.Abs(dy)) / (side / 2); if (cornerness < .62f) return c;
            for (float back = 2; back < side * .16f; back += 2) { float k = (d - back) / d; var e = At(cx + dx * k, cy + dy * k); if (e.a > .985f) { k = (d - back - 2) / d; e = At(cx + dx * k, cy + dy * k); if (e.a < .9f) return c; float a = c.a; return (c.r * a + e.r * (1 - a), c.g * a + e.g * (1 - a), c.b * a + e.b * (1 - a), 1); } }
            return c;
        }
        // a logo without a background is made as large as it can be without touching the edge of the tile
        float Fit()
        {
            const float most = .90f, least = .66f; float s = most;
            for (int y = y0; y <= y1; y += 2) for (int x = x0; x <= x1; x += 2) if (src[(y * N0 + x) * 4 + 3] > 90) while (s > least) { float k = O * s / side; if (Mask(O / 2f + (x + .5f - cx) * k, O / 2f + (y + .5f - cy) * k, O, shape, O * .055f) > .5f) break; s -= .01f; }
            return s;
        }

        float tr = ((colour >> 16) & 255) / 255f, tg = ((colour >> 8) & 255) / 255f, tb = (colour & 255) / 255f;
        if (disc && !mono) plate = false; bool full = plate && !(mono && !picture); float share = bare ? .98f : full ? 1f : disc ? 1.02f : plate ? .98f : Fit(); bool carry = !mono && !bare && (full || disc); float step = side / (O * share);
        var f = new float[O * O * 4];
        Parallel.For(0, O, y =>
        {
            for (int x = 0; x < O; x++)
            {
                float R = 0, G = 0, B = 0, Al = 0;
                for (int k = 0; k < 4; k++)
                {
                    float sx = cx + (x + .25f + (k & 1) * .5f - O / 2f) * step, sy = cy + (y + .25f + (k >> 1) * .5f - O / 2f) * step; var c = carry ? Filled(sx, sy) : At(sx, sy); if (c.a <= 0) continue;
                    float a = c.a, v;
                    if (mono)
                    {
                        float lum = Lum(c.r, c.g, c.b);
                        if (plate && !picture) { a *= Smooth(.22f, .62f, Dist(c, sx, sy) / far); v = .84f + .16f * lum; }
                        else if (picture) { v = .30f + .70f * lum; a *= .92f; }
                        else v = hi - lo < .14f ? 1 : .50f + .50f * Math.Clamp((lum - lo) / (hi - lo), 0, 1);
                        if (style == "Tinted") { float m = .45f + v * .75f; R += Math.Min(1, tr * m + (v - .8f) * .3f) * a; G += Math.Min(1, tg * m + (v - .8f) * .3f) * a; B += Math.Min(1, tb * m + (v - .8f) * .3f) * a; }
                        else { R += v * a; G += v * a; B += v * a; }
                    }
                    else { R += c.r * a; G += c.g * a; B += c.b * a; }
                    Al += a;
                }
                int i = (y * O + x) * 4; f[i] = B / 4; f[i + 1] = G / 4; f[i + 2] = R / 4; f[i + 3] = Al / 4;
            }
        });

        var o = new byte[O * O * 4]; bool glassTile = style == "Transparent";
        Parallel.For(0, O, y =>
        {
            for (int x = 0; x < O; x++)
            {
                int i = (y * O + x) * 4; float a = f[i + 3], r = f[i + 2], g = f[i + 1], b = f[i];
                if (!glassTile && !bare)
                {
                    // solid tile behind the icon, light or dark
                    float v = y / (float)O; float t = style == "Default" && !pale ? 1 - .07f * v : .20f - .09f * v; float k = 1 - a; r += t * k; g += t * k; b += t * 1.02f * k; a = 1;
                }
                float m = bare ? 1 : glassTile && !(plate && picture) ? 1 : Mask(x + .5f, y + .5f, O, shape);
                if (!glassTile && !bare) { float rim = Mask(x + .5f, y + .5f, O, shape) - Mask(x + .5f, y + .5f, O, shape, 2.4f); float s = rim * (.10f + .22f * (1 - y / (float)O)); r += s * (1 - r); g += s * (1 - g); b += s * (1 - b); }
                o[i] = B8(b * m); o[i + 1] = B8(g * m); o[i + 2] = B8(r * m); o[i + 3] = B8(a * m);
            }
        });
        return o;
        static byte B8(float v) => (byte)(Math.Clamp(v, 0, 1) * 255 + .5f);
    }
    static float Mask(float x, float y, int O, string shape, float inset = 0)
    {
        if (Shapes.Odd(shape)) return Shapes.Mask(shape, x, y, O, inset); bool circle = shape == "Circles";
        float h = O / 2f - inset; float dx = Math.Abs(x - O / 2f), dy = Math.Abs(y - O / 2f);
        if (circle) return Math.Clamp(h - MathF.Sqrt(dx * dx + dy * dy) + .5f, 0, 1);
        float r = O * .31f; float qx = Math.Max(dx - h + r, 0), qy = Math.Max(dy - h + r, 0); const float n = 2.6f;
        float d = Math.Max(dx, dy) - h; if (qx > 0 && qy > 0) d = MathF.Pow(MathF.Pow(qx, n) + MathF.Pow(qy, n), 1 / n) - r;
        return Math.Clamp(.5f - d, 0, 1);
    }
}
