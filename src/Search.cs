using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Vortice.Mathematics;
using Windows.ApplicationModel.DataTransfer;

namespace Flipside;

public class Found { public string Type, Title, Sub, IconPath, Sym, Tag, Folder, App /* the id of an app, so it can be kept in the dock */; public Action Act; public float Score; }

/// <summary>The search box in the middle of the screen: apps, settings, files, actions, clipboard and the web.</summary>
public class Search : Surface
{
    const float WW = 620, M = 52, Head = 58, Row = 54;
    protected override bool TakesFocus => true;
    string q = ""; int caret; bool all; int sel; string filter; float scroll; long blink; int asked;
    List<Found> found = new(); List<Found> files = new(), clips = new(); readonly Spring open = new(0, 380, 30), height = new(Head, 420, 38), selY = new(0, 620, 46), scr = new(0, 420, 40);
    public Search() : base("Flipside Search", Gpu.Mon.L + (int)((Gpu.Mon.W / Gpu.Scale - WW - M * 2) / 2 * Gpu.Scale), Gpu.Mon.T + (int)((Gpu.Mon.H / Gpu.Scale * .20f - M) * Gpu.Scale), (int)((WW + M * 2) * Gpu.Scale), (int)((560 + M * 2) * Gpu.Scale)) { }

    protected override bool ClosesSoftly => true; protected override bool Closed => open.V < .03f;
    protected override void BeginClose() { (open.K, open.D, height.K, height.D) = (330, 36, 1100, 62); open.To = 0; height.To = Head; }

    static readonly string[] Order = { "Apps", "Settings", "Files", "Actions", "Clipboard", "Web" };

