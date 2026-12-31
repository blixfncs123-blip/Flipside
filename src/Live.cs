using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Core;
using Windows.Media.Playback;
using FeatureLevel = Vortice.Direct3D.FeatureLevel;
using Filter = Vortice.Direct3D11.Filter;

namespace Flipside;

/// <summary>
/// Moving wallpapers behind the desktop icons, on every screen. Flipside draws its own, and can loop a video file.
/// It never changes the wallpaper set in Windows: when it stops, that one is simply visible again.
/// Everything runs on one thread with its own graphics device, so the dock never waits for it.
/// </summary>
public static class Live
{
    public static readonly (string id, string name, float look)[] Own =
    {
        ("silk", "Silk", 6), ("tide", "Tide", 9), ("dunes", "Dunes", 9), ("fern", "Fern", 12), ("petals", "Petals", 14), ("graphite", "Graphite", 6),
        ("paper", "Cut paper", 8), ("marble", "Marbled ink", 20), ("retro", "Retro print", 10),
        ("blackhole", "Black hole", 40), ("galaxy", "Galaxy", 12), ("eclipse", "Eclipse", 25),
        ("vbars", "Bars", 3), ("vdots", "Dot matrix", 3), ("vring", "Ring", 3), ("vwave", "Wave", 3), ("vridge", "Ridges", 6), ("vrecord", "Record", 3), ("vpulse", "Ripples", 3), ("vblocks", "Skyline", 3),
    };
    /// <summary>These move to whatever the PC is playing.</summary>
    public static readonly HashSet<string> Music = new() { "vbars", "vdots", "vring", "vwave", "vridge", "vrecord", "vpulse", "vblocks" };
    /// <summary>The scenes from 1.0 were replaced, so anyone still using one gets the new one that suits it best.</summary>
    public static string Renamed(string w) => w switch { "own:snow" => "own:dunes", "own:aurora" => "own:fern", "own:space" => "own:galaxy", "own:sea" or "own:halo" or "own:prism" => "own:retro", "own:ribbon" => "own:marble", "own:warp" => "own:eclipse", "own:rain" => "own:graphite", _ => w };
    /// <summary>These get a row of their own in the picker.</summary>
    public static readonly HashSet<string> Space = new() { "blackhole", "galaxy", "eclipse" }; public static readonly HashSet<string> Handmade = new() { "paper", "marble", "retro" };
    /// <summary>Why the last choice didn't play, or null.</summary>
    public static volatile string Problem; /* goes up each time Wallpaper Engine has said yes or no */ public static volatile int Answers; public static volatile bool Playing;

    static Thread thread; static volatile int version; static volatile bool stop; static readonly AutoResetEvent kick = new(false); static bool quietedWE;

    /// <summary>Shows what the settings say. Safe to call from any thread, any number of times.</summary>
    public static void Apply()
    {
        if (Film.On) return; Problem = null; version++; kick.Set();
        if (ByEngine) { quietedWE = false; Order(() => { if (SteamRunning) Ask("play"); }); return; } // Wallpaper Engine remembers by itself which one it was showing
        if (string.IsNullOrEmpty(Config.I.Wallpaper)) { if (quietedWE) { quietedWE = false; Steam("play"); } return; }
        if (!quietedWE && SteamRunning) { quietedWE = true; Steam("stop"); }   // two moving wallpapers at once would only waste power
        if (thread == null) { stop = false; thread = new Thread(Loop) { IsBackground = true, Name = "wallpaper", Priority = ThreadPriority.BelowNormal }; thread.SetApartmentState(ApartmentState.MTA); thread.Start(); }
    }
    public static void Stop()
    {
        stop = true; kick.Set(); try { thread?.Join(1500); } catch { } thread = null; if (quietedWE) { quietedWE = false; Steam("play"); } try { orders.Wait(3000); } catch { }
    }
    /// <summary>For the guard process: wakes Wallpaper Engine again if Flipside died while standing in for it.</summary>
    public static void GiveBack() { if (!string.IsNullOrEmpty(Config.I.Wallpaper) && SteamRunning) Ask("play"); }
    static bool ByEngine => Config.I.Wallpaper?.StartsWith("steam:") == true;
    public static string Stats() => string.Join(" | ", screens.Select(s => $"{s.R.W}x{s.R.H} at {s.R.L}: {s.Drawn} pictures{(s.Hidden ? ", paused" : "")}"));
    public static void Choose(string w) { Config.I.Wallpaper = w; Config.Save(); Apply(); }

    // ---------- the wallpapers people already have in Wallpaper Engine ----------

