using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Flipside;

public static class App
{
    public static int UiThread; public static Dock Dock; public static readonly List<Dock> Docks = new(); public static Preview Preview; public static MenuBar Bar; public static readonly List<MenuBar> Bars = new(); public static Popup Popup; public static ControlCenter Control; public static Search Search; public static Chat Chat; public static Island Island; public static Hint Hint; public static UpdateCard UpdateCard; public static Picker Picker; public static FolderView Folder; public static readonly List<Widget> Widgets = new();
    public static long Frame; public static volatile int Welcoming; // the first-time setup: 1 while it starts up, 2 while choosing, so the dock stays in view
    public static long OpenedAt; static bool quit; static IntPtr host; public static IntPtr Host => host; static readonly N.WndProc proc = Proc; static bool wasDown, wasEsc;
    public static bool HideFromCapture => true; public static bool Hold; // Hold: used by the test script to keep panels open
    const string HostClass = "FlipsideHost";

    [STAThread]
    public static int Main(string[] a)
    {
        if (a.Length >= 3 && a[0] == "--guard") return Guard(int.Parse(a[1]), uint.Parse(a[2]), a.Length > 3 ? int.Parse(a[3]) : -1);
        if (a.Length > 0 && a[0].Length > 1 && a[0][0] is '/' or '-' && char.ToLowerInvariant(a[0][1]) is var sv && (a[0].Length == 2 || a[0][2] == ':') && sv is 's' or 'p' or 'c') { if (sv == 's') return Lock.Run(a); if (sv == 'p') return 0; a = new[] { "settings", "Lock Screen" }; } // Windows runs it like this as a screen saver
        if (a.Length >= 4 && a[0] == "--lock") return Lock.Picture(a);
        if (a.Length == 1 && a[0] == "--lock-off") return Lock.Leave(); // the uninstaller asks for this, so the old lock screen comes back
        if (a.Length == 1 && a[0] == "--fetch") return Fetcher.Serve();
        if (a.Length == 3 && a[0] == "--pack") return L.Pack(a[1], a[2]);
        if (a.Length == 2 && a[0] == "--shaders") return Ready.Make(a[1]);
        if (a.Length >= 2 && a[0] == "--aicheck") return Ai.Check(a);
        if (a.Length >= 2 && a[0] == "--film") return Film.Run(a);
        if (a.Length >= 2 && a[0] == "--bench") return Film.Bench(a);
        if (a.Length >= 2 && a[0] == "--boot") return Connect.Save(a[1]);
        if (a.Length >= 2 && a[0] == "--stills") return Stills(a);
        if (a.Length >= 2 && a[0] == "--news") return Newsreel(a); if (a.Length >= 2 && a[0] == "--tongue") { Gpu.Init(); if (a.Length > 2) Welcome.Draw(a[1], a[2]); else Welcome.Try(a[1]); return 0; }
        if (a.Length >= 3 && a[0] == "--icons") { Icons.Sheet(a[1], a[2], a.Length > 3 ? a[3] : "Dark", a.Length > 4 ? a[4] : "Glass tiles"); return 0; } // draws the icons of the listed apps into a folder, for testing
        if (a.Length == 3 && a[0] == "--admin") { File.WriteAllLines(a[2], File.ReadAllLines(a[1]).Select(p => Apps.AsAdmin(p) != null ? "yes" : "no")); return 0; } // which of the listed apps can be run as administrator, for testing
        if (a.Length == 2 && a[0] == "--updated") { Update.Arrive(a[1]); a = Array.Empty<string>(); }
        var running = N.FindWindow(HostClass, null);
        if (a.Length == 1 && a[0] == "quit" && Lock.Leaving) { int r = running != 0 ? Tell(running, "quit") : 0; for (int i = 0; i < 50 && N.FindWindow(HostClass, null) != 0; i++) Thread.Sleep(100); Lock.Leave(); return r; }
        if (running != 0) return Tell(running, a.Length > 0 ? string.Join(" ", a) : "settings");
        if (a.Length > 0 && a[0] == "quit") return 0;
        if (Win.TooOld) { Tell("Flipside needs Windows 11, or Windows 10 version 2004 or newer. Run Windows Update, then try again."); return 1; }
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { Log.Write("crash: " + e.ExceptionObject); };
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Write("task: " + e.Exception.Message); e.SetObserved(); };
        try { Start(); } catch (Exception e) { Log.Write("start failed: " + e); Cleanup(); Tell("Flipside couldn't start.\n\n" + e.Message); return 1; }
        try { Loop(); } finally { Cleanup(); }
        return 0;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static void Tell(string what) => System.Windows.MessageBox.Show(what, "Flipside");
    static int Stills(string[] a) { Gpu.Init(); foreach (var o in Live.Own) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(Live.Still(o.id, 1920, 1080, a.Length > 2 ? float.Parse(a[2]) : 0))); using var f = File.Create(Path.Combine(a[1], o.id + ".png")); e.Save(f); } return 0; }
    static int Newsreel(string[] a) { Gpu.Init(); return a.Length > 2 ? News.Reel(a[1], a[2]) : News.Save(a[1]); }
    static void Start()
    {
        Log.Write("---- start"); var sw = Stopwatch.StartNew(); string took = ""; void Took(string n) { took += $"{n} {sw.ElapsedMilliseconds} ms, "; sw.Restart(); } UiThread = Environment.CurrentManagedThreadId; SynchronizationContext.SetSynchronizationContext(null); Lean.Moving();
        Gpu.Wake = N.CreateEvent(0, false, false, null); Gpu.Init(); Theme.Update(); Took("graphics");
        var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = N.GetModuleHandle(null), lpszClassName = HostClass }; N.RegisterClassEx(ref wc);
        host = N.CreateWindowEx(0x80, HostClass, "Flipside", 0x80000000, 0, 0, 0, 0, 0, 0, N.GetModuleHandle(null), 0);

        // a second copy waits quietly and gives the taskbar back if this one ever dies
        var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = Taskbar.Real }; uint state = (uint)N.SHAppBarMessage(4, ref d);
        Process.Start(new ProcessStartInfo(Environment.ProcessPath, $"--guard {Environment.ProcessId} {state} {WinAnim.Native()}") { UseShellExecute = false, CreateNoWindow = true });

        L.Pick(); Popup = new Popup(); Preview = new Preview(); Control = new ControlCenter(); Dock = new Dock(Gpu.Main); Docks.Add(Dock); Bar = new MenuBar(Gpu.Main); Bars.Add(Bar); Search = new Search(); Chat = new Chat(); Island = new Island(); Hint = new Hint(); UpdateCard = new UpdateCard(); Folder = new FolderView(); Picker = new Picker(); Took("panels");
        Gpu.Main.Start(); Screens(); Sound.Start(); Brightness.Start(); LaptopScreen.Watch(); Media.Start(); Radios.Start(); Apps.Start(); Tray.Start(); Online.Start(); Update.Start(); Took("services");
        WinKey.Start(); Snap.Start(); WinButtons.Start(); WinAnim.Begin(); SetHotkey(); Live.Apply(); Corners.Apply(); Awake.Start(); Ui.Every(700, Taskbar.Update); Ui.Every(120, Surface.CheckMouse); Ui.Every(250, Arrange); Took("hooks"); Ui.After(120, () => { Took("first look"); Refresh(); Took("settings"); Log.Write($"took {took[..^2]}"); Log.Write("ready"); if (!Config.I.Welcomed) Welcome.Open(); else if (Config.I.WelcomedFor != Version) Welcome.Open(true); }); Lean.Soon(7000); // starting up leaves a lot behind
        if (Config.I.ShowInScreenshots) Ui.After(900, () => ScreenshotMode(true));
    }
    static int loops, msgs; static readonly int[] woke = new int[4]; // what the loop woke up for: a call from another thread, a window message, its own timers, or because it was drawing
    static readonly Dictionary<int, double> spent = new();
    /// <summary>Which threads used the processor since the last time this was asked.</summary>
    static string Busy()
    {
        [DllImport("kernel32")] static extern IntPtr OpenThread(uint a, bool b, int id); [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetThreadDescription(IntPtr h, out IntPtr s); [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        var l = new List<(double ms, string n)>(); foreach (ProcessThread t in Process.GetCurrentProcess().Threads) try { double ms = t.TotalProcessorTime.TotalMilliseconds; spent.TryGetValue(t.Id, out var was); spent[t.Id] = ms; if (ms - was < 1) continue; var h = OpenThread(0x800, false, t.Id); string n = null; if (h != 0) { if (GetThreadDescription(h, out var d) >= 0) n = Marshal.PtrToStringUni(d); CloseHandle(h); } l.Add((ms - was, string.IsNullOrEmpty(n) ? "#" + t.Id : n)); } catch { }
        return string.Join(" ", l.OrderByDescending(x => x.ms).Take(6).Select(x => $"{x.n} {x.ms:0}ms"));
    }

    static readonly float[] gaps = new float[15], sorted = new float[15]; static int gapAt; static float owed;
    /// <summary>Frames reach the screen at an even beat, but the moment we wake up wobbles around it. Movement follows the beat, so it doesn't wobble too. What was rounded away is paid back bit by bit.</summary>
    static float Steady(float gap)
    {
        gaps[gapAt++ % gaps.Length] = gap; if (gapAt < gaps.Length) return gap; Array.Copy(gaps, sorted, gaps.Length); Array.Sort(sorted); float beat = sorted[sorted.Length / 2]; int n = (int)MathF.Round(gap / beat); if (n < 1 || n > 4) { owed = 0; return gap; }
        owed = Math.Clamp(owed + gap - n * beat, -beat, beat); float back = owed * .1f; owed -= back; return n * beat + back;
    }

    static void Loop()
    {
        long last = Stopwatch.GetTimestamp(); bool cont = false; var ev = new[] { Gpu.Wake };
        new Thread(() => { long was = -1; bool told = false; while (true) { Thread.Sleep(5000); if (loops != was) told = false; else if (!told) { told = true; Log.Write("the main thread has stopped answering"); } was = loops; } }) { IsBackground = true, Name = "watch" }.Start();
        new Thread(() => { while (!Gpu.Lost) Thread.Sleep(1000); Log.Write("the graphics card was reset: starting again"); Ui.Post(() => Restart()); }) { IsBackground = true, Name = "graphics watch" }.Start();
        while (!quit) try
        {
            while (N.PeekMessage(out var m, 0, 0, 0, 1)) { msgs++; if (m.message == 0x12) return; N.TranslateMessage(ref m); N.DispatchMessage(ref m); }
            loops++; int wait = Ui.Run(); if (quit) break; WatchClicks();
            long now = Stopwatch.GetTimestamp(); float gap = (now - last) / (float)Stopwatch.Frequency, dt = cont ? Math.Clamp(Steady(gap), .001f, .04f) : gap < .04f ? Math.Max(gap, .001f) : 1 / 60f; last = now;
            bool drew = false, anim = false; Frame++; Dock.Owed = cont ? Math.Min(Dock.Owed + dt, .05f) : dt; int moving = 0; foreach (var k in Docks) if (k.OnScreen && k.Animating) moving++;
            for (int i = 0; i < Surface.All.Count; i++) { var s = Surface.All[i]; if (s.OnScreen && (s.Dirty || s.Animating || s.UsesBackdrop && s.SeenSeq != s.D.Seq && s.Due)) { if (s is Dock k && !k.Turn_(moving)) { k.Missed += dt; drew = true; anim |= k.Animating; continue; } s.Render(dt); Drawn?.Invoke(s); drew = true; s.FinishClose(); anim |= s.OnScreen && s.Animating; } }
            cont = anim; if (anim) Lean.Moving();
            if (drew) { N.DwmFlush(); woke[3]++; } else woke[N.MsgWaitForMultipleObjectsEx(1, ev, (uint)(Popup.Visible || Control.Visible || Folder.Visible ? Math.Min(wait, 15) : wait), 0x1CFF, 4) switch { 0 => 0, 1 => 1, _ => 2 }]++;
        }
        catch (Exception e) when (Gpu.Lost) { Log.Write("drawing stopped: " + e.Message); Thread.Sleep(1500); Restart(); }
    }

    public static void RedrawAll() { foreach (var s in Surface.All) s.Dirty = true; }

    /// <summary>Applies every setting.</summary>
    public static void Refresh() { L.Pick(); Surface.Refont(); if (Film.On) { Theme.Update(); Icons.Restyle(); RedrawAll(); return; } Theme.Update(); if (Icons.Restyle()) Search.WarmSoon(); SetHotkey(); Screens(); Lock.Apply(); Ui.After(1500, Lock.Match); Arrange(); Taskbar.Update(); if (Config.I.TrayIcons) Tray.Start(); WinButtons.Start(); Corners.Apply(); Gadgets.Apply(); ScreenshotMode(Config.I.ShowInScreenshots); Apps.Refresh(); foreach (var k in Docks) k.Settle(); foreach (var w in Widgets) w.Settle(); RedrawAll(); }

    /// <summary>Gives every other monitor its own dock and bar, the first time they're wanted.</summary>
    static void Screens()
    {
        if (!Config.I.AllScreens) return;
        foreach (var d in Gpu.Displays) if (!Bars.Any(b => b.D == d)) try { d.Create(); Docks.Add(new Dock(d)); Bars.Add(new MenuBar(d)); d.Start(); Log.Write($"also on {d.Name} {d.Mon.W}x{d.Mon.H} at {d.Scale:0.##}{(d.Blind ? ", plain glass" : "")}"); } catch (Exception e) { Log.Write("screen " + d.Name + ": " + e.Message); }
    }

    /// <summary>On the test bench there are no screens to arrange, only widgets to put out.</summary>
    public static void Bench() { Singer.Bench(); foreach (var id in Config.I.Widgets) if (Widgets.All(w => w.Id != id)) Widgets.Add(new Widget(id)); foreach (var w in Widgets) if (Config.I.Widgets.Contains(w.Id)) w.Show(); else w.Hide(); }
    static long nextWall;
    static void Arrange()
    {
        if (Config.I.Appearance == "Auto") { bool l = Theme.Light; Theme.Update(); if (l != Theme.Light) RedrawAll(); }
        var filled = Apps.Filled(); bool full = Apps.Fullscreen = filled.Contains(Gpu.Main), all = Config.I.AllScreens; Apps.Game = full && Apps.Filled(true).Contains(Gpu.Main);
        foreach (var d in Gpu.Displays)
        {
            bool on = (d.Main || all) && !(d.Main && Welcoming == 1), game = filled.Contains(d); if (game) foreach (var s in new Surface[] { Preview, Popup, Control, Chat, Folder }) if (s.D == d) s.Hide();
            foreach (var b in Bars) if (b.D == d) { b.Reserve(on && Config.I.MenuBar && Config.I.BarHide == "Never", game); /* stays reserved in full-screen games so your windows don't jump around */ b.Allowed = on && !game && Config.I.MenuBar && !b.InTheWay; if (b.Allowed && b.Out) b.Show(); else if (game) b.HideNow(); else b.Hide(); }
            foreach (var k in Docks) if (k.D == d) { if (on && !game && Config.I.DockOn) k.Show(); else if (game) k.HideNow(); else k.Hide(); }
            if (!shotMode && !Snap.On) d.Paused = !on || game && !(Search.Visible && Search.D == d);
        }
        foreach (var id in Config.I.Widgets.Concat(Widgets.Select(w => w.Id)).Distinct().ToList()) { bool on = Config.I.Widgets.Contains(id) && Widget.Find(id) != null && !full && Welcoming != 1; var w = Widgets.Find(x => x.Id == id); if (on && w == null) Widgets.Add(w = new Widget(id)); if (on) w.Show(); else if (full) w?.HideNow(); else w?.Hide(); }
        Singer.Look(filled, Welcoming != 1); Gpu.Fps = Lean.Away ? 15 : 30; // as smooth as most moving wallpapers, or the glass looks stuck next to them. While nothing moves, nothing is drawn
        if (!full && Gpu.Frames > 0 && Environment.TickCount64 > nextWall && !Apps.Covered(new RECT(Gpu.Mon.L + 40, Gpu.Mon.T + 40, Gpu.Mon.R - 40, Gpu.Mon.B - 40))) { nextWall = Environment.TickCount64 + (SettingsWindow.IsOpen ? 60_000 : 900_000); Display.WantWallpaper(); }
        foreach (var s in Surface.All) s.Rest(); Lean.Look();
    }

    // ---------- menus close when you click elsewhere ----------

    public static void ClosePopovers() { Popup.Hide(); Control.Hide(); Folder?.Hide(); }
    static void WatchClicks()
    {
        bool down = ((N.GetAsyncKeyState(1) | N.GetAsyncKeyState(2)) & 0x8000) != 0, escDown = (N.GetAsyncKeyState(0x1B) & 0x8000) != 0, esc = escDown && !wasEsc; wasEsc = escDown;
        if ((down && !wasDown || esc) && !Hold && (Popup.Visible || Control.Visible || Folder.Visible) && Environment.TickCount64 - OpenedAt > 120)
        {
            N.GetCursorPos(out var p); if (esc || !Popup.Contains(p.X, p.Y) && !Control.Contains(p.X, p.Y) && !Folder.Contains(p.X, p.Y) && !Bars.Any(b => b.Contains(p.X, p.Y))) ClosePopovers();
        }
        wasDown = down;
    }

    // ---------- keyboard shortcut ----------

    static string bound; public static bool KeyOk = true;
    static void SetHotkey()
    {
        if (bound == Config.I.SearchKey) return; N.UnregisterHotKey(host, 1); bound = Config.I.SearchKey; uint mod = 0x4000, vk = 0;
        foreach (var p in bound.Split('+')) switch (p) { case "Alt": mod |= 1; break; case "Ctrl": mod |= 2; break; case "Shift": mod |= 4; break; case "Win": mod |= 8; break; case "Space": vk = 0x20; break; default: vk = p.Length > 0 ? p[0] : 0u; break; }
        KeyOk = bound == "Off" || N.RegisterHotKey(host, 1, mod, vk); if (!KeyOk) Log.Write("shortcut " + bound + " is used by another program");
    }

    static int screenChange;
    /// <summary>Starts again at the new size, but only if the screens really ended up different. Full-screen games change the resolution on the way in
    /// and put it back on the way out, so while one is in front this waits to see what is left afterwards.</summary>
    static void ScreensChanged(int mine, bool waited = false)
    {
        if (mine != screenChange) return; // changed again since, and that one is looking
        if (Display.SameScreens()) { foreach (var s in Surface.All) N.SetWindowPos(s.Hwnd, 0, s.X, s.Y, s.W, s.H, N.SWP_NOACTIVATE | N.SWP_NOZORDER); Log.Write("screens are the same as before, carrying on"); return; } // Windows may have pushed ours about
        var fg = N.GetForegroundWindow(); bool game = Gpu.Displays.Any(d => Apps.IsFullscreen(fg, d));
        if (game || waited) Ui.After(1500, () => ScreensChanged(mine, game)); else Restart(); // one more look after a game, the old size can come back a moment later
    }

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        try
        {
            if (m == 0x312) { Search.Toggle(); return 0; }
            if (m == 0x4A) { var c = Marshal.PtrToStructure<COPYDATASTRUCT>(l); if (c.dwData == 77) { var s = Marshal.PtrToStringUni(c.lpData, c.cbData / 2); Ui.Post(() => Command(s)); return 1; } }
            if (m == 0x7E) { int mine = ++screenChange; Display.SameScreens(); Ui.After(1500, () => ScreensChanged(mine)); }
            if (m is 0x16 or 0x11) { if (m == 0x16 && w != 0) { Awake.Set(false); Cleanup(); } return 1; }
        }
        catch (Exception e) { Log.Write("host: " + e); }
        return N.DefWindowProc(h, m, w, l);
    }
    static int Tell(IntPtr to, string s)
    {
        var p = Marshal.StringToHGlobalUni(s); var c = new COPYDATASTRUCT { dwData = 77, cbData = s.Length * 2, lpData = p }; var q = Marshal.AllocHGlobal(Marshal.SizeOf<COPYDATASTRUCT>()); Marshal.StructureToPtr(c, q, false);
        N.GetWindowThreadProcessId(to, out uint pid); N.AllowSetForegroundWindow((int)pid); for (int i = 0; i < 4; i++) { if (N.SendMessageTimeout(to, 0x4A, 0, q, 2, 3000, out var r) != 0 && r == 1) return 0; Log.Write("the running copy didn't answer: " + s.Split(' ')[0]); Thread.Sleep(250); } return 1;
    }
    /// <summary>Lets the exe drive the running copy, e.g. "Flipside.exe search disc" or "Flipside.exe shot C:\x.png".</summary>
    public static Func<string, string, bool> Extra; public static Action<Surface> Drawn; // for measuring, only used by the developer version
    public static void Command(string s)
    {
        var i = s.IndexOf(' '); string cmd = i < 0 ? s : s[..i], arg = i < 0 ? "" : s[(i + 1)..];
        switch (cmd)
        {
            case "words": if (arg == "watch") L.Missing = new(); else if (L.Missing != null) lock (L.Missing) File.WriteAllLines(arg, L.Missing); break;
            case "settingspic": SettingsWindow.Shot(arg); break;
            case "lock": Lock.Now(host); break; case "locktry": Lock.Try(); break;
            case "settings": OpenSettings(arg.Length > 0 ? arg : "Appearance"); break;
            case "search": if (arg.Length > 0) Search.Demo(arg); else Search.Toggle(); break;
            case "apps": Search.Toggle("Apps"); break;
            case "live": Log.Write("live " + arg + " " + Live.Stats()); break;
            case "wallcheck": // draws every built-in wallpaper and says whether there's a real picture in it
                foreach (var o in Live.Own) try { var still = Live.Still(o.id, 344, 194); var dots = new byte[344 * 194 * 4]; still.CopyPixels(dots, 344 * 4, 0); Log.Write($"wallcheck {o.id} ok, {Enumerable.Range(0, 344 * 194).Select(i => dots[i * 4] >> 3 << 10 | dots[i * 4 + 1] >> 3 << 5 | dots[i * 4 + 2] >> 3).Distinct().Count()} colours"); } catch (Exception e) { Log.Write($"wallcheck {o.id} FAILED {e.Message}"); }
                break;
            case "setup": if (arg == "back") Setups.Back(); else if (Setups.Everything.FirstOrDefault(x => x.Name.Equals(arg, StringComparison.OrdinalIgnoreCase)) is { } look) Setups.Use(look); break;
            case "folder": var fo = arg.Split('|'); var inn = fo.Skip(1).Select(n => Apps.Items.Find(v => v.Kind == Flipside.Kind.App && v.Name == n)).Where(v => v != null).ToList(); if (inn.Count > 1) { var made = Apps.PutIn(inn[1], inn[0]); foreach (var v in inn.Skip(2)) Apps.PutIn(v, made); made.Name = fo[0]; } else if (Apps.Items.Find(v => v.Kind == Flipside.Kind.Folder && v.Name == fo[0]) is { } fi) Folder.Toggle(fi, Dock); break;
            case "recent": foreach (var n in new[] { "RobloxStudioBeta", "Unity", "Code", "Blender" }) Log.Write($"recent {n}: " + string.Join(" | ", Tools.Recent(Tools.For(n), 6).Select(k => k.Text))); break;
            case "sweep": Dock.Sweep(arg); break;
            case "drive": Search.Drive(); break;
            case "dockstate": Log.Write("dockstate " + arg + ": " + Dock.State); break;
            case "drop": Dock.LoseGrab(); break;
            case "hint": Hint.Test(arg); break;
            case "update": if (arg == "state") Log.Write($"update {Update.Now}: {Update.Words}"); else if (arg.StartsWith("card ")) UpdateCard.Test(arg[5..]); else if (arg == "look") Update.Quiet(); else Update.Press(); break;
            case "hintpic" or "previewpic" or "dockpic" or "updatepic" or "controlpic" or "searchpic" or "barpic" or "islandpic" or "menupic" or "chatpic" or "pickerpic": { (byte[] px, int w, int h) hp; lock (Gpu.Lock) hp = (cmd switch { "previewpic" => (Surface)Preview, "dockpic" => Dock, "updatepic" => UpdateCard, "controlpic" => Control, "searchpic" => Search, "barpic" => Bar, "islandpic" => Island, "menupic" => Popup, "chatpic" => Chat, "pickerpic" => Picker, _ => Hint }).Snapshot(); var he = new PngBitmapEncoder(); he.Frames.Add(BitmapFrame.Create(BitmapSource.Create(hp.w, hp.h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null, hp.px, hp.w * 4))); using var hf = File.Create(arg); he.Save(hf); break; } // only that panel, never the rest of the screen
            case "picker": if (arg == "state") Log.Write("picker " + Picker.State); else if (arg.StartsWith("key ")) Picker.Key(Convert.ToInt32(arg[4..], 16)); else Picker.Open(arg == "" ? null : arg); break;
            case "motion": Config.I.WallpaperMotion = arg == "on"; Live.Apply(); break; // for testing, not saved
            case "tour": if (arg == "") CornerTour.Open(); else CornerTour.Test(arg); break;
            case "corner": Corners.Test(arg); break;
            case "wallalways": Live.Always = true; break;
            case "wallstate": Log.Write($"wallstate [{Config.I.Wallpaper}] problem [{Live.Problem}] {Live.Stats()}"); break;
            case "wallpaper": Live.Choose(arg == "none" ? "" : arg); break;
            case "control": Control.Open(arg.Length > 0 ? arg : "main", "cc", Gpu.Mon.R - 160); break;
            case "close": ClosePopovers(); Picker.Hide(); Search.Hide(); Chat.Hide(); Preview.Hide(); break;
            case "ai": Bar.OpenChat(); break; case "chat": Chat.Test(arg); break;
            case "preview": var it = Apps.Items.Find(x => x.Wins.Count > 0 && x.Name.Contains(arg, StringComparison.OrdinalIgnoreCase)); if (it != null) { Preview.Open(it, Gpu.Mon.L + Gpu.Mon.W / 2); } break;
            case "stats": Surface.Times.Clear(); Gpu.CopyMs = 0; loops = msgs = Ui.Fired = 0; Array.Clear(woke); Busy(); var before = (Gpu.Frames, Gpu.Skipped, Process.GetCurrentProcess().TotalProcessorTime); Ui.After(3000, () => { var t = Process.GetCurrentProcess(); Log.Write($"stats 3s: frames {Gpu.Frames - before.Frames}, skipped {Gpu.Skipped - before.Skipped}, cpu {(t.TotalProcessorTime - before.TotalProcessorTime).TotalMilliseconds / 30:0.0}% of one core, memory {t.WorkingSet64 >> 20} MB, private {t.PrivateMemorySize64 >> 20} MB, managed {GC.GetTotalMemory(false) >> 20} of {GC.GetGCMemoryInfo().TotalCommittedBytes >> 20} MB, loops {loops} (calls {woke[0]}, messages {woke[1]}, timers {woke[2]}, drawing {woke[3]}), messages {msgs}, timers {Ui.Fired}, by thread: {Busy()}, copy {Gpu.CopyMs:0} ms, " + string.Join(", ", Surface.Times.Select(k => $"{k.Key} x{k.Value.n} {k.Value.t:0} ms"))); }); break;
            case "winshow": WinAnim.Reveal(arg == "on"); break; case "shots": ScreenshotMode(arg == "on"); break; case "snap": Snap.Show(); break; case "ping": Log.Write("ping"); break; case "lost": Gpu.PretendLost = true; break; case "press": if (Apps.Items.Find(v => v.Name == arg) is { } hit) Apps.Click(hit); break; case "panel": Task.Run(() => { try { Log.Write("panel: " + LaptopScreen.Try()); } catch (Exception e) { Log.Write("panel: " + e.Message); } }); break; case "closesettings": SettingsWindow.Shut(); break;
            case "island": if (arg == "volume") Island.ShowVolume(); else if (arg == "brightness") Island.ShowBrightness(.42f); else Island.Look(3000); break;
            case "song": { var v = arg.Split((char)124); Media.Title = v[0]; Media.Artist = v.Length > 1 ? v[1] : ""; Media.Any = v[0].Length > 0; Media.Playing = v.Length > 2; RedrawAll(); break; } // for testing
            case "packed": Log.Write($"packed {Packed.On}, at login {AtLogin}"); break; case "login": AtLogin = arg == "on"; Log.Write("at login " + AtLogin); break;
            case "lyrics": if (arg is "on" or "off") Lyrics.Switch(arg == "on"); else if (arg == "Off" || arg == "Mix" || Verse.Looks.Contains(arg)) Config.I.LyricLook = arg; else if (arg == "always") Singer.Always = true; else if (File.Exists(arg)) Lyrics.Pretend(File.ReadAllText(arg)); Log.Write($"lyrics {Lyrics.Now} {Lyrics.Lines.Count} lines, at {Media.Where()} line {Lyrics.At(Media.Where().at)}"); break; case "beat": Log.Write($"beat level {Beat.Level:0.00} bass {Beat.Bass:0.00} middle {Beat.Middle:0.00} treble {Beat.Treble:0.00} colour {Media.Tone:X6}"); Beat.Want(); break;
            case "awake": if (arg is "on" or "off") Awake.Set(arg == "on"); Log.Write("awake " + Awake.On); break;
            case "timer": if (arg == "stop") Countdown.Stop(); else if (Countdown.Read("timer " + arg) is { } len) Countdown.Start(len); break;
            case "takepins": Apps.TakePins(); break; case "takeup": if (Apps.Items.Find(x => x.Name == arg) is { } up) Apps.Click(up); break; // the same as clicking it on the dock
            case "widgets": Config.I.Widgets = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList(); Arrange(); break; // for testing, not saved
            case "welcome": if (arg == "state") Log.Write($"welcome {Welcoming} for [{Config.I.WelcomedFor}] this is [{Version}]"); else if (arg == "") Welcome.Open(); else if (arg == "news") Welcome.Open(true); else if (arg.StartsWith("shot ")) Welcome.Shot(arg[5..]); else if (arg.StartsWith("speak ")) Welcome.Speak(arg[6..]); else if (arg == "done") Welcome.Shut(); else Welcome.Turn(int.Parse(arg)); break;
            case "screens": Config.I.AllScreens = arg == "all"; Refresh(); break; // for testing, not saved
            case "panels": foreach (var o in Surface.All) Log.Write($"panel {o.GetType().Name} on {o.D.Name} at {o.X},{o.Y} {o.W}x{o.H} visible {o.Visible} closing {o.Closing}"); break;
            case "timeclose": Log.Write("closing " + string.Join(", ", Surface.All.Where(x => x.Closing).Select(x => x.GetType().Name))); break;
            case "list": Log.Write($"media '{Media.Title}' playing {Media.Playing}"); foreach (var x in Apps.Items) Log.Write($"item {x.Name} | pinned {x.Pinned} | windows {x.Wins.Count} | {x.Aumid} | {x.Exe}"); foreach (var t in Tray.Icons_) Log.Write($"tray {t.Tip} hidden {t.Hidden} v{t.Version} bmp {t.Bmp != null}"); break;
            case "shot2": if (Gpu.Displays.Count > 1) Shot(arg, Gpu.Displays[1]); break;
            case "whole": Gpu.Whole = arg == "on"; break;
            case "shot": Shot(arg); break;
            case "mouse" or "click" or "right": var z = arg.Split(' '); Surface on = z[0] switch { "dock" => Dock, "bar" => Bar, "dock2" => Docks[^1], "bar2" => Bars[^1], "control" => Control, "menu" => Popup, "search" => Search, "chat" => Chat, "island" => Island, "hint" => Hint, "update" => UpdateCard, "picker" => Picker, "folder" => Folder, "widget" => Widgets[0], _ => Preview }; on.Poke(float.Parse(z[1]), z[2][0] == 'b' ? on.H / on.S - float.Parse(z[2][1..]) : float.Parse(z[2]), cmd == "click" ? 1 : cmd == "right" ? 2 : 0); break;
            case "edit": Widget.Edit(arg == "on"); break;
            case "dragwidget": Widgets[0].PokeDrag(100, 100 + float.Parse(arg), 100); break;
            case "spots": foreach (var w in Widgets) Log.Write($"widget {w.Id} at {w.X},{w.Y} editing {Widget.Editing}"); break;
            case "drag": var q = arg.Split(' '); Dock.PokeDrag(float.Parse(q[0]), float.Parse(q[1]), Dock.Side == 1 ? 45 : (Dock.Side == 2 ? Dock.W : Dock.H) / Dock.S - 45, Dock.Side != 0); break;
            case "side": Config.I.DockSide = arg; Refresh(); break; // for testing, not saved
            case "jobs": Ui.Measure = true; Ui.After(3000, () => Log.Write("jobs in 3 s: " + Ui.Costs())); break;
            case "cover": using (var cs = File.OpenRead(arg)) Media.Cover(Pictures.Read(cs, true, 640)); break;
            case "away": Lean.Pretend = arg == "on"; Lean.Never = arg == "never"; break; case "tidy": Lean.Soon(10); break;
            case "styles": if (arg == "normal") Styles.Normal(); else Styles.Surprise(); break;
            case "gadget": { if (arg == "state") { Gadgets.State(); break; } var bits = arg.Split('|'); int B(int i) => bits.Length > i && int.TryParse(bits[i], out var v) ? v : -1; if (arg.StartsWith("hex:")) { Log.Write("heard " + Gadgets.Pods(Convert.FromHexString(arg[4..]))); break; } if (arg.StartsWith("usb:")) { Log.Write("wired " + (Gadgets.Wired(arg[4..])?.Name ?? "nothing")); break; } var g = new Gadget { Name = bits[0], Kind = Gadgets.Sort(bits[0]), Battery = B(1), Left = B(2), Right = B(3), Case = B(4) }; Gadgets.Show(g, "test" + Clock.Now, 0); break; }
            case "look": foreach (var o in arg.Split(' ')) { if (o is "Light" or "Dark" or "Auto") Config.I.Appearance = o; else Config.I.IconStyle = o.Replace("Plain", "Default").Replace("Black", "Dark"); } Theme.Update(); RedrawAll(); break;
            case "seq": Seq(arg.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), 0); break;
            case "quit": Quit(); break;
            default: Extra?.Invoke(cmd, arg); break;
        }
    }

    /// <summary>Runs several commands from one call, e.g. "seq control main;wait 600;shot C:\\a.png;close".</summary>
    static void Seq(string[] c, int i)
    {
        Hold = i < c.Length; if (!Hold) return; int ms = 30; if (c[i].StartsWith("wait ")) ms = int.Parse(c[i][5..]); else Command(c[i]); Ui.After(ms, () => Seq(c, i + 1));
    }

    // ---------- pictures ----------

    /// <summary>Saves what the main screen looks like with Flipside's glass on top.</summary>
    public static void Shot(string path, Display on = null)
    {
        on ??= Gpu.Main; int w = on.Mon.W, h = on.Mon.H; byte[] d; lock (Gpu.Lock) d = Gpu.ReadBack(on.Desk, w, h);
        // bottom window first, the way they really sit on the screen
        [DllImport("user32")] static extern IntPtr GetTopWindow(IntPtr h); [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint c);
        var order = new List<IntPtr>(); for (var t = GetTopWindow(0); t != 0 && order.Count < 5000; t = GetWindow(t, 2)) order.Add(t);
        foreach (var s in Surface.All.OrderByDescending(s => order.IndexOf(s.Hwnd)))
        {
            if (!s.OnScreen || s.D != on) continue; (byte[] px, int w, int h) q; lock (Gpu.Lock) q = s.Snapshot(); int ox = s.X - on.Mon.L, oy = s.Y - on.Mon.T;
            for (int y = 0; y < q.h; y++) { int dy = y + oy; if (dy < 0 || dy >= h) continue; for (int x = 0; x < q.w; x++) { int dx = x + ox; if (dx < 0 || dx >= w) continue; int k = (y * q.w + x) * 4, o = (dy * w + dx) * 4; int ia = 255 - q.px[k + 3]; for (int c = 0; c < 3; c++) d[o + c] = (byte)Math.Min(255, q.px[k + c] + d[o + c] * ia / 255); } }
        }
        for (int i = 3; i < d.Length; i += 4) d[i] = 255; var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, d, w * 4); bmp.Freeze();
        Task.Run(() => { try { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(bmp)); using var f = File.Create(path); e.Save(f); } catch (Exception x) { Log.Write("shot: " + x.Message); } });
    }

    static bool shotMode; public static bool InScreenshots => shotMode; static IntPtr shotFor; static bool shotTimer;
    /// <summary>
    /// Normally the glass is invisible to screenshots, because it has to look at the screen behind itself.
    /// In this mode it holds a still picture instead, refreshed when you switch windows, so recordings can see it.
    /// </summary>
    static void ScreenshotMode(bool on)
    {
        if (on == shotMode) return; shotMode = on;
        if (on) { Grab(); if (!shotTimer) { shotTimer = true; Ui.Every(700, () => { if (shotMode && shotFor != N.GetForegroundWindow() && !WinAnim.Busy) Grab(); }); } }
        else { foreach (var s in Surface.All) s.ApplyAffinity(true); foreach (var d in Gpu.Displays) d.Paused = false; }
    }
    static int grab; static bool grabbing;
    static void Grab()
    {
        int mine = ++grab; grabbing = true; shotFor = N.GetForegroundWindow(); foreach (var s in Surface.All) s.ApplyAffinity(true);
        Ui.After(60, () => { if (!shotMode || mine != grab) return; foreach (var d in Gpu.Displays) { d.OneShot = true; d.Paused = false; } Ui.After(180, () => { if (shotMode && mine == grab) Grabbed(); }); });
    }
    static void Grabbed() { grabbing = false; foreach (var d in Gpu.Displays) { d.OneShot = false; d.Paused = true; } foreach (var s in Surface.All) s.ApplyAffinity(false); RedrawAll(); }
    /// <summary>A window is about to move. Recordings can't see Flipside while the still picture is being taken, so leave that for afterwards.</summary>
    public static void PutOffGrab() { if (!shotMode || !grabbing) return; grab++; shotFor = 0; Grabbed(); }

    // ---------- settings, start-up, leaving ----------

    /// <summary>"1.1", or "1.1.2" for a small fix. It comes from Flipside.csproj, so it only has to be changed there.</summary>