    /// <summary>Opens on the screen it was asked for on, or the one the mouse is on.</summary>
    public void Toggle(string startFilter = null, Display on = null)
    {
        if (Visible) { Hide(); return; }
        adding = false; kept.Clear(); App.ClosePopovers(); App.Preview.Hide(); q = ""; caret = 0; all = false; sel = 0; filter = startFilter; files.Clear(); clips.Clear(); scr.Snap(0); scroll = 0; if (OnScreen) HideNow(); Put(on ?? (Config.I.AllScreens ? Under() : Gpu.Main)); (open.K, open.D, height.K, height.D) = (380, 30, 420, 38); open.Snap(0); open.To = 1; Update(); height.Snap(height.To); blink = Clock.Now; N.GetCursorPos(out still); Show(); App.OpenedAt = Clock.Now;
        if (Config.I.SearchClipboard) LoadClips();
    }
    bool adding; readonly Dictionary<string, bool> kept = new();
    /// <summary>All the apps, but a click puts one in the dock instead of opening it, and it stays open so you can pick a few.</summary>
    public void Adding(Display on) { if (Visible) HideNow(); Toggle("Apps", on); adding = true; Dirty = true; }
    bool Kept(Found f) { if (f.App == null) return false; if (!kept.TryGetValue(f.App, out var k)) kept[f.App] = k = Apps.Kept(f.App, f.Title); return k; }
    void Keep(Found f) { bool on = !Kept(f); Apps.Keep(f.App, f.Title, on); kept[f.App] = on; Dirty = true; }
    void More(Found f)
    {
        if (f.App == null) return; N.GetCursorPos(out var p); var open = Apps.Resolve(f.App, f.Title).open; var m = new List<MenuItem> { new("Open", () => { Hide(); f.Act?.Invoke(); }) };
        if (Apps.AsAdmin(open) != null) m.Add(new("Run as administrator", () => { Hide(); N.OpenAsAdmin(open, App.Host, _ => { }); })); m.Add(MenuItem.Line); m.Add(new(Kept(f) ? "Remove from Dock" : "Keep in Dock", () => Keep(f))); App.Popup.Open(this, m, p.X, p.Y, false);
    }
    void Tick(float x, float y) { Fill(x, y, 18, 18, 9, Theme.Blue); Sym("\uE73E", x + 9, y + 9, 10, White()); }
    static Display Under() { N.GetCursorPos(out var p); return Gpu.At(p.X, p.Y); }
    void Put(Display d) { if (Film.On) return; D = d; Place(d.Mon.L + (int)((d.Mon.W / S - WW - M * 2) / 2 * S), d.Mon.T + (int)((d.Mon.H / S * .20f - M) * S), (int)((WW + M * 2) * S), (int)((560 + M * 2) * S)); }
    public void Demo(string s) { if (!Visible) Toggle(); q = s; caret = s.Length; Changed(); }
    POINT still; bool Moved_() { N.GetCursorPos(out var p); return p.X != still.X || p.Y != still.Y; } // a mouse that just happens to sit there shouldn't pick a row
    public void AppsLoaded() { if (Visible) Update(); WarmSoon(); }
    /// <summary>Gets every app's icon ready in the background, so opening and scrolling the apps never shows them popping in.</summary>
    public void WarmSoon() { int mine = ++warm; Ui.After(1200, () => Warm(mine)); }
    int warm; void Warm(int mine)
    {
        if (mine != warm) return; if (Apps.Fullscreen) { Ui.After(5000, () => Warm(mine)); return; } // not while a game is running
        var l = AllApps(); lock (Gpu.Lock) foreach (var f in l) Icons.Prepare(f.IconPath, Px(48), false);
    }
    int Px(float s) => s * S <= 96 ? 96 : Icons.Size; // small icons don't need the big picture the dock uses
    static List<Found> AllApps() => Apps.Known.Where(p => !Regex.IsMatch(p.Value, "uninstall|readme|release notes", RegexOptions.IgnoreCase)).Select(p => AppHit(p.Key, p.Value, 1)).OrderBy(f => f.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    bool GridMode => q.Length == 0 && filter == "Apps";

    protected override bool Message(uint m, IntPtr w, IntPtr l, ref IntPtr r)
    {
        switch (m)
        {
            case 0x06: if (((long)w & 0xFFFF) == 0 && Visible && !App.Hold && Clock.Now - App.OpenedAt > 250) Hide(); return false;
            case 0x10: Hide(); return true; // Alt+F4
            case 0x100 or 0x102 or 0x104 when !Visible: return true;
            case 0x102:
                char c = (char)w; if (c >= ' ' && c != 127) { if (all) { q = ""; caret = 0; } q = q.Insert(caret, c.ToString()); caret++; Changed(); } return true;
            case 0x100 when (int)w == 0x1B && ((long)l & 0x40000000) != 0: return true; // a held or stuck Escape only counts once
            case 0x100 or 0x104: Key((int)w); return m == 0x100;
            case 0x7B: return true;
        }
        return false;
    }
    void Key(int k)
    {
        bool ctrl = N.GetKeyState(0x11) < 0; blink = Clock.Now; Dirty = true;
        switch (k)
        {
            case 0x1B: if (q.Length > 0) { q = ""; caret = 0; Changed(); } else Hide(); break;
            case 0x0D: Run(sel); break;
            case 0x26: Move(GridMode ? -Cols : -1); break; case 0x28: Move(GridMode ? Cols : 1); break;
            case 0x09: NextFilter(N.GetKeyState(0x10) < 0 ? -1 : 1); break;
            case 0x25: if (GridMode) Move(-1); else { all = false; caret = ctrl ? 0 : Math.Max(0, caret - 1); } break; case 0x27: if (GridMode) Move(1); else { all = false; caret = ctrl ? q.Length : Math.Min(q.Length, caret + 1); } break;
            case 0x24: caret = 0; all = false; break; case 0x23: caret = q.Length; all = false; break;
            case 0x08: if (all) { q = ""; caret = 0; } else if (caret > 0) { int s = ctrl ? Math.Max(0, q.LastIndexOf(' ', Math.Max(0, caret - 2)) + 1) : caret - 1; q = q.Remove(s, caret - s); caret = s; } Changed(); break;
            case 0x2E: if (all) { q = ""; caret = 0; } else if (caret < q.Length) q = q.Remove(caret, 1); Changed(); break;
            case 0x41 when ctrl: all = q.Length > 0; break;
            case 0x43 when ctrl: if (q.Length > 0) SetClip(q); break;
            case 0x56 when ctrl: try { var t = System.Windows.Clipboard.GetText(); if (!string.IsNullOrEmpty(t)) { t = Regex.Replace(t, @"\s+", " ").Trim(); if (all) { q = ""; caret = 0; } q = q.Insert(caret, t); caret += t.Length; Changed(); } } catch { } break;
        }
    }
    static void SetClip(string s) { try { System.Windows.Clipboard.SetText(s); } catch (Exception e) { Log.Write("clipboard: " + e.Message); } }
    void Move(int d) { if (found.Count == 0) return; sel = Math.Clamp(sel + d, 0, found.Count - 1); Reveal(); Dirty = true; }
    void NextFilter(int d) { var t = Types(); if (t.Count == 0) return; int i = filter == null ? -1 : t.IndexOf(filter); i += d; filter = i < 0 || i >= t.Count ? null : t[i]; sel = 0; Update(); }
    void Run(int i) { if (i < 0 || i >= found.Count) return; var f = found[i]; if (adding && f.App != null) { Keep(f); return; } Hide(); f.Act?.Invoke(); Tips.Did("search"); if (f.Type == "Clipboard") Tips.Did("copied"); if (f.Title.StartsWith('=')) Tips.Did("sums"); }
    void Changed()
    {
        all = false; blink = Clock.Now; N.GetCursorPos(out still); if (q.Length == 0) { files.Clear(); if (filter != "Apps") filter = null; } sel = 0; scr.Snap(0); Update(); int mine = ++asked; var text = q;
        if (Config.I.SearchFiles && q.Trim().Length >= 2) Ui.After(110, () => { if (mine == asked && Visible) Task.Run(() => { var l = FileSearch(text.Trim()); Ui.Post(() => { if (mine == asked) { files = l; Update(); } }); }); }); else files.Clear();
    }

    // ---------- finding things ----------

    /// <summary>Finds Flipside's own words in English and in the language that was picked.</summary>
    static float Named(string name, string q) { float s = Match(name, q); var t = L.T(name); return ReferenceEquals(t, name) ? s : Math.Max(s, Match(t, q)); }
    static float Match(string name, string q)
    {
        if (string.IsNullOrEmpty(name)) return 0; int i = name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase);
        if (i == 0) return name.Length == q.Length ? 1.1f : 1 - Math.Min(.12f, (name.Length - q.Length) * .004f); if (i > 0) return !char.IsLetterOrDigit(name[i - 1]) ? .82f : .55f;
        var ini = string.Concat(name.Split(' ', '-').Where(p => p.Length > 0).Select(p => p[0])); if (q.Length > 1 && ini.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return .75f;
        var parts = q.Split(' ', StringSplitOptions.RemoveEmptyEntries); return parts.Length > 1 && parts.All(p => name.Contains(p, StringComparison.CurrentCultureIgnoreCase)) ? .7f : 0;
    }
    static readonly (string n, string s, string u, string g)[] Sets = {
        ("Default apps","Browser, music, player","defaultapps","\uE7AC"),("Display","Resolution, scale, HDR","display","\uE7F4"),("Sound settings","Speakers, microphone","sound","\uE767"),("Wi-Fi settings","Networks","network-wifi","\uE701"),("Bluetooth & devices","Headphones, mice, phones","bluetooth","\uE702"),("Background","Wallpaper","personalization-background","\uE91B"),("Colours","Dark mode, accent","colors","\uE790"),("Themes","Windows themes","themes","\uE771"),("Lock screen","Picture, status","lockscreen","\uE72E"),("Taskbar","Icons, behaviour","taskbar","\uE75B"),("Start menu","Layout, folders","personalization-start","\uE8FC"),("Installed apps","Uninstall, change","appsfeatures","\uE71D"),("Startup apps","What opens at sign-in","startupapps","\uE7B5"),("Windows Update","Get updates","windowsupdate","\uE895"),("Storage","Free up space","storagesense","\uEDA2"),("Notifications","Alerts, do not disturb","notifications","\uEA8F"),("Power","Screen and sleep times","powersleep","\uE7E8"),("Mouse","Speed, buttons","mousetouchpad","\uE962"),("Keyboard","Typing, shortcuts","typing","\uE765"),("Date & time","Time zone, clock","dateandtime","\uE787"),("Language","Region, keyboards","regionlanguage","\uE774"),("Accounts","Your info","yourinfo","\uE77B"),("Privacy","Permissions","privacy","\uE72E"),("Gaming","Game mode, captures","gaming-gamebar","\uE7FC"),("Night light settings","Warmer colours","nightlight","\uF08C"),("Multitasking","Snap, desktops","multitasking","\uE7C4"),("About this PC","Specs, name","about","\uE946"),("Troubleshoot","Fix problems","troubleshoot","\uE90F"),("Fonts","Add and view fonts","fonts","\uE8D2"),("Accessibility","Text size, contrast","easeofaccess","\uE776"),("Printers & scanners","Add a printer","printers","\uE749"),("VPN","Private networks","network-vpn","\uE705") };
    static List<Found> acts; static List<Found> Acts => acts ??= new() {
        Do("Dark Mode","Switch light and dark","\uE793",()=>Theme.Set(!Theme.Light)), Do("Night Light","Warmer screen colours","\uF08C",Actions.NightLight), Do("Lock Screen","Lock this PC","\uE72E",Actions.Lock), Do("Sleep","Put this PC to sleep","\uE708",Actions.Sleep), Do("Keep Awake","Stop this PC sleeping, or let it sleep again","\uEC32",Awake.Toggle), Do("Restart","Asks first","\uE777",Actions.Restart), Do("Shut Down","Asks first","\uE7E8",Actions.ShutDown),
        Do("Empty Recycle Bin","Asks first","\uE74D",Actions.EmptyTrash), Do("Screenshot","Capture part of the screen","\uE722",()=>Ui.After(200,Actions.Screenshot)), Do("Record Screen","Record a video","\uE7C8",()=>Ui.After(200,Actions.Record)), Do("Show Desktop","Hide every window","\uE7F4",Actions.Desktop), Do("All Windows","See everything that's open","\uE7C4",Actions.TaskView), Do("Mute","Turn sound on or off","\uE74F",()=>Sound.Mute(!Sound.Muted)), Do("Play or Pause","Control your music","\uF5B0",Media.Toggle), Do("Next Track","Skip this song","\uEB9D",Media.Next), Do("5 Minute Timer","Counts down at the top","\uE916",()=>Countdown.Start(TimeSpan.FromMinutes(5))), Do("10 Minute Timer","Counts down at the top","\uE916",()=>Countdown.Start(TimeSpan.FromMinutes(10))), Do("25 Minute Timer","Counts down at the top","\uE916",()=>Countdown.Start(TimeSpan.FromMinutes(25))), Do("Stop Timer","Ends the countdown","\uE916",Countdown.Stop), Do("Wallpapers","Browse them on the whole screen","\uE91B",()=>App.Picker.Open()), Do("Setups","Change the whole look with one click","\uE771",()=>App.OpenSettings("Setups")), Do("Undo Setup","Go back to how your desktop was","\uE7A7",Setups.Back), Do("Widgets","Put things on your desktop, or make your own","\uE809",()=>App.OpenSettings("Widgets")), Do("Lyrics","Show or hide the words of songs","\uE8D6",()=>Lyrics.Switch(!Config.I.Lyrics)), Do("Focus Timer","Starts the minutes you picked for the focus widget","\uE916",()=>Countdown.Start(TimeSpan.FromMinutes(Config.I.FocusMinutes))), Do("Flipside Settings","Look, dock and bar","\uE713",()=>App.OpenSettings("Appearance")), Do("Quit Flipside","Bring back the normal taskbar","\uE711",App.Quit) };
    static Found Do(string t, string s, string g, Action a) => new() { Type = "Actions", Title = t, Sub = "Action · " + s, Sym = g, Act = a };

    List<Found> everything = new(); List<string> Types() => Order.Where(t => everything.Any(f => f.Type == t)).ToList();
    void Update()
    {
        var l = new List<Found>(); var t = q.Trim();
        if (t.Length == 0)
        {
            if (filter == "Apps") l.AddRange(AllApps());
            else if (filter == "Clipboard") l.AddRange(clips);
        }
        else
        {
            foreach (var p in Apps.Known) { float s = Match(p.Value, t); if (s > 0) l.Add(AppHit(p.Key, p.Value, s + .06f)); }
            foreach (var p in Sets) { float s = Math.Max(Named(p.n, t), Named(p.s, t) * .6f); if (s > 0) { var u = p.u; l.Add(new Found { Type = "Settings", Title = p.n, Sub = "Windows Settings · " + p.s, Sym = p.g, Score = s * .93f, Act = () => N.Open("ms-settings:" + u) }); } }
            foreach (var a in Acts.Concat(Setups.Everything.Select(k => Do(k.Name, "Setup, changes the whole look", "\uE771", () => Setups.Use(k))))) { float s = Named(a.Title, t); if (s > 0) { a.Score = s * .97f; l.Add(a); } }
            l.AddRange(files); foreach (var c in clips) { float s = Match(c.Title, t); if (s > 0) { c.Score = s * .5f; l.Add(c); } }
            if (Calc(t) is { } ans) l.Add(new Found { Type = "Actions", Title = "= " + ans, Sub = "Calculator · Press Enter to copy", Sym = "\uE8EF", Score = 9, Act = () => SetClip(ans) });
            if (Countdown.Read(t) is { } len) l.Add(new Found { Type = "Actions", Title = "Start a timer for " + Countdown.Say(len), Sub = "Timer · Press Enter to start", Sym = "\uE916", Score = 9, Act = () => Countdown.Start(len) });
            l = l.OrderByDescending(f => f.Score).ThenBy(f => f.Title.Length).ToList();
            l.Add(new Found { Type = "Web", Title = $"Search “{t}” on the web", Sub = "Web · Your browser", Sym = "\uE774", Act = () => N.Open(Config.I.WebSearch + Uri.EscapeDataString(t)) });
        }
        if (adding) l.RemoveAll(f => f.App == null); everything = l; if (filter != null && t.Length > 0 && !l.Any(f => f.Type == filter)) filter = null; found = (filter == null ? l : l.Where(f => f.Type == filter)).Take(GridMode ? 2000 : 40).ToList(); if (sel >= found.Count) sel = 0;
        height.To = GridMode ? 520 : found.Count == 0 ? Head : Head + 46 + Math.Min(found.Count, 6) * Row + 10; Reveal(); Dirty = true;
    }
    static Found AppHit(string id, string name, float s) { var (icon, open) = Apps.Resolve(id, name); return new Found { Type = "Apps", App = id, Title = name, Sub = "App", IconPath = icon, Sym = id.StartsWith("steam:") ? "\uE7FC" : "\uECAA", Score = s, Act = () => N.Open(open) }; }

    static string Calc(string t)
    {
        if (!Regex.IsMatch(t, @"^[\d\s.,+\-*/x()%]+$") || !Regex.IsMatch(t, @"\d\s*[+\-*/x%]\s*[\d(]")) return null;
        try { var e = Regex.Replace(t.Replace(",", "").Replace("x", "*"), @"(?<![\d.])(\d+)(?![\d.])", "$1.0"); var v = Convert.ToDouble(new DataTable().Compute(e, null), CultureInfo.InvariantCulture); return double.IsFinite(v) ? v.ToString("#,##0.########") : null; } catch { return null; }
    }
    static bool Junk(string path) => path.Contains(@"\node_modules\") || Regex.IsMatch(path, @"\\(\.[^\\]+|Safe Browsing|User Data|Cache|\$Recycle\.Bin)\\", RegexOptions.IgnoreCase) || path.Contains(@"\AppData\") || path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
    static Found AFile(string path, string name, bool dir, string t) => new() { Type = "Files", Title = name, Sub = dir ? "Folder" : Path.GetFileName(Path.GetDirectoryName(path)) is { Length: > 0 } up ? up : Path.GetPathRoot(path), IconPath = dir ? null : path, Sym = dir ? "\uE8B7" : null, Folder = dir ? path : null, Score = Math.Max(.3f, Match(name, t)) * .84f, Act = () => N.Open(path) };
    static Found Counted(Found f) { if (f.Folder != null) try { int n = Directory.EnumerateFileSystemEntries(f.Folder).Take(1000).Count(); f.Sub = $"Folder · {n}{(n == 1000 ? "+" : "")} items"; } catch { } return f; }
    internal static List<Found> Files(string t) => FileSearch(t); // for the test bench
    static List<Found> FileSearch(string t)
    {
        if (Config.I.UseEverything) try { if (Voidtools.Find(t) is { } all) return all.Where(i => !Junk(i.Path)).Select((i, n) => (f: AFile(i.Path, i.Name, i.Folder, t), n)).OrderByDescending(x => x.f.Score).ThenBy(x => x.n).Take(12).Select(x => Counted(x.f)).ToList(); } catch (Exception e) { Log.Write("Everything: " + e.Message); }
        // Windows' own search index, so nothing is scanned and it's instant
        var l = new List<Found>(); dynamic con = null, rs = null;
        try
        {
            con = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection")); con.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';"); var safe = t.Replace("'", "''").Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).Replace('\\', '/').Replace("'", "''");
            rs = con.Execute($"SELECT TOP 40 System.ItemPathDisplay, System.ItemNameDisplay, System.ItemType, System.DateModified FROM SystemIndex WHERE SCOPE='file:{home}' AND System.ItemNameDisplay LIKE '%{safe}%' ORDER BY System.DateModified DESC");
            while (!rs.EOF && l.Count < 12)
            {
                string path = rs.Fields.Item(0).Value as string, name = rs.Fields.Item(1).Value as string, type = rs.Fields.Item(2).Value as string; rs.MoveNext();
                if (path == null || Junk(path)) continue; l.Add(Counted(AFile(path, name, type == "Directory", t)));
            }
        }
        catch (Exception e) { Log.Write("file search: " + e.Message); }
        finally { try { rs?.Close(); con?.Close(); } catch { } }
        return l;
    }
    async void LoadClips()
    {
        try
        {
            if (!Clipboard.IsHistoryEnabled()) return; var r = await Clipboard.GetHistoryItemsAsync(); if (r.Status != ClipboardHistoryItemsResultStatus.Success) return; var l = new List<Found>();
            foreach (var i in r.Items.Take(20)) if (i.Content.Contains(StandardDataFormats.Text)) { var s = await i.Content.GetTextAsync(); if (string.IsNullOrWhiteSpace(s)) continue; var full = s; l.Add(new Found { Type = "Clipboard", Title = Regex.Replace(s, @"\s+", " ").Trim() is var o && o.Length > 90 ? o[..90] : o, Sub = "Clipboard · Copied " + i.Timestamp.LocalDateTime.ToString("HH:mm"), Sym = "\uE77F", Act = () => SetClip(full) }); }
            Ui.Post(() => { clips = l; if (Visible) Update(); });
        }
        catch (Exception e) { Log.Write("clipboard: " + e.Message); }
    }