    public record SteamItem(string Title, string Project, string Preview, string Type, string Film);
    static string enginePath; static bool looked;
    static string Engine
    {
        get
        {
            if (looked) return enginePath; looked = true;
            try { var p = Registry.GetValue(@"HKEY_CURRENT_USER\Software\WallpaperEngine", "installPath", null) as string; if (p != null && File.Exists(p)) enginePath = p; } catch { }
            return enginePath;
        }
    }
    public static bool HasSteam => Engine != null;
    static bool SteamRunning { get { foreach (var n in new[] { "wallpaper64", "wallpaper32" }) { var p = Process.GetProcessesByName(n); foreach (var x in p) x.Dispose(); if (p.Length > 0) return true; } return false; } }
    // orders go out one at a time and off the main thread, as Wallpaper Engine needs a moment for each
    static Task orders = Task.CompletedTask; static readonly object line = new();
    static void Order(Action a) { lock (line) orders = orders.ContinueWith(_ => { try { a(); } catch (Exception e) { Log.Write("wallpaper engine: " + e.Message); } }, TaskScheduler.Default); }
    static void Steam(string cmd) => Order(() => Ask(cmd));
    /// <summary>Gives Wallpaper Engine one order and says whether it took it. It drops orders while Windows is busy moving things around, and only mentions that in its log, so those are given again.</summary>
    static bool Ask(string cmd, params string[] more)
    {
        if (Engine == null) return false; var log = Path.Combine(Path.GetDirectoryName(Engine), "log.txt");
        for (int go = 0; go < 6; go++)
        {
            long was = Size(); int code = -1; var i = new ProcessStartInfo(Engine) { UseShellExecute = false, CreateNoWindow = true }; i.ArgumentList.Add("-control"); i.ArgumentList.Add(cmd); foreach (var m in more) i.ArgumentList.Add(m);
            using (var p = Process.Start(i)) { if (p != null && p.WaitForExit(4000)) code = p.ExitCode; } Thread.Sleep(60);
            if (!Dropped(was)) return code == 0; Thread.Sleep(250 + go * 150);
        }
        Log.Write("wallpaper engine didn't take: " + cmd); return false;
        long Size() { try { return new FileInfo(log).Length; } catch { return 0; } }
        bool Dropped(long from) { try { using var f = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); if (f.Length <= from) return false; f.Position = from; return new StreamReader(f).ReadToEnd().Contains("Command ignored"); } catch { return false; } }
    }
    /// <summary>Screens that Wallpaper Engine treats as one, mirrored or stretched. Those have to be named: just saying "screen 1" is refused.</summary>
    static List<(string name, int screens)> Groups()
    {
        var l = new List<(string, int)>();
        try
        {
            using var j = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Engine), "config.json")));
            var users = j.RootElement.EnumerateObject().Where(u => u.Value.ValueKind == JsonValueKind.Object && u.Value.TryGetProperty("general", out _)).ToList(); var mine = users.Where(u => u.Name.Equals(Environment.UserName, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var u in mine.Count > 0 ? mine : users)
                if (u.Value.GetProperty("general").TryGetProperty("wallpaperconfig", out var w) && w.ValueKind == JsonValueKind.Object && w.TryGetProperty("profile", out var p) && p.ValueKind == JsonValueKind.Object && p.TryGetProperty("groups", out var g) && g.ValueKind == JsonValueKind.Object) foreach (var x in g.EnumerateObject()) l.Add((x.Name, x.Value.ValueKind == JsonValueKind.Object && x.Value.TryGetProperty("monitors", out var m) && m.ValueKind == JsonValueKind.Array ? m.GetArrayLength() : 1));
        }
        catch (Exception e) { Log.Write("wallpaper engine screens: " + e.Message); }
        return l;
    }
    /// <summary>Everything in the user's own Wallpaper Engine library, without anything marked as adult.</summary>
    public static List<SteamItem> SteamItems()
    {
        var l = new List<SteamItem>(); if (Engine == null) return l; var home = Path.GetDirectoryName(Engine); var apps = Path.GetFullPath(Path.Combine(home, "..", ".."));
        foreach (var root in Environment.GetEnvironmentVariable("FLIPSIDE_STEAM_TEST") is { Length: > 0 } pretend ? new[] { pretend } : new[] { Path.Combine(home, "projects", "myprojects"), Path.Combine(apps, "workshop", "content", "431960") })
        {
            if (!Directory.Exists(root)) continue;
            foreach (var d in Directory.GetDirectories(root)) try
                {
                    var f = Path.Combine(d, "project.json"); if (!File.Exists(f)) continue; using var j = JsonDocument.Parse(File.ReadAllText(f), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); var r = j.RootElement;
                    string S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                    if (S("file") == null || S("contentrating") is string c && !c.Equals("Everyone", StringComparison.OrdinalIgnoreCase)) continue;
                    if (r.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array && t.EnumerateArray().Any(x => x.ToString() is "Mature" or "Questionable" or "NSFW")) continue;
                    var pic = S("preview") is string pv ? Path.Combine(d, pv) : null; var kind = S("type")?.ToLowerInvariant() ?? "scene"; var film = kind == "video" ? Path.Combine(d, S("file")) : null; l.Add(new SteamItem((S("title") ?? Path.GetFileName(d)).Trim(), f, pic != null && File.Exists(pic) ? pic : null, kind == "video" ? "Video" : kind == "web" ? "Web" : "Scene", film != null && File.Exists(film) ? film : null));
                }
                catch (Exception e) { Log.Write("wallpaper " + d + ": " + e.Message); }
        }
        return l.OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    /// <summary>Asks Wallpaper Engine itself to show one of its wallpapers.</summary>
    public static void OpenSteam(SteamItem s)
    {
        Problem = null; Order(() =>
        {
            if (!SteamRunning) { N.Open(Engine); for (int i = 0; i < 40 && !SteamRunning; i++) Thread.Sleep(150); Thread.Sleep(2500); }
            Ask("play"); bool ok = false; for (int go = 0; go < 4 && !ok; go++)
            {
                if (go > 0) Thread.Sleep(900); int done = 0; foreach (var g in Groups()) if (Ask("openWallpaper", "-file", s.Project, "-location", g.name)) { ok = true; done += g.screens; }
                if (done < Gpu.Displays.Count) for (int i = 0; i < Gpu.Displays.Count; i++) ok |= Ask("openWallpaper", "-file", s.Project, "-monitor", i.ToString());
            }
            Log.Write($"wallpaper engine {(ok ? "took" : "refused")} {Path.GetFileName(Path.GetDirectoryName(s.Project))}");
            if (!ok) { if (quietedWE) Ask("stop"); Problem = "Wallpaper Engine didn't want to show that one. Open Wallpaper Engine and pick it there."; Answers++; return; }
            if (!string.IsNullOrEmpty(Config.I.Wallpaper) && !ByEngine) Thread.Sleep(700); // time to get its first picture ready, before Flipside's own fades away on top of it
            quietedWE = false; Config.I.Wallpaper = "steam:" + s.Project; Config.Save(); version++; kick.Set(); Answers++;
        });
    }

    // ---------- windows behind the icons ----------

    public static bool Always; // for testing: keep drawing behind windows
    sealed class Screen { public IntPtr H; public RECT R; public IDXGISwapChain1 Sc; public ID3D11RenderTargetView Rtv; public int W, Hh, Drawn; public bool Hidden; public Page Old, New; }
    /// <summary>A picture that can be drawn to and then used in another, for changing from one wallpaper to the next.</summary>
    sealed class Page : IDisposable { public ID3D11Texture2D T; public ID3D11RenderTargetView R; public ID3D11ShaderResourceView V; public Page(int w, int h) { T = dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)); R = dev.CreateRenderTargetView(T); V = dev.CreateShaderResourceView(T); } public void Dispose() { V.Dispose(); R.Dispose(); T.Dispose(); } }
    static readonly List<Screen> screens = new(); static ID3D11Device dev; static ID3D11DeviceContext ctx; static IDXGIFactory2 fac; static ID3D11VertexShader vs; static ID3D11Buffer cb; static ID3D11SamplerState samp;
    const string Cls = "FlipsideWallpaper"; static readonly N.WndProc proc = (h, m, w, l) => m == 0x84 ? -1 : m == 0x14 ? 1 : N.DefWindowProc(h, m, w, l);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonProc p, IntPtr l); delegate bool MonProc(IntPtr m, IntPtr dc, IntPtr r, IntPtr l);
    [DllImport("kernel32")] static extern bool GetSystemPowerStatus(byte[] s);
    [DllImport("d3d11")] static extern int CreateDirect3D11SurfaceFromDXGISurface(IntPtr s, out IntPtr o);
    static IntPtr parent, icons;

    /// <summary>Finds the window that holds the desktop picture. Windows 11 24H2 moved it inside Progman; before that it was a WorkerW behind the icons.</summary>
    static bool FindDesktop()
    {
        var prog = N.FindWindow("Progman", null); if (prog == 0) return false; N.SendMessageTimeout(prog, 0x052C, 0xD, (IntPtr)1, 0, 1000, out _);
        icons = N.FindWindowEx(prog, 0, "SHELLDLL_DefView", null); if (icons != 0) { parent = prog; return true; }
        IntPtr found = 0; N.EnumWindows((h, _) => { if (N.FindWindowEx(h, 0, "SHELLDLL_DefView", null) != 0) found = N.FindWindowEx(0, h, "WorkerW", null); return true; }, 0); parent = found; return found != 0;
    }
    static void MakeWindows(bool sharp)
    {
        DropWindows(); if (!FindDesktop()) throw new Exception("couldn't find the desktop"); var list = new List<RECT>();
        MonProc each = (m, _, _, _) => { var i = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() }; if (N.GetMonitorInfo(m, ref i)) list.Add(i.rcMonitor); return true; }; EnumDisplayMonitors(0, 0, each, 0);
        N.GetWindowRect(parent, out var o);
        foreach (var r in list)
        {
            var s = new Screen { R = r }; s.H = N.CreateWindowEx(0x80000 | 0x20 | 0x08000000 | 0x80, Cls, "", 0x40000000 | 0x04000000, r.L - o.L, r.T - o.T, r.W, r.H, parent, 0, N.GetModuleHandle(null), 0);
            if (s.H == 0) throw new Exception("couldn't open behind the icons (" + Marshal.GetLastWin32Error() + ")"); SetLayeredWindowAttributes(s.H, 0, 255, 2); screens.Add(s);
            float k = sharp ? 1 : Math.Min(1, 1920f / Math.Max(r.W, r.H)); s.W = Math.Max(16, (int)(r.W * k)); s.Hh = Math.Max(16, (int)(r.H * k));
            s.Sc = fac.CreateSwapChainForHwnd(dev, s.H, new SwapChainDescription1((uint)s.W, (uint)s.Hh, Format.B8G8R8A8_UNorm, false, Usage.RenderTargetOutput, 2, Scaling.Stretch, SwapEffect.FlipDiscard, Vortice.DXGI.AlphaMode.Ignore));
            fac.MakeWindowAssociation(s.H, WindowAssociationFlags.IgnoreAll); using (var t = s.Sc.GetBuffer<ID3D11Texture2D>(0)) s.Rtv = dev.CreateRenderTargetView(t);
        }
    }
    static void ShowWindows()
    {
        foreach (var s in screens) N.SetWindowPos(s.H, icons, 0, 0, 0, 0, N.SWP_NOSIZE | N.SWP_NOMOVE | N.SWP_NOACTIVATE | N.SWP_SHOW | (icons == 0 ? N.SWP_NOZORDER : 0));
    }
    static void DropPages() { foreach (var s in screens) { s.Old?.Dispose(); s.New?.Dispose(); s.Old = s.New = null; } }
    static void DropWindows() { DropPages(); foreach (var s in screens) { s.Rtv?.Dispose(); s.Sc?.Dispose(); if (s.H != 0) N.DestroyWindow(s.H); } screens.Clear(); ctx?.ClearState(); ctx?.Flush(); }

    /// <summary>True when a maximised or full-screen window hides this whole screen, so there is nothing to draw for.</summary>
    internal static bool Buried(RECT m)
    {
        bool hit = false; var work = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() }; N.GetMonitorInfo(N.MonitorFromPoint(new POINT { X = m.L + 5, Y = m.T + 5 }, 2), ref work); var w = work.rcWork;
        N.EnumWindows((h, _) =>
        {
            if (!N.IsWindowVisible(h) || N.IsIconic(h)) return true; long ex = (long)N.GetWindowLongPtr(h, -20); if ((ex & 0x80020) != 0 || N.Cloaked(h)) return true;
            var c = N.Class(h); if (c is "Progman" or "WorkerW" || c.StartsWith("Flipside")) return true; var r = N.Frame(h); if (r.L <= w.L + 2 && r.T <= w.T + 2 && r.R >= w.R - 2 && r.B >= w.B - 2) { hit = true; return false; } return true;
        }, 0); return hit;
    }
    static volatile bool busy;
    /// <summary>Whether somebody is working in an app right now. The desktop, the taskbar and Flipside itself don't count, and for the blink in which nothing is in front it stays as it was.</summary>
    static bool Using(bool was) => Using(N.GetForegroundWindow(), was);
    internal static bool Using(IntPtr h, bool was) { if (h == 0) return was; N.GetWindowThreadProcessId(h, out uint pid); return pid != Environment.ProcessId && !N.IsIconic(h) && Apps.IsAppWindow(h); }
    /// <summary>Another window came to the front, so look now instead of at the next half second.</summary>
    public static void Front() { if (!Config.I.WallpaperRest || thread == null) return; front = true; kick.Set(); } static volatile bool front;
    internal static bool Saving() { var b = new byte[12]; return GetSystemPowerStatus(b) && b[3] == 1; }

    // ---------- the thread ----------

    [StructLayout(LayoutKind.Sequential)] unsafe struct CB { public Vector4 A, B, C, D; public fixed float F[32]; } // seconds, shape of the screen, width, height | fade, video width, video height, how to change over | loudness, bass, middle, treble | colour, travel | 32 bands of sound
    static unsafe CB Fill(float t, float shape, int w, int h, Movie f, bool music, bool still = false)
    {
        var k = new CB { A = new(t, shape, w, h), B = new(1, f?.W ?? 1, f?.H ?? 1, 0) }; if (!music) return k; int c = Config.I.MusicColour >= 0 ? Config.I.MusicColour : Media.Tone; k.D = new(((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f, still ? 3 : Beat.Travel);
        for (int i = 0; i < 32; i++) k.F[i] = still ? .18f + .62f * MathF.Exp(-i * .055f) * (.55f + .45f * MathF.Sin(i * 1.7f + 1) * MathF.Sin(i * .6f + 2)) : Beat.Bands[i]; k.C = still ? new(.55f, .6f, .5f, .4f) : new(Beat.Level, Beat.Bass, Beat.Middle, Beat.Treble); return k;
    }
    static void Loop()
    {
        int seen = -1; ID3D11PixelShader ps = null; Movie film = null; double clock = 0, shown = 0, speed = 1; bool woke = false, music = false; ID3D11PixelShader mix = null; double turn = -1; int how = 1; long last = Stopwatch.GetTimestamp(), look = 0; string now = null; var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = N.GetModuleHandle(null), lpszClassName = Cls }; N.RegisterClassEx(ref wc);
        void Clear() { turn = -1; mix?.Dispose(); mix = null; film?.Dispose(); film = null; ps?.Dispose(); ps = null; DropWindows(); now = null; Playing = false; }
        while (!stop)
        {
            try
            {
                while (N.PeekMessage(out var m, 0, 0, 0, 1)) { N.TranslateMessage(ref m); N.DispatchMessage(ref m); }
                if (seen != version)
                {
                    seen = version; look = 0; var want = Config.I.Wallpaper ?? ""; if (want.StartsWith("steam:")) want = "";
                    if (want != now)
                    {
                        how = Array.IndexOf(Changes, Config.I.Transition); bool swap = how > 0 && now != null && film == null && !want.StartsWith("video:") && want.Length > 0 && screens.Count > 0 && !first && screens.Any(s => !s.Hidden);
                        if (swap)
                        {
                            // keep the last picture of the old one, so the new one can come in over it
                            foreach (var s in screens) { s.Old ??= new Page(s.W, s.Hh); s.New ??= new Page(s.W, s.Hh); Paint(ctx, s.Old.R, s.W, s.Hh, vs, ps, cb, samp, null, Fill((float)clock, s.W / (float)s.Hh, s.W, s.Hh, null, music)); }
                            mix ??= dev.CreatePixelShader(Gpu.Shader("blend_", "ps_5_0", Art)); ps.Dispose(); ps = null; now = null; turn = 0;
                        }
                        else { if (how > 0 && now != null && want.Length == 0) FadeAway(); Clear(); if (want.Length == 0) continue; if (dev == null) Device(); }
                        if (want.StartsWith("video:")) { film = new Movie(want[6..]); ps = dev.CreatePixelShader(Gpu.Shader("play", "ps_5_0", Art)); }
                        else { var id = want.Replace("own:", ""); if (!Own.Any(x => x.id == id)) throw new Exception("no wallpaper called " + id); ps = dev.CreatePixelShader(Gpu.Shader(id, "ps_5_0", Art)); }
                        music = film == null && Music.Contains(want.Replace("own:", "")); if (!swap) MakeWindows(film != null); now = want; shown = 0; clock = 5; foreach (var o in Own) if ("own:" + o.id == want) clock = o.look; speed = Config.I.WallpaperMotion ? 1 : 0; bool open = false; Log.Write("wallpaper " + (film != null ? "video" : want) + $" on {screens.Count} screens"); _ = open; if (!swap) first = true;
                    }
                }
                if (lighten) { lighten = false; if (dev != null) { ctx.Flush(); using var d3 = dev.QueryInterface<IDXGIDevice3>(); d3.Trim(); } }
                if (now == null) { kick.WaitOne(1000); continue; }
                long t = Environment.TickCount64;
                if (t > look || front)
                {
                    front = false; look = t + 500; if (!N.IsWindow(parent) || screens.Any(s => !N.IsWindow(s.H))) { Log.Write("desktop restarted, putting the wallpaper back"); DropWindows(); Thread.Sleep(1500); MakeWindows(film != null); first = true; }
                    bool save = Saving(); foreach (var s in screens) { bool was = s.Hidden; s.Hidden = save || !Always && Buried(s.R); woke |= was && !s.Hidden; } bool any = screens.Any(s => !s.Hidden); if (music && any && Config.I.WallpaperMotion) Beat.Want(); busy = Config.I.WallpaperRest && Using(busy); film?.Run(any && (Config.I.WallpaperMotion && !Lean.Away && !busy || shown < 1)); Playing = any;
                }
                if (film?.Failed != null) { Problem = film.Failed; Log.Write("wallpaper video: " + film.Failed); Clear(); if (quietedWE) { quietedWE = false; Steam("play"); } continue; }
                long n0 = Stopwatch.GetTimestamp(); double dt = Math.Min(.1, (n0 - last) / (double)Stopwatch.Frequency); last = n0;
                if (!first && screens.All(s => s.Hidden)) { kick.WaitOne(250); continue; }
                // motion switched off: it glides to a stop, and after that nothing is drawn at all. A video shows its first second, so it doesn't stop on a black picture
                bool move = Config.I.WallpaperMotion && !Lean.Away && !busy; speed = move ? Math.Min(1, speed + dt) : Math.Max(0, speed - dt); if (!move && !first && !woke && turn < 0 && (film != null ? shown >= 1 : speed <= 0)) { kick.WaitOne(500); continue; }
                clock += dt * speed * speed * (3 - 2 * speed); bool fresh = film == null || film.Next(); if (film != null && !film.Ready) { kick.WaitOne(15); continue; }
                if (fresh || first || woke)
                {
                    shown += dt; foreach (var s in screens) if (!s.Hidden || first || turn >= 0)
                        {
                            if (turn < 0) { Draw(s, ps, film, (float)clock, music, s.Rtv); continue; }
                            Draw(s, ps, film, (float)clock, music, s.New.R); ctx.PSSetShaderResource(1, s.New.V); double p = Math.Min(1, turn / .85); var k = Fill((float)(p < .5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2), s.W / (float)s.Hh, s.W, s.Hh, null, false); k.B.W = how; Paint(ctx, s.Rtv, s.W, s.Hh, vs, mix, cb, samp, s.Old.V, k); ctx.PSSetShaderResource(1, null); Flip(s);
                        }
                    if (turn >= 0 && (turn += dt) > .86) { turn = -1; DropPages(); woke = true; continue; }
                    woke = false; if (first) { first = false; ShowWindows(); }
                }
                int left = (turn >= 0 ? 8 : music && Beat.Level > .004f ? 16 : film == null ? 40 : 12) - (int)((Stopwatch.GetTimestamp() - n0) * 1000 / Stopwatch.Frequency); if (left > 0) kick.WaitOne(left);
            }
            catch (Exception e)
            {
                Log.Write("wallpaper: " + e.Message); Problem = "This wallpaper couldn't be shown."; try { Clear(); } catch { } if (dev != null && dev.DeviceRemovedReason.Failure) { DropDevice(); seen = -1; } Thread.Sleep(500);
            }
        }
        try { Clear(); DropDevice(); } catch { }
    }
    static bool first; static volatile bool lighten;
    /// <summary>Has the wallpaper's own graphics hand back what it doesn't need, the next time round.</summary>
    public static void Lighten() { if (thread == null) return; lighten = true; kick.Set(); }
    static void Device()
    {
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport | DeviceCreationFlags.PreventInternalThreadingOptimizations, new[] { FeatureLevel.Level_11_0 }, out dev, out ctx).CheckError(); using (var mt = ctx.QueryInterface<ID3D11Multithread>()) mt.SetMultithreadProtected(true);
        using (var d = dev.QueryInterface<IDXGIDevice1>()) { d.SetMaximumFrameLatency(1); using var a = d.GetAdapter(); fac = a.GetParent<IDXGIFactory2>(); }
        vs = dev.CreateVertexShader(Gpu.Shader("wallVs", "vs_5_0", Art)); cb = dev.CreateBuffer((uint)Marshal.SizeOf<CB>(), BindFlags.ConstantBuffer);
        samp = dev.CreateSamplerState(new SamplerDescription { Filter = Filter.MinMagMipLinear, AddressU = TextureAddressMode.Clamp, AddressV = TextureAddressMode.Clamp, AddressW = TextureAddressMode.Clamp, MaxLOD = float.MaxValue, MaxAnisotropy = 1 });
    }
    static void DropDevice() { samp?.Dispose(); cb?.Dispose(); vs?.Dispose(); fac?.Dispose(); ctx?.Dispose(); dev?.Dispose(); dev = null; ctx = null; }

    static unsafe void Paint(ID3D11DeviceContext c, ID3D11RenderTargetView rtv, int w, int h, ID3D11VertexShader v, ID3D11PixelShader p, ID3D11Buffer b, ID3D11SamplerState sm, ID3D11ShaderResourceView tex, in CB k)
    {
        fixed (CB* q = &k) c.UpdateSubresource(b, 0, null, (IntPtr)q, 0, 0); c.OMSetRenderTargets(rtv); c.OMSetBlendState(null); c.RSSetViewport(0, 0, w, h); c.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip); c.IASetInputLayout(null);
        c.VSSetShader(v); c.PSSetShader(p); c.PSSetConstantBuffer(1, b); if (tex != null) { c.PSSetSampler(0, sm); c.PSSetShaderResource(0, tex); } c.Draw(4, 0); if (tex != null) c.PSSetShaderResource(0, null);
    }
    /// <summary>Ways to change from one wallpaper to the next, in the order the shader knows them.</summary>
    public static readonly string[] Changes = { "None", "Fade", "Circle", "Wipe", "Slide" };
    /// <summary>Thins the windows out, so the wallpaper behind them comes through softly.</summary>
    static void FadeAway() { for (int i = 1; i <= 24; i++) { float p = i / 24f; foreach (var s in screens) SetLayeredWindowAttributes(s.H, 0, (byte)(255 * (1 - p * p * (3 - 2 * p))), 2); Thread.Sleep(16); } }
    static void Draw(Screen s, ID3D11PixelShader ps, Movie f, float t, bool music, ID3D11RenderTargetView to)
    {
        s.Drawn++; Paint(ctx, to, s.W, s.Hh, vs, ps, cb, samp, f?.Srv, Fill(t, s.W / (float)s.Hh, s.W, s.Hh, f, music)); if (to == s.Rtv) Flip(s);
    }
    static void Flip(Screen s)
    {
        if ((uint)s.Sc.Present(0, PresentFlags.None).Code == 0x087A0001) s.Hidden = true; // the screen is off or locked; looked at again in half a second
    }

    // ---------- for the test bench: the same pictures, drawn where they're asked for ----------
    static readonly Dictionary<string, ID3D11PixelShader> scenes = new(); static ID3D11VertexShader sVs; static ID3D11Buffer sCb; static ID3D11SamplerState sSm; static (ID3D11Texture2D t, ID3D11RenderTargetView r, ID3D11ShaderResourceView v)[] sPages;
    public static void Scene(ID3D11RenderTargetView to, int w, int h, string now, string was, float p, float t)
    {
        ID3D11PixelShader Ps(string id) { id = id.Replace("own:", ""); if (id == "" || id.Contains(':')) id = "graphite"; if (!scenes.TryGetValue(id, out var s)) scenes[id] = s = Gpu.Dev.CreatePixelShader(Gpu.Shader(id, "ps_5_0", Art)); return s; } float At(string id) => t + Own.FirstOrDefault(o => "own:" + o.id == id).look;
        if (sVs == null) { sVs = Gpu.Dev.CreateVertexShader(Gpu.Shader("wallVs", "vs_5_0", Art)); sCb = Gpu.Dev.CreateBuffer((uint)Marshal.SizeOf<CB>(), BindFlags.ConstantBuffer); sSm = Gpu.Dev.CreateSamplerState(new SamplerDescription { Filter = Filter.MinMagMipLinear, AddressU = TextureAddressMode.Clamp, AddressV = TextureAddressMode.Clamp, AddressW = TextureAddressMode.Clamp, MaxLOD = float.MaxValue, MaxAnisotropy = 1 }); }
        bool M(string id) => Music.Contains(id.Replace("own:", "")); int how = Array.IndexOf(Changes, Config.I.Transition); if (was == null || how <= 0) { Paint(Gpu.Ctx, to, w, h, sVs, Ps(now), sCb, null, null, Fill(At(now), w / (float)h, w, h, null, M(now))); return; }
        if (sPages == null) sPages = Enumerable.Range(0, 2).Select(_ => { var x = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)); return (x, Gpu.Dev.CreateRenderTargetView(x), Gpu.Dev.CreateShaderResourceView(x)); }).ToArray();
        Paint(Gpu.Ctx, sPages[0].r, w, h, sVs, Ps(was), sCb, null, null, Fill(At(was), w / (float)h, w, h, null, M(was))); Paint(Gpu.Ctx, sPages[1].r, w, h, sVs, Ps(now), sCb, null, null, Fill(At(now), w / (float)h, w, h, null, M(now)));
        var k = Fill(p < .5f ? 4 * p * p * p : 1 - MathF.Pow(-2 * p + 2, 3) / 2, w / (float)h, w, h, null, false); k.B.W = how; Gpu.Ctx.OMSetRenderTargets(to); Gpu.Ctx.PSSetShaderResource(1, sPages[1].v); Paint(Gpu.Ctx, to, w, h, sVs, Ps("blend_"), sCb, sSm, sPages[0].v, k); Gpu.Ctx.PSSetShaderResource(1, null);
    }

    static Movie sFilm;
    /// <summary>The newest picture of a video wallpaper, for the lock screen. False until there is one, or if it can't be played.</summary>
    public static bool FilmScene(ID3D11RenderTargetView to, int w, int h, string path)
    {
        if (sFilm == null) { dev ??= Gpu.Dev; sFilm = new Movie(path); } if (sFilm.Failed != null) return false; sFilm.Next(); if (!sFilm.Ready) return false; if (!scenes.TryGetValue("play", out var ps)) scenes["play"] = ps = Gpu.Dev.CreatePixelShader(Gpu.Shader("play", "ps_5_0", Art));
        if (sVs == null) { sVs = Gpu.Dev.CreateVertexShader(Gpu.Shader("wallVs", "vs_5_0", Art)); sCb = Gpu.Dev.CreateBuffer((uint)Marshal.SizeOf<CB>(), BindFlags.ConstantBuffer); sSm = Gpu.Dev.CreateSamplerState(new SamplerDescription { Filter = Filter.MinMagMipLinear, AddressU = TextureAddressMode.Clamp, AddressV = TextureAddressMode.Clamp, AddressW = TextureAddressMode.Clamp, MaxLOD = float.MaxValue, MaxAnisotropy = 1 }); }
        Paint(Gpu.Ctx, to, w, h, sVs, ps, sCb, sSm, sFilm.Srv, Fill(0, w / (float)h, w, h, sFilm, false)); return true;
    }

    /// <summary>A still of one of the built-in wallpapers, for the picker.</summary>
    public static BitmapSource Still(string id, int w, int h, float later = 0)
    {
        lock (Gpu.Lock)
        {
            using var v = Gpu.Dev.CreateVertexShader(Gpu.Shader("wallVs", "vs_5_0", Art)); using var p = Gpu.Dev.CreatePixelShader(Gpu.Shader(id, "ps_5_0", Art)); using var b = Gpu.Dev.CreateBuffer((uint)Marshal.SizeOf<CB>(), BindFlags.ConstantBuffer);
            using var t = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.RenderTarget)); using var r = Gpu.Dev.CreateRenderTargetView(t);
            Paint(Gpu.Ctx, r, w, h, v, p, b, null, null, Fill(Own.First(x => x.id == id).look + later, w / (float)h, w, h, null, Music.Contains(id), true)); var px = Gpu.ReadBack(t, w, h); for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            var s = BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, w * 4); s.Freeze(); return s;
        }
    }

    // ---------- video files ----------

    /// <summary>Loops a video without sound, decoded by Windows on the graphics card.</summary>
    sealed class Movie : IDisposable
    {
        readonly MediaPlayer p; volatile bool arrived, opened; public volatile string Failed; ID3D11Texture2D tex; public ID3D11ShaderResourceView Srv; IDirect3DSurface surf; public int W, H; public bool Ready;
        public Movie(string path)
        {
            if (!File.Exists(path)) { Failed = "That video isn't there any more."; return; }
            p = new MediaPlayer { IsMuted = true, IsLoopingEnabled = true, IsVideoFrameServerEnabled = true, AutoPlay = true }; p.CommandManager.IsEnabled = false; // keeps it out of the media controls
            p.VideoFrameAvailable += (_, _) => { arrived = true; kick.Set(); }; p.MediaOpened += (_, _) => opened = true; p.MediaFailed += (_, e) => Failed = "Windows can't play this video. Try an MP4 (H.264).";
            p.Source = MediaSource.CreateFromUri(new Uri(path));
        }
        public void Run(bool on) { if (p == null || !opened) return; var s = p.PlaybackSession.PlaybackState; if (on && s == MediaPlaybackState.Paused) p.Play(); else if (!on && s == MediaPlaybackState.Playing) p.Pause(); }
        /// <summary>Fetches the newest frame. False if nothing new has come.</summary>
        public bool Next()
        {
            if (!arrived || !opened) return false; arrived = false;
            if (tex == null)
            {
                W = (int)p.PlaybackSession.NaturalVideoWidth; H = (int)p.PlaybackSession.NaturalVideoHeight; if (W == 0 || H == 0) { Failed = "There's no picture in this video."; return false; }
                tex = dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)W, (uint)H, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)); Srv = dev.CreateShaderResourceView(tex);
                using var d = tex.QueryInterface<IDXGISurface>(); Marshal.ThrowExceptionForHR(CreateDirect3D11SurfaceFromDXGISurface(d.NativePointer, out var ip)); surf = WinRT.MarshalInterface<IDirect3DSurface>.FromAbi(ip); Marshal.Release(ip);
            }
            p.CopyFrameToVideoSurface(surf); return Ready = true;
        }
        public void Dispose() { try { if (p != null) { p.Pause(); p.Source = null; p.Dispose(); } } catch { } surf?.Dispose(); Srv?.Dispose(); tex?.Dispose(); }
    }

    // ---------- the pictures themselves, all drawn from scratch ----------

    internal const string Art = @"