#if BETA
    public const bool Beta = true; public static string Kind = " beta";
#else
    public const bool Beta = false; public static string Kind = ""; // a word after the version number, for special builds
#endif
    public static string Version { get { var v = typeof(App).Assembly.GetName().Version; return (v.Build > 0 ? v.ToString(3) : v.ToString(2)) + Kind; } }
    public static void OpenSettings(string page) => SettingsWindow.Open(page);
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool AtLogin
    {
        get { if (Packed.On) return Packed.AtLogin; using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("Flipside") != null; }
        set { if (Packed.On) { Packed.AtLogin = value; return; } using var k = Registry.CurrentUser.CreateSubKey(RunKey); if (value) k.SetValue("Flipside", $"\"{Environment.ProcessPath}\""); else k.DeleteValue("Flipside", false); }
    }
    public static void LockNow() => Lock.Now(host);
    public static void Quit() { Awake.Set(false); quit = true; N.SetEvent(Gpu.Wake); }
    public static void Restart(string with = "") { try { Cleanup(); N.DestroyWindow(host); Process.Start(new ProcessStartInfo(Environment.ProcessPath, with) { UseShellExecute = true }); } catch (Exception e) { Log.Write("restart: " + e.Message); } quit = true; }
    static bool cleaned;
    static void Cleanup()
    {
        if (cleaned) return; cleaned = true;
        try { WinAnim.Stop(); } catch { }
        try { Live.Stop(); } catch { } try { Rounding.Stop(); } catch { }
        foreach (var b in Bars) try { b.Reserve(false); } catch { }
        try { Tray.Stop(); } catch { }
        try { foreach (var s in Surface.All) s.HideNow(); } catch { }
        try { Taskbar.Restore(Taskbar.OldState); } catch { }
        Log.Write("---- stopped");
    }
    /// <summary>Some crashes end a program before it can write anything down, so the guard does it.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static void Ended(int code) => Log.Write($"crash: Flipside closed by itself, code 0x{code:X8}");
    static int Guard(int pid, uint state, int anim)
    {
        int code = 0; try { using var p = Process.GetProcessById(pid); _ = p.SafeHandle; GC.Collect(2, GCCollectionMode.Aggressive, true, true); Lean.Shed(); p.WaitForExit(); code = p.ExitCode; } catch { }
        if (code != 0) Ended(code);
        Thread.Sleep(400); if (N.FindWindow(HostClass, null) == 0) { Taskbar.Restore(state); if (anim >= 0) WinAnim.SetNative(anim); Live.GiveBack(); } return 0;
    }
}