    // ---------- drawing ----------

    const int Cols = 6; const float Cell = 98;
    void Reveal()
    {
        float view = height.To - Head - 56; if (GridMode) { float y = sel / Cols * Cell; view = 520 - Head - 20; if (y < scr.To) scr.To = y; if (y + Cell > scr.To + view) scr.To = y + Cell - view; }
        else { float y = sel * Row; view = 6 * Row; if (y < scr.To) scr.To = y; if (y + Row > scr.To + view) scr.To = y + Row - view; }
    }
    protected override void Draw(float dt)
    {
        Ease(open, dt); Ease(height, dt); Ease(scr, dt); selY.To = sel * Row; if (sel == 0 && scr.V < 1) selY.Snap(0); Ease(selY, dt); float p = open.V, a = Math.Clamp(p * 1.4f, 0, 1), x = M, y = M + (1 - p) * -10, h = height.V; A = a;
        var g = MakeGlass(x, y, WW, h, Math.Min(26, h / 2)); g.Blur = 20; g.Corner = 2.3f; g.ShadowS = 24; g.ShadowA = .15f; g.Tint = Theme.Light ? new Color4(.97f, .97f, .98f, .64f) : new Color4(.12f, .13f, .15f, .52f); Add(g, "menus"); NextLayer();
        var fg = Fg; var fg2 = Fg2; var soft = Theme.Light ? Black(.07f) : White(.10f);
        Sym("\uE721", x + 31, y + Head / 2, 20, fg2); float tx = x + 58; bool any = q.Length > 0; L.Raw = any; float tw = Measure(q, 21);
        if (all && any) Fill(tx - 2, y + 15, tw + 4, 28, 4, new Color4(Theme.Blue.R, Theme.Blue.G, Theme.Blue.B, .55f));
        Text(any ? q : adding ? "Click the apps you want in the dock" : filter == "Apps" ? "Search apps" : "Search", tx, y, WW - 130, Head - 2, 21, any ? fg : new Color4(fg.R, fg.G, fg.B, .42f)); L.Raw = true; float cx = tx + Measure(q[..caret], 21); L.Raw = false;
        if ((Clock.Now - blink) % 1060 < 560 || Clock.Now - blink < 400) Fill(cx, y + 17, 2, 25, 1, Theme.Blue); Ui.After(280, () => { if (Visible) Dirty = true; });
        var top = found.Count > 0 && sel < found.Count ? found[sel] : null;
        if (any && top != null && tw < 330) { string verb = adding ? Kept(top) ? "Remove from Dock" : "Keep in Dock" : top.Type switch { "Clipboard" => "Copy", "Web" => "Search", "Actions" => top.Title[0] == '=' ? top.Title : "Run", _ => "Open" }; Text("—  " + verb, tx + tw + 8, y, 260, Head - 2, 18, new Color4(fg.R, fg.G, fg.B, .5f)); }
        if (top != null && !GridMode) Icon(top, x + WW - 48, y + Head / 2 - 14, 28);
        if (h < Head + 20) { A = 1; Clicks(x, y, h); return; }
        Line(x + 18, y + Head, x + WW - 18, y + Head, Theme.Light ? Black(.12f) : White(.15f)); var dc = Gpu.Dc;

        if (GridMode)
        {
            dc.PushAxisAlignedClip(new Vortice.RawRectF(x, y + Head + 2, x + WW, y + h - 6), Vortice.Direct2D1.AntialiasMode.PerPrimitive); float cw = (WW - 28) / Cols;
            int below = ((int)((scr.V + h) / Cell) + 1) * Cols; for (int i = below; i < Math.Min(found.Count, below + Cols * 5); i++) Icons.Prepare(found[i].IconPath, Px(48), true); // the next five rows
            for (int i = 0; i < found.Count; i++)
            {
                float gx = x + 14 + i % Cols * cw, gy = y + Head + 10 + i / Cols * Cell - scr.V; if (gy > y + h || gy + Cell < y + Head) continue; int n = i; if (i == sel) Fill(gx + 5, gy, cw - 10, Cell - 6, 13, soft);
                Icon(found[i], gx + cw / 2 - 24, gy + 9, 48); L.Raw = true; Text(found[i].Title, gx + 7, gy + 62, cw - 14, 24, 12, fg, 450, 1); L.Raw = false; var ar = Area("g" + i, gx, Math.Max(gy, y + Head), cw, Cell, () => Run(n)); ar.Enter = () => { if (Moved_()) sel = n; }; ar.Wheel = Wheel; var ff = found[i]; ar.Right = () => More(ff); if (adding && Kept(ff)) Tick(gx + cw / 2 + 13, gy + 4);
            }
            dc.PopAxisAlignedClip(); A = 1; Clicks(x, y, h); return;
        }

        float chx = x + 15; foreach (var t in Types()) { float w = Measure(t, 12.5f, 500) + 20; bool on = filter == t; Fill(chx, y + Head + 11, w, 25, 8, on ? Theme.Blue : Hot == "f" + t ? White(.2f) : soft); Text(t, chx, y + Head + 10, w, 25, 12.5f, on ? White() : fg, 500, 1); var tt = t; Area("f" + t, chx, y + Head + 8, w, 31, () => { filter = filter == tt ? null : tt; sel = 0; Update(); }); chx += w + 7; }
        float top0 = y + Head + 46; dc.PushAxisAlignedClip(new Vortice.RawRectF(x, top0 - 2, x + WW, y + h - 6), Vortice.Direct2D1.AntialiasMode.PerPrimitive); Fill(x + 12, top0 + selY.V - scr.V, WW - 24, Row - 2, 13, soft);
        for (int i = 0; i < found.Count; i++)
        {
            float ry = top0 + i * Row - scr.V; if (ry > y + h || ry + Row < top0) continue; int n = i; var f = found[i]; Icon(f, x + 24, ry + 10, 32); L.Raw = f.Type is "Apps" or "Files" or "Clipboard"; Text(f.Title, x + 68, ry + 6, WW - 100, 22, 14.5f, fg, 500); L.Raw = false; Text(f.Sub, x + 68, ry + 26, WW - 100, 18, 12, fg2);
            var ar = Area("r" + i, x + 12, Math.Max(ry, top0), WW - 24, Row, () => Run(n)); ar.Enter = () => { if (Moved_()) sel = n; }; ar.Wheel = Wheel; ar.Right = () => More(f); if (adding && Kept(f)) Tick(x + WW - 46, ry + 17);
        }
        dc.PopAxisAlignedClip(); A = 1; Clicks(x, y, h);
    }
    void Wheel(int d) { float max = GridMode ? Math.Max(0, (found.Count + Cols - 1) / Cols * Cell - (520 - Head - 20)) : Math.Max(0, found.Count * Row - 6 * Row); scr.To = Math.Clamp(scr.To - d / 120f * (GridMode ? Cell : Row), 0, max); Dirty = true; }
    void Clicks(float x, float y, float h) => Around(x, M - 8, WW, y + h - M + 8, 24);
    protected override void ShadowClick() => Hide();
    int drawn, missing;
    /// <summary>For testing: opens the apps, scrolls to the end and back, and counts icons that weren't ready when they were drawn.</summary>
    public void Drive()
    {
        drawn = missing = 0; int late = 0, frames = 0, was = 0, step = 0; string first = null; Toggle("Apps"); Tick();
        void Tick() { frames++; if (missing > was) late++; was = missing; if (step == 12) first = $"{missing} of {drawn}"; if (step >= 12 && step % 4 == 0) Wheel(step < 220 ? -120 : 120); if (++step < 300 && Visible) Ui.After(15, Tick); else { Log.Write($"drive: opening {first} missing, whole run {missing} of {drawn} missing, {late} of {frames} looks had a gap, {found.Count} apps"); if (Visible) Hide(); } }
    }
    void Icon(Found f, float x, float y, float s)
    {
        if (f.IconPath != null) { Art.Tile(this, x, y, s, false); var b = Icons.Get(f.IconPath, null, Px(s)); drawn++; if (b != null) { Image(b, x, y, s, s); return; } missing++; if (f.Type == "Apps") return; }
        else FillPublic(x, y, s, s, s * .28f, f.Type == "Files" ? new Color4(.23f, .52f, .93f, .9f) : Theme.Light ? new Color4(.35f, .36f, .4f, .8f) : new Color4(.42f, .43f, .47f, .6f), true);
        Sym(f.Sym ?? "\uE8A5", x + s / 2, y + s / 2, s * .5f, White());
    }
}