cbuffer W:register(b1){ float4 wa,wb,wc,wd,wf[8]; }; Texture2D T2:register(t1);
struct Q{ float4 pos:SV_Position; float2 uv:TEXCOORD0; };
Q wallVs(uint id:SV_VertexID){ Q o; o.uv=float2(id&1,id>>1); o.pos=float4(o.uv.x*2-1,1-o.uv.y*2,0,1); return o; }
float h1(float n){ return frac(sin(n*127.1)*43758.5453); }
float h2(float2 p){ p=frac(p*float2(123.34,456.21)); p+=dot(p,p+45.32); return frac(p.x*p.y); }
float2 h22(float2 p){ float n=h2(p); return float2(n,h2(p+n+7.3)); }
float vn(float2 p){ float2 i=floor(p),f=frac(p); f=f*f*(3-2*f); return lerp(lerp(h2(i),h2(i+float2(1,0)),f.x),lerp(h2(i+float2(0,1)),h2(i+1),f.x),f.y); }
float fbm(float2 p){ float a=.5,s=0; [unroll] for(int i=0;i<5;i++){ s+=a*vn(p); p=float2(p.x*1.6-p.y*1.2,p.x*1.2+p.y*1.6)+3.1; a*=.5; } return s; }
float4 fin(float3 c,float2 px){ return float4(saturate(c*wb.x+(noise(px)-.5)/180.0),1); }
float2 mid(Q i){ return (i.uv-.5)*float2(wa.y,1); }  // y down, height 1
float3 pal(float t){ t=saturate(t)*4; float3 a=float3(.07,.035,.19),b=float3(.27,.07,.50),c=float3(.78,.13,.50),d=float3(1,.38,.30),e=float3(1,.70,.36);
  return t<1?lerp(a,b,t):t<2?lerp(b,c,t-1):t<3?lerp(c,d,t-2):lerp(d,e,t-3); }
float4 silk(Q i):SV_Target{
  float2 p=mid(i); float s=sin(-.52),k0=cos(-.52); float2 q=float2(p.x*k0-p.y*s,p.x*s+p.y*k0); float t=wa.x; float3 col=pal(.02+.10*(q.x+.5));
  [loop] for(int k=0;k<8;k++){
    float c=-1.02+k*.27+.095*sin(q.x*(2.1+.23*k)+k*1.9+t*.34)+.045*sin(q.x*4.3-k*2.3-t*.27);
    float d=q.y-c; float aa=saturate(d*wa.w*.8+.5); col*=1-.50*exp(-max(-d,0)*17)*(1-aa);
    float3 b=pal(.10+k*.105+q.x*.34+.05*sin(t*.2+k)); float fold=exp(-max(d,0)*4.6);
    col=lerp(col,b*(.16+.95*fold)+pal(.55+k*.06)*exp(-max(d,0)*70)*.42,aa);
  }
  return fin(col,i.pos.xy);
}

float3 ramp(float t,float3 a,float3 b,float3 c,float3 d,float3 e){ float4 x=saturate(t)*4-float4(0,1,2,3); float y=saturate(t)*4-4; float4 w=exp(-x*x*1.7); float v=exp(-y*y*1.7); return (a*w.x+b*w.y+c*w.z+d*w.w+e*v)/(dot(w,1)+v); }
float2 turn(float2 p,float a){ float s=sin(a),c=cos(a); return float2(p.x*c-p.y*s,p.x*s+p.y*c); }
float edge(float d){ return saturate(d*wa.w*.8+.5); }

// long blue swells
float3 cTide(float t){ return ramp(t,float3(.01,.03,.14),float3(.02,.16,.50),float3(.03,.45,.86),float3(.28,.80,.95),float3(.86,.98,.98)); }
float4 tide(Q i):SV_Target{
  float2 p=mid(i),q=turn(p,.22); float t=wa.x; float3 col=cTide(.03+.16*(q.x+.6));
  [loop] for(int k=0;k<7;k++){
    float w=1.25+.21*k,a=.150-.010*k,ph=k*2.35+t*.20,w2=2.9+k*.3,ph2=k*1.3-t*.15; float c=-.66+k*.215+a*sin(q.x*w+ph)+.032*sin(q.x*w2+ph2);
    float sl=a*w*cos(q.x*w+ph)+.032*w2*cos(q.x*w2+ph2); float d=(q.y-c)/sqrt(1+sl*sl); float aa=edge(d); col*=1-.55*exp(-max(-d,0)*13)*(1-aa);
    float u=.10+k*.095+q.x*.16+sl*.55; float3 b=cTide(u)*(.20+.85*exp(-max(d,0)*3.6))+cTide(u+.30)*exp(-max(d,0)*26)*.30+cTide(u+.5)*exp(-max(d,0)*150)*.35; col=lerp(col,b,aa);
  }
  return fin(col,i.pos.xy);
}

float grainy(float2 px){ return h2(floor(px)+.5)+h2(floor(px*.5)+7.5)*.6-.8; }
float4 mat(float3 c,float2 px,float g){ float l=dot(c,float3(.3,.6,.1)); c+=grainy(px)*g*(.35+l*(1-l)*2.6); return float4(saturate(c*wb.x),1); }
float fibre(float2 p){ return (vn(p*float2(310,96)+3)+vn(p*float2(88,340)+9)-1)*.5+(fbm(p*34)-.48)*.7; }

// little worn spots, round and uneven, where the ink has come off
float worn(float2 p,float n,float much){ float s=0; [unroll] for(int k=0;k<2;k++){ float2 g=turn(p,k*.7+.3)*n*(1+k*.8)+.25*float2(vn(p*n*2.3),vn(p*n*2.3+5)),c=floor(g),f=frac(g)-.5; float2 q=h22(c+k*13); float R=.06+.26*q.x*q.x; s=max(s,smoothstep(R,R*.65,length((f-(q-.5)*.5)*float2(1,1+q.y)))*step(1-much,h2(c+k*7+2))); } return s; }

// a fan of see-through petals
float3 cPetal(float t){ return ramp(t,float3(.24,.07,.16),float3(.55,.15,.22),float3(.79,.33,.27),float3(.90,.58,.41),float3(.96,.83,.69)); }
float4 petals(Q i):SV_Target{
  float2 p=mid(i); float t=wa.x; float2 o=float2(0,.74); float3 col=lerp(float3(.085,.055,.080),float3(.30,.13,.17),saturate(1.35-length(p-o)));
  [loop] for(int n=0;n<15;n++){
    int m=n/2; float side=(n&1)?1:-1; float a=n==14?0:side*(1.60-m*.222); a+=.040*sin(t*.23+n*1.7); float len=1.20+.05*sin(t*.19+n*2.1)-.06*abs(a); float2 q=turn(p-o,-a); float y=-q.y/len; if(y<.002||y>1.2) continue;
    float w2=.110*pow(y,1.4)*(1-y),g2=.110*(1.4*pow(y,.4)*(1-y)-pow(y,1.4))/len; float d=(w2-q.x*q.x)/max(length(float2(2*q.x,g2)),.004); float aa=edge(d); float across=clamp(q.x/sqrt(max(w2,.0004)),-1,1);
    col*=1-.36*exp(-max(-d,0)*24)*(1-aa)*smoothstep(0,.15,y);
    y=min(y,1); float3 b=cPetal(.02+y*.86-.10*abs(a)+.07*across)*(.42+.62*y)*(.90-.20*across*side); b+=cPetal(.45+y*.5)*exp(-max(d,0)*15)*.17; b*=.94+.12*vn(float2(across*17+n*5,y*2.2)); col=lerp(col,b,aa*.97);
  }
  return mat(col,i.pos.xy,.030);
}

// soft and light, for people who like a bright desktop
float3 cDune(float t){ return ramp(t,float3(.66,.76,1),float3(.95,.76,.97),float3(1,.74,.78),float3(1,.84,.68),float3(1,.96,.88)); }
float4 dunes(Q i):SV_Target{
  float2 p=mid(i),q=turn(p,-.16); float t=wa.x; float3 col=lerp(float3(.70,.79,.97),float3(.99,.90,.90),saturate(p.y+.62+.15*p.x));
  [loop] for(int k=0;k<7;k++){
    float w=1.5+.17*k,ph=k*2.05+t*.17,ph2=k*3.1-t*.13; float c=-.38+k*.155+.105*sin(q.x*w+ph)+.030*sin(q.x*3.4+ph2); float sl=.105*w*cos(q.x*w+ph)+.102*cos(q.x*3.4+ph2);
    float d=(q.y-c)/sqrt(1+sl*sl); float aa=edge(d); col*=1-float3(.26,.25,.13)*exp(-max(-d,0)*11)*(1-aa);
    float3 b=cDune(.10+k*.115-q.x*.20-sl*.9); b*=lerp(float3(.90,.85,.97),1.04,exp(-max(d,0)*4.6)); b+=exp(-max(d,0)*42)*.12; col=lerp(col,b,aa);
  }
  return fin(col,i.pos.xy);
}

// green blades sweeping out of a corner
float3 cFern(float t){ return ramp(t,float3(.015,.055,.055),float3(.05,.17,.14),float3(.16,.33,.22),float3(.42,.53,.32),float3(.74,.76,.54)); }
float4 fern(Q i):SV_Target{
  float2 p=mid(i); float t=wa.x; float2 o=float2(.58*wa.y,.66); float3 col=float3(.0,.030,.045);
  [loop] for(int k=0;k<11;k++){
    float a=-.28+k*.262+.030*sin(t*.21+k*1.3); float R=1.32+.10*sin(k*2.1+t*.16); float2 v=p-o-R*float2(cos(-a),sin(-a))*float2(-1,1); float r=length(v); float d=R-r; float aa=edge(d); float far=length(p-o);
    col*=1-.60*exp(-max(-d,0)*14)*(1-aa); float u=.04+k*.050+far*.24; float3 b=cFern(u)*(.24+.80*exp(-max(d,0)*4.0))+cFern(u+.2)*exp(-max(d,0)*70)*.14; b*=.95+.10*vn(float2(d*150,k*9)); col=lerp(col,b,aa);
  }
  return mat(col,i.pos.xy,.030);
}

// quiet and nearly black
float4 graphite(Q i):SV_Target{
  float2 p=mid(i),q=turn(p,.62); float t=wa.x; float3 col=float3(.020,.021,.026);
  [loop] for(int k=0;k<6;k++){
    float w=1.7+.25*k,ph=k*2.6+t*.19; float c=-.86+k*.33+.120*sin(q.x*w+ph)+.030*sin(q.x*3.7-k*1.7-t*.16); float sl=.120*w*cos(q.x*w+ph)+.111*cos(q.x*3.7-k*1.7-t*.16); float d=(q.y-c)/sqrt(1+sl*sl); float aa=edge(d);
    col*=1-.70*exp(-max(-d,0)*12)*(1-aa); float g=.55+.45*sin(q.x*1.5+k*1.9+t*.12); float3 b=float3(.185,.192,.220)*(.18+.95*exp(-max(d,0)*4.4)*g); b+=lerp(float3(.62,.68,.80),float3(.95,.80,.66),saturate(.5+.8*p.x))*exp(-max(d,0)*85)*(.10+.62*g*g); col=lerp(col,b,aa);
  }
  return fin(col,i.pos.xy);
}

// ---- space ----
float stars(float2 p,float n,float t){ float2 g=p*n,c=floor(g),f=frac(g)-.5; float2 r=h22(c); float d=length(f-(r-.5)*.8); float b=h2(c+3.7); return step(.80,b)*smoothstep(.09,0,d)*(.55+.45*sin(t*(.6+r.x*1.8)+r.y*40))*(b-.8)*5; }

// light bent around a black hole: every ray is followed past it, and picks up the glowing disk wherever it crosses it
float disk(float2 p,float r,float t){
  float om=7.5/pow(r,1.5),T=22,s=0; [unroll] for(int k=0;k<2;k++){ float ph=frac(t/T+k*.5); float2 q=turn(p,-om*((ph-.5)*T*.42+3)-k*2.1); float n=(fbm(q*1.25+k*9)-.5)*1.05+.42+vn(q*4.2+k*4)*.24+vn(float2(r*7.5,k*3+.5))*.20; s+=n*(1-abs(ph*2-1)); } return s;
}
float4 blackhole(Q i):SV_Target{
  float2 p=turn(mid(i)-float2(.10,-.02),.27); float t=wa.x; float cs=.9925,sn=.1222; float3 ro=float3(0,sn,-cs)*15; float3 v=normalize(float3(p.x,-p.y,1.62)); v=float3(v.x,v.y*cs-v.z*sn,v.y*sn+v.z*cs); float3 x=ro; float3 hh=cross(x,v); float h=dot(hh,hh);
  float3 c=0; float tr=1; bool gone=false; float near0=99;
  [loop] for(int k=0;k<110;k++){
    float r2=dot(x,x),r=sqrt(r2); near0=min(near0,r); if(r<1.02){ gone=true; break; } if(r>15.2&&dot(x,v)>0) break;
    float dt=clamp((r-.55)*.135,.045,1.25); float3 m=x+v*dt*.5; float m2=dot(m,m); v+=-1.5*h*m/(m2*m2*sqrt(m2))*dt; float3 n=m+v*dt*.5;
    if(x.y*n.y<0){ float3 q=lerp(x,n,x.y/(x.y-n.y)); float R=length(q.xz);
      if(R>2.55&&R<8.6){ float u=(R-2.55)/6.05; float d=disk(q.xz,R,t); float den=smoothstep(0,.05,u)*pow(1-u,1.5)*saturate(d*2.1-.42); float3 dir=float3(-q.z,0,q.x)/R; float be=.52*sqrt(2.55/R); float dop=pow(1/(1+be*dot(dir,normalize(v))),3.2);
        float3 hot=lerp(float3(1,.70,.38),float3(1,.27,.05),saturate(u*1.8)); hot=lerp(hot,float3(.80,.09,.05),saturate(u*1.6-.75)); c+=tr*hot*den*dop*(.36+2.1*exp(-u*4.4)); tr*=1-saturate(den*.95); } }
    x=n; if(tr<.02) break;
  }
  if(!gone&&tr>.02){ float3 d=normalize(v); float2 s=float2(atan2(d.x,d.z),d.y*1.3); float neb=fbm(s*2.2+3); c+=tr*(float3(.020,.024,.055)+float3(.16,.07,.20)*pow(neb,3)*1.3+stars(s,22,t)*float3(.85,.92,1)*.9+stars(s+4,44,t)*.5*float3(1,.92,.84)); }
  c+=float3(1,.62,.34)*exp(-pow((near0-1.56)*9,2))*.55*tr*(gone?0:1); return mat(1-exp(-c*1.2),i.pos.xy,.034);
}

// a spiral galaxy seen from an angle, turning slowly
float4 galaxy(Q i):SV_Target{
  float2 p=mid(i); float t=wa.x; float3 c=float3(.006,.007,.022)+float3(.07,.03,.13)*pow(fbm(p*1.7+7),2.4); c+=stars(p+2,52,t)*.40*float3(.8,.88,1)+stars(p,27,t)*.75*float3(1,.94,.88);
  float2 q=turn(p-float2(.03,-.01),.42); q.y*=2.15; float r=length(q)*1.06; float a=atan2(q.y,q.x); float sp=t*.030; float lr=log(max(r,.004)); float2 w=turn(q,-sp-lr*2.15);
  float n=fbm(w*7+3),n2=fbm(w*15-5); float arm=pow(.5+.5*cos(2*(a-sp-lr*2.15)),1.7); arm=saturate(arm*(.45+1.15*n)+.10*n); float fall=exp(-r*3.7)*smoothstep(.04,.24,r)*1.9+exp(-r*2.2)*.12*smoothstep(1.0,.4,r);
  float dust=smoothstep(.40,.74,fbm(turn(q,-sp-lr*2.15-.33)*9+1))*pow(.5+.5*cos(2*(a-sp-lr*2.15)-.95),2)*smoothstep(.12,.27,r)*smoothstep(.85,.3,r);
  float3 blue=lerp(float3(.95,.74,.62),float3(.50,.60,.84),saturate(r*2.5)); c+=blue*arm*fall*2.0; c+=float3(.86,.34,.40)*pow(saturate(n2*n*3.1-.42),2)*arm*fall*2.6; c+=stars(turn(q,-sp)+1,70,t)*arm*fall*3.0; c*=1-.80*dust;
  float2 k=turn(p-float2(.03,-.01),.42); k.y*=1.45; float cr=length(k); c+=float3(1,.66,.36)*(exp(-cr*13)*1.9+exp(-cr*5.5)*.34)+float3(1,.90,.74)*exp(-cr*30)*2.4; return mat(1-exp(-c*1.4),i.pos.xy,.036);
}

// ---- made to look like real materials: paper, ink and print, with muted colours and grain, and no glow ----
// sheets of cut paper lying on each other
float cut(float2 q,int k,float t){ return -.60+k*.196+(.082+.012*(k%3))*sin(q.x*(1.7+.33*(k%4))+k*2.3+t*.11)+.030*sin(q.x*(4.1+.5*(k%3))+k*4.7-t*.08)+.0035*(vn(float2(q.x*34,k*5+1))-.5); }
float4 paper(Q i):SV_Target{
  float2 p=mid(i),q=turn(p,.13); float t=wa.x; const float3 cs[8]={float3(.925,.880,.790),float3(.890,.745,.520),float3(.850,.565,.375),float3(.740,.385,.290),float3(.520,.265,.270),float3(.300,.225,.290),float3(.165,.215,.290),float3(.110,.160,.205)};
  float fb=fibre(q); float3 col=cs[0]*(1+.050*fb);
  [loop] for(int k=1;k<8;k++){
    float e=.004; float c=cut(q,k,t),sl=(cut(q+float2(e,0),k,t)-c)/e; float d=(q.y-c)/sqrt(1+sl*sl); float2 lq=q+float2(.012,.024); float cs2=cut(lq,k,t); float sd=(lq.y-cs2)/sqrt(1+sl*sl);
    col*=1-.44*smoothstep(-.036,.024,sd)*(1-edge(d)); col*=1-.20*smoothstep(-.010,.004,d);
    float f2=fibre(q*1.07+k*3.7); float3 b=cs[k]*(1+.075*f2)*(1.03-.11*saturate(d*2.6)); b+=.075*smoothstep(.0026,.0006,abs(d-.0014)); col=lerp(col,b,edge(d));
  }
  return mat(col,i.pos.xy,.030);
}

// ink floated on water and lifted onto paper, the way marbled book covers are made
float4 marble(Q i):SV_Target{
  float2 p=mid(i); float t=wa.x; float2 q=turn(p,-.42)*float2(.80,1.25);
  [unroll] for(int k=0;k<4;k++){ float s=1.25+k*.62; q+=float2(.30*sin(q.y*s*1.7+k*2.1+t*.030),.21*sin(q.x*s*1.5+k*1.3-t*.024))/(1+k*.34); } q+=.050*(float2(vn(q*3.1),vn(q*3.1+7))-.5)+.014*(float2(vn(q*11),vn(q*11+3))-.5);
  float v=q.y*7.2+1.1*sin(q.x*1.3)+20; float id=floor(v),fr=frac(v); float wd=fwidth(v)*.8+.006; const float3 cs[5]={float3(.930,.895,.820),float3(.125,.215,.285),float3(.330,.475,.500),float3(.720,.350,.250),float3(.845,.665,.410)};
  int a=(int)(fmod(id*2+floor(id*.5),5)); int c1=(a+1+(int)(h1(id)*2.99))%5; float e=.52+.26*h1(id+9)+.05*sin(q.x*3+id); float3 col=lerp(cs[a],cs[c1],smoothstep(e-wd,e+wd,fr)); 
  [unroll] for(int m=0;m<3;m++){ float at0=.13+.27*m+.05*sin(q.x*(2.3+m)+id*1.9); float th=.010+.022*h1(id*3+m)*(.6+.4*sin(q.x*4+id+m)); float3 lc=h1(id+m*5+1)>.5?cs[0]:cs[1]; col=lerp(col,lc,.92*smoothstep(th+wd,th-wd*.2,abs(fr-at0))*step(.30,h1(id*7+m))); }
  col*=.95+.10*fbm(q*4+3); col*=1+.055*fibre(p); col=lerp(col,cs[0],.50*worn(p,34,.10)*step(.45,vn(p*4+2))); return mat(col,i.pos.xy,.030);
}

// a screen print: flat inks, a little out of line, on warm card
float4 retro(Q i):SV_Target{
  float2 p=mid(i); float t=wa.x; const float3 cs[6]={float3(.925,.870,.755),float3(.880,.655,.300),float3(.825,.440,.215),float3(.660,.265,.200),float3(.330,.205,.200),float3(.150,.300,.310)};
  float2 px=p+.0016*(float2(vn(p*44),vn(p*44+9))-.5); float3 col=cs[0];
  [loop] for(int g=0;g<2;g++){
    float2 o=g==0?float2(-.30*wa.y,.50):float2(.33*wa.y,-.50); float s0=g==0?1:-1; float open=.035*sin(t*.13+g*2); float big=g==0?.93:.74;
    [loop] for(int k=0;k<5;k++){ float2 off=float2(.0012*(k-2),.0010*((k*2)%3-1)); float R=big+open-(.108+.010*sin(t*.17+k*.9+g))*k; float d=R-length(px+off-o); float a=edge(d); float ink=.955+.09*vn(px*float2(120,120)+k*7)-.10*smoothstep(.66,.90,fbm(px*26+k*3)); float3 c=cs[5-((k+g*2)%5)]; col=lerp(col,c*ink,a); }
    float Rm=big+open-.108*5+.0; float dm=Rm-length(px-o); col=lerp(col,cs[0],edge(dm)); float ds=Rm*.62-length(px-o); col=lerp(col,cs[g==0?2:5]*(.96+.07*vn(px*110)),edge(ds));
  }
  col=lerp(col,cs[0],.72*worn(p,46,.30)*smoothstep(.46,.62,fbm(p*4+2))); col*=1+.040*fibre(p); return mat(col,i.pos.xy,.034);
}

// a moon in front of the sun, like a long photograph through a telescope
float4 eclipse(Q i):SV_Target{
  float2 p=mid(i)-float2(.02,-.03); float t=wa.x; float r=length(p),R=.205; float2 u=p/max(r,.001); float x=(r-R)/R; float3 c=float3(.012,.014,.020);
  float2 a=turn(u,t*.0035); float ray=fbm(a*3.1+float2(0,x*.16)+2)*.6+fbm(a*8.5+float2(x*.22,t*.004)+7)*.4; float pole=.55+.45*pow(abs(dot(u,normalize(float2(.92,.39)))),1.6);
  float cor=.62*exp(-max(x,0)*5.2)+.46*pow(saturate(ray*1.75-.38),1.7)*exp(-max(x,0)*(2.5-1.25*pole))*pole*1.7; cor*=smoothstep(-.012,.022,x); c+=float3(.93,.95,1)*cor; c+=float3(.96,.42,.36)*exp(-abs(x-.012)*85)*.50*smoothstep(.50,.72,vn(a*7+3)); 
  float3 moon=float3(.017,.018,.022)+.020*(fbm(p*15+4)-.35)*smoothstep(R,R*.5,r); c=lerp(c,moon,smoothstep(.004,-.004,r-R)); float b=length(p-R*normalize(float2(.62,-.78))); c+=float3(1,.97,.92)*(exp(-b*b*5200)*1.5+exp(-b*30)*.50*(.8+.2*sin(t*.4)));
  c+=stars(p+5,24,t*.3)*.30*smoothstep(.3,.8,r); c=1-exp(-c*1.5); c*=1-.30*dot(p,p); return mat(c,i.pos.xy,.040);
}

// ---- moving to the music. wc: loudness, bass, middle, treble. wd: colour, and how far the music has carried things along ----
float band(int i){ i=clamp(i,0,31); return wf[i>>2][i&3]; }
float bandAt(float x){ x=saturate(x)*31; int i=(int)x; float f=x-i; f=f*f*(3-2*f); return lerp(band(i),band(i+1),f); }
float3 deep(){ return lerp(float3(.026,.028,.034),wd.rgb*.12,.55); }
float3 tone(float t){ float3 c=wd.rgb; float l=dot(c,float3(.3,.59,.11)); c=max(0,lerp(l,c,1.18)); return lerp(c*.55+.015,lerp(c,1,.50),saturate(t)); }
float4 night(float3 c,float2 px){ return mat(c,px,.018); }
float slab(float2 p,float2 b,float r){ float2 q=abs(p)-b+r; return length(max(q,0))+min(max(q.x,q.y),0)-r; }

float4 vbars(Q i):SV_Target{
  float2 p=mid(i); float3 c=deep()*(1.3-length(p)*.6); float n=48,w=1.24*min(wa.y,2.2)/2.2*1.18/n; float k=p.x/w+n*.5; float id=floor(k); if(id>=0&&id<n){ float u=abs(id+.5-n*.5)/(n*.5); float a=bandAt(u*.92); float h=.010+.30*a*(1-.25*u);
    float2 q=float2((frac(k)-.5)*w,p.y-.02); float d=slab(q,float2(w*.31,h),w*.31); float e=saturate(.5-d*wa.w*.9); c=lerp(c,tone(.15+.85*saturate(1-abs(q.y)/max(h,.01))*a+.12),e); }
  c+=wd.rgb*.10*exp(-abs(p.y-.02)*9)*wc.x; return night(c,i.pos.xy);
}
float4 vdots(Q i):SV_Target{
  float2 p=mid(i); float n=46; float2 g=p*n,id=floor(g)+.5,f=frac(g)-.5; float2 q=id/n; float r=length(q),a=atan2(q.y,q.x); float v=bandAt(r*1.05); float sw=.5+.5*sin(r*26-wd.w*2.2+sin(a*3+wd.w*.25)*.7); float s=.05+v*(.34+.66*sw)*smoothstep(1.05,.1,r); s*=.62+.75*wc.x; float R=min(.46,.07+s*.42);
  float e=smoothstep(R+.05,R-.03,length(f)); return night(deep()*.8+lerp(wd.rgb*.22+.03,tone(s*1.25),saturate(s*1.5))*e,i.pos.xy);
}
float4 vring(Q i):SV_Target{
  float2 p=mid(i); float r=length(p),a=atan2(p.x,-p.y)/3.14159265; float3 c=deep()*(1.35-r*.7); float n=60; float k=abs(a)*n,id=floor(k); float v=bandAt((id+.5)/n*.94); float R=.225+.022*wc.y; float an=(id+.5)/n*3.14159265*(a<0?-1:1); float2 dir=float2(sin(an),-cos(an)); float along=dot(p,dir),side=dot(p,float2(-dir.y,dir.x));
  float len=.006+.118*v; float d=slab(float2(side,along-R-len),float2(.0036,len),.0036); c=lerp(c,tone(.2+.9*(along-R)/.34+v*.3),saturate(.5-d*wa.w*.9)); float ln=abs(r-(R-.022))-.0011; c=lerp(c,tone(.55),saturate(.5-ln*wa.w*.9)*.75); c+=wd.rgb*(exp(-max(r-R+.03,0)*8)*.16*wc.x+smoothstep(R-.02,0,r)*.10*wc.y); return night(c,i.pos.xy);
}
float4 vwave(Q i):SV_Target{
  float2 p=mid(i); float3 c=deep()*(1.2-abs(p.y)*.8); float x=p.x/(wa.y*.5); float env=pow(saturate(1-x*x),1.4);
  [loop] for(int k=0;k<14;k++){ float u=k/13.; float am=(bandAt(.02+u*.55)*.17+.010)*env; float y=am*(sin(x*(4.2+u*5.5)+wd.w*(1.1+u*.5)+u*2.1)+.45*sin(x*(9+u*7)-wd.w*.9+u*5)); float yy=y+(u-.5)*.060*env; float e=.0015; float dy=0; float d=abs(p.y-yy)/(1+4*am*(4+u*5)/(wa.y*.5)*.35); float w=.0011+.0010*wc.x; c+=tone(u*1.05)*(saturate(1-(d-w)*wa.w*.8)*(.24+.55*u*(.4+wc.x))+exp(-d*70)*.030*wc.x); }
  return night(c,i.pos.xy);
}
float4 vridge(Q i):SV_Target{
  float2 p=mid(i); float3 c=deep()*.55; float sc=wd.w*.55; float fr=frac(sc),b0=floor(sc);
  [loop] for(int k=0;k<34;k++){ float z=(k+fr)/34.; float base=-.20+z*.60; float x=p.x/(wa.y*.5)*1.25; float id=k-b0; float env=exp(-x*x*3.1); float h=env*(.030+.21*bandAt(abs(x)*.75+.02)*(.35+.65*(1-abs(z-.62))))*(.35+1.3*vn(float2(x*7.5+id*3.7,id*1.9)))*(.55+.9*vn(float2(x*21+id*7,id*2.3)));
    float y=base-h; float d=p.y-y; float aa=edge(d); float edgeX=smoothstep(1.06,.98,abs(x)); if(abs(x)<1.06){ c=lerp(c,deep()*.55,aa); float l=abs(d)/(1+h*7); c=lerp(c,tone(.25+h*4.2),saturate(1-(l-.0010)*wa.w*.85)*(.25+.75*z)*edgeX*smoothstep(0,.06,z)*smoothstep(1,.95,z)); } }
  return night(c,i.pos.xy);
}
float4 vrecord(Q i):SV_Target{
  float2 p=mid(i)-float2(0,.0); float r=length(p),a=atan2(p.y,p.x)+wd.w*.32; float3 c=deep()*(1.3-r*.7); float R=.375; float e=edge(R-r); float3 v=float3(.030,.031,.036); float gr=.5+.5*sin(r*760); float sh=pow(abs(cos(a-wd.w*.32+.55)),18)+.6*pow(abs(cos(a-wd.w*.32-1.0)),26); v+=(.020+.13*sh)*(.55+.45*gr); float u=saturate((r-.135)/(R-.135)); float b=bandAt(u*.9); v+=tone(.35+b*.5)*b*b*.85*smoothstep(.25,1,.5+.5*sin(r*420+b*3))*step(.140,r)*smoothstep(R,R-.02,r);
  float lab=edge(.128-r); float3 L=wd.rgb*(.72+.10*vn(p*300))+.03; float2 q=turn(p,-wd.w*.32); L=lerp(L,lerp(wd.rgb,1,.82),edge(.0032-abs(q.y+.034))*edge(.062-abs(q.x))+edge(.0022-abs(q.y+.048))*edge(.036-abs(q.x))); L=lerp(L,wd.rgb*.4,edge(.0014-abs(r-.112))); v=lerp(v,L,lab); v=lerp(v,deep(),edge(.0085-r));
  c*=1-.55*exp(-max(length(p-float2(.012,.030))-R,0)*16)*(1-e); c=lerp(c,v,e); c+=wd.rgb*exp(-abs(r-R)*(26-14*wc.y))*.30*wc.y; return night(c,i.pos.xy);
}
float4 vpulse(Q i):SV_Target{
  float2 p=mid(i); float r=length(p),a=atan2(p.y,p.x); float3 c=deep(); 
  [loop] for(int k=0;k<20;k++){ float u=(k+.5)/20.; float v=bandAt(u*.9); float R=.045+u*.62+v*.030; R+=(.004+v*.022)*sin(a*(3+k%4)+wd.w*(.5+.04*k)*((k&1)?1:-1)+k); float d=abs(r-R); float w=.0010+v*.0065; float e=saturate(.5-(d-w)*wa.w*.85); c=lerp(c,tone(.12+v*1.1),e*(.22+.78*saturate(v*1.6))); }
  c+=wd.rgb*exp(-r*11)*.55*wc.y; return night(c,i.pos.xy);
}
float4 vblocks(Q i):SV_Target{
  float2 p=mid(i); float n=40,w=wa.y/n; float k=(p.x+wa.y*.5)/w,id=floor(k); float v=bandAt(abs(id+.5-n*.5)/(n*.5)*.92); float3 c=deep()*(1.1-p.y*.7); float base=.16; bool up=p.y<base; float y=up?base-p.y:(p.y-base)*1.35; float cell=w*.62; float row=floor(y/cell); float rows=1+floor(v*.52/cell); float2 q=float2((frac(k)-.5)*w,(frac(y/cell)-.5)*cell); float d=slab(q,float2(w*.40,cell*.34),cell*.12); float e=saturate(.5-d*wa.w*.9);
  float on=step(row,rows-.5); float3 col=lerp(wd.rgb*.10+.012,tone(row/14.),on); col=lerp(col,1,on*step(rows-1.5,row)*.45); c=lerp(c,col,e*(up?1:.20*exp(-y*4))*(row<16?1:0)*(on>0?1:.55)); return night(c,i.pos.xy);
}

// from one wallpaper to the next. wa.x runs from 0 to 1, wb.w says which way
float4 blend_(Q i):SV_Target{
  float t=wa.x; float3 a=T.SampleLevel(S,i.uv,0).rgb,b=T2.SampleLevel(S,i.uv,0).rgb; float2 p=mid(i);
  if(wb.w<1.5) return float4(lerp(a,b,t),1);
  if(wb.w<2.5){ float R=t*(length(float2(wa.y,1))*.5+.12); float d=R-length(p); a*=1-.45*exp(-max(-d,0)*14)*step(.001,t)*(1-t); return float4(lerp(a,b,smoothstep(-.004,.004,d)),1); }
  if(wb.w<3.5){ float d=t*(wa.y+.6)-(p.x+wa.y*.5+p.y*.28+.14); a*=1-.40*exp(-max(-d,0)*12)*(1-t); return float4(lerp(a,b,smoothstep(-.003,.003,d)),1); }
  float x=i.uv.x+t; if(x<1){ float3 o=T.SampleLevel(S,float2(i.uv.x+t*.35,i.uv.y),0).rgb; return float4(o*(1-.5*t),1); } return float4(T2.SampleLevel(S,float2(x-1,i.uv.y),0).rgb,1);
}

// a video, filling the screen without stretching it
float4 play(Q i):SV_Target{ float v=wb.y/max(wb.z,1),s=wa.y; float2 k=v>s?float2(s/v,1):float2(1,v/s); return float4(T.SampleLevel(S,(i.uv-.5)*k+.5,0).rgb*wb.x,1); }
";
}
