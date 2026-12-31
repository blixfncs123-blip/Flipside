using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using D2DAlpha = Vortice.DCommon.AlphaMode;

namespace Flipside;

/// <summary>
/// Flipside's lock screen. It is a screen saver, because that is the one thing Windows lets programs show in front of its own lock screen safely:
/// Windows starts it on a desktop of its own with nothing else on it, and asks for the password as soon as it ends, however it ends.
/// Flipside never sees the password. This half runs in the normal copy and tells Windows what to do; the other half is the screen itself.
/// </summary>
public static partial class Lock
{
    [DllImport("user32", EntryPoint = "SystemParametersInfoW")] static extern bool Spi(uint what, uint n, IntPtr p, uint tell);
    [DllImport("user32", EntryPoint = "SystemParametersInfoW")] static extern bool Ask(uint what, uint n, out int v, uint tell);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern uint GetShortPathName(string l, char[] s, uint n);
    const string Desk = @"Control Panel\Desktop";
    /// <summary>The installed copy keeps its settings to itself, so Windows would never hear about them.</summary>
    public static bool Can => !Packed.On;
    public static bool On => Can && Config.I.LockOn;

    static string Me { get { var p = Environment.ProcessPath; if (!p.Contains(' ')) return p; var b = new char[600]; uint n = GetShortPathName(p, b, 600); return n > 0 && n < 600 ? new string(b, 0, (int)n) : p; } }
    static string applied;
    /// <summary>Makes Windows' screen saver settings match Flipside's, and puts the old ones back when it's switched off.</summary>
    public static void Apply()
    {
        if (!Can || Film.On) return; var c = Config.I; string want = $"{c.LockOn} {c.LockAfter}"; if (want == applied) return; applied = want;
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Desk); string Get(string n) => k.GetValue(n) as string ?? "";
            if (c.LockOn)
            {
                if (c.LockBefore == null) { c.LockBefore = new[] { Get("SCRNSAVE.EXE"), Get("ScreenSaveActive"), Get("ScreenSaverIsSecure"), Get("ScreenSaveTimeOut") }; Config.Save(); }
                k.SetValue("SCRNSAVE.EXE", Me); Set(true, true, c.LockAfter > 0 ? c.LockAfter * 60 : 599_940);
            }
            else if (c.LockBefore != null && !Ours(Get("SCRNSAVE.EXE"))) { c.LockBefore = null; Config.Save(); } // they've picked another one in Windows since, so that one stays
            else if (c.LockBefore is { Length: 4 } b)
            {
                if (b[0] == "") k.DeleteValue("SCRNSAVE.EXE", false); else k.SetValue("SCRNSAVE.EXE", b[0]);
                Set(b[1] != "0" && b[0] != "", b[2] == "1", int.TryParse(b[3], out var t) && t > 0 ? t : 900);
                foreach (var (n, v) in new[] { ("ScreenSaveActive", b[1]), ("ScreenSaverIsSecure", b[2]), ("ScreenSaveTimeOut", b[3]) }) if (v == "") k.DeleteValue(n, false); else k.SetValue(n, v); // exactly as it was
                c.LockBefore = null; Config.Save();
            }
        }
        catch (Exception e) { Log.Write("lock screen: " + e.Message); applied = null; }
    }
    /// <summary>Whether Windows' screen saver is this copy, or one that has been moved or deleted since.</summary>
    static bool Ours(string now) => now.Equals(Me, StringComparison.OrdinalIgnoreCase) || now.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(now).Equals("Flipside.exe", StringComparison.OrdinalIgnoreCase) && !File.Exists(now);

    // ---------- when Flipside is uninstalled ----------
    [DllImport("ntdll")] static extern int NtQueryInformationProcess(IntPtr p, int what, IntPtr[] to, int size, out int got);
    /// <summary>True if an uninstaller started this. The one that came with 1.2 only ever asks Flipside to quit, and stays behind when Flipside updates itself.</summary>
    public static bool Leaving
    {
        get
        {
            try { var i = new IntPtr[6]; if (NtQueryInformationProcess(-1, 0, i, 6 * IntPtr.Size, out _) != 0) return false; using var p = Process.GetProcessById((int)i[5]); return p.ProcessName.Contains("unins", StringComparison.OrdinalIgnoreCase) || p.ProcessName.StartsWith("_iu", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }
    }
    /// <summary>Gives Windows its own lock screen back: the old screen saver, and the old picture.</summary>
    public static int Leave()
    {
        if (!Can) return 0; var c = Config.I;
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Desk)) if (c.LockBefore == null && k?.GetValue("SCRNSAVE.EXE") is string now && Ours(now)) c.LockBefore = new[] { "", "1", "", "" }; // the settings are gone, so back to how Windows comes
            if (c.LockOn || c.LockBefore != null) { c.LockOn = false; applied = null; Apply(); Config.Save(); }
            if (c.LockPicture || c.LockPictureIs != "") { c.LockPicture = false; if (!Task.Run(Fit).Wait(10_000)) Log.Write("lock screen picture: Windows took too long"); Config.Save(); }
        }
        catch (Exception e) { Log.Write("lock screen, leaving: " + e.Message); return 1; }
        return 0;
    }
    static void Set(bool on, bool password, int seconds) { Spi(0x77, password ? 1u : 0, 0, 3); Spi(0x0F, (uint)seconds, 0, 3); Spi(0x11, on ? 1u : 0, 0, 3); }

    static bool Showing => Ask(0x72, 0, out var on, 0) && on != 0;
    static volatile bool busy;
    /// <summary>What every Lock button does. Whatever goes wrong on the way, the PC ends up locked.</summary>
    public static void Now(IntPtr host)
    {
        if (!On || host == 0) { N.LockWorkStation(); return; } if (busy) return; busy = true; Apply();
        N.PostMessage(host, 0x112, 0xF140, 0);
        new Thread(() =>
        {
            try
            {
                var t = Stopwatch.StartNew(); while (!Showing && t.ElapsedMilliseconds < 3000) Thread.Sleep(50); if (!Showing) Log.Write("the lock screen didn't come up, locking the normal way");
                while (Showing) Thread.Sleep(100); // Windows lets people back in without a password in the first few seconds, so lock it here as well
            }
            finally { N.LockWorkStation(); busy = false; }
        }) { IsBackground = true, Name = "lock" }.Start();
    }

    // ---------- the picture on Windows' own lock screen ----------
    static bool picking; static string Before => Path.Combine(Config.Dir, "lock screen before.img");
    /// <summary>True if Windows shows a new picture there every day. That can't be switched back on from here.</summary>
    public static bool Spotlight { get { try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager"); return k?.GetValue("RotatingLockScreenEnabled") is 1; } catch { return false; } } }
    /// <summary>Puts a still of the wallpaper there when it has changed, or gives back the one from before.</summary>
    public static void Match() => _ = Fit();
    static async Task Fit()
    {
        var c = Config.I; if (Film.On || !Can || picking) return; string w = c.Wallpaper ?? "", want = !c.LockPicture ? "" : w.StartsWith("own:") ? w : w == "" && Wallpaper.File_ is { } f ? "file " + File.GetLastWriteTimeUtc(f).Ticks : c.LockPictureIs; if (want == c.LockPictureIs) return; picking = true;
        try
        {
            string old = c.LockPictureIs, to; if (want == "") { if (!File.Exists(Before)) { c.LockPictureIs = ""; Config.Save(); return; } to = Before; }
            else
            {
                if (old == "" && !File.Exists(Before)) try { using var s = Windows.System.UserProfile.LockScreen.GetImageStream(); if (s != null) { using var o = File.Create(Before); await s.AsStreamForRead().CopyToAsync(o); } } catch (Exception e) { Log.Write("the old lock screen picture couldn't be kept: " + e.Message); }
                to = Path.Combine(Config.Dir, old.Length > 0 && File.Exists(Path.Combine(Config.Dir, "lock screen 1.png")) ? "lock screen 2.png" : "lock screen 1.png"); // Windows doesn't notice a new picture under the same name
                await Task.Run(() => { if (w == "") { File.Copy(Wallpaper.File_, to, true); return; } var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(Live.Still(w[4..], Gpu.Mon.W, Gpu.Mon.H))); using var o = File.Create(to); e.Save(o); });
            }
            await Windows.System.UserProfile.LockScreen.SetImageFileAsync(await Windows.Storage.StorageFile.GetFileFromPathAsync(to)); c.LockPictureIs = want; Config.Save(); Log.Write("lock screen picture: " + (want == "" ? "the old one is back" : want));
            foreach (var n in new[] { "lock screen 1.png", "lock screen 2.png" }) { var p = Path.Combine(Config.Dir, n); if (p != to && File.Exists(p)) File.Delete(p); } if (want == "") File.Delete(Before);
        }
        catch (Exception e) { Log.Write("lock screen picture: " + e.Message); } finally { picking = false; }
    }

    /// <summary>Shows it without locking anything, from Settings.</summary>
    public static void Try() { try { Process.Start(new ProcessStartInfo(Environment.ProcessPath, "/s try") { UseShellExecute = false }); } catch (Exception e) { Log.Write("lock screen: " + e.Message); } }
}

/// <summary>The screen itself. Runs in a process of its own and ends at the first key, click or push of the mouse.</summary>
public static partial class Lock
{
    sealed class Page : IDisposable
    {
        public ID3D11Texture2D T; public ID3D11RenderTargetView R; public ID2D1Bitmap1 B;
        public Page(int w, int h, bool target = false)
        {
            T = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)); R = Gpu.Dev.CreateRenderTargetView(T);
            using var s = T.QueryInterface<IDXGISurface>(); B = Gpu.Dc.CreateBitmapFromDxgiSurface(s, Props(target ? BitmapOptions.Target : BitmapOptions.None));
        }
        public void Dispose() { B.Dispose(); R.Dispose(); T.Dispose(); }
    }
    static BitmapProperties1 Props(BitmapOptions o) => new(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, D2DAlpha.Ignore), 96, 96, o);

    sealed class Face { public IntPtr H; public int W, Hh; public bool Main; public IDXGISwapChain1 Sc; public ID2D1Bitmap1 Out; public Page Wall; public Look Look; }

    static bool leaving, trying; static readonly N.WndProc proc = Proc; static POINT from; static bool moved0; static long born;
    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        switch (m)
        {
            case 0x100 or 0x104 or 0x201 or 0x204 or 0x207 or 0x20A or 0x10: leaving = true; return 0; // a key, a click, the wheel, or being told to close
            case 0x200: N.GetCursorPos(out var p); if (!moved0) { from = p; moved0 = true; } else if (Environment.TickCount64 - born > 700 && Math.Abs(p.X - from.X) + Math.Abs(p.Y - from.Y) > 24) leaving = true; return 0;
            case 0x20: SetCursor(0); return 1;
            case 0x1C: if (trying && w == 0) leaving = true; return 0;
            case 0x112: if (((long)w & 0xFFF0) == 0xF140) return 0; break;
        }
        return N.DefWindowProc(h, m, w, l);
    }
    [DllImport("user32")] static extern IntPtr SetCursor(IntPtr c);

    public static int Run(string[] a)
    {
        trying = a.Length > 1 && a[1] == "try"; if (N.FindWindow("FlipsideLock", null) != 0) return 0;
        try { Show(); return 0; } catch (Exception e) { Log.Write("lock screen: " + e); return 1; } // ending is always safe: Windows' own lock screen comes next
    }
    static void Show()
    {
        born = Environment.TickCount64; App.UiThread = Environment.CurrentManagedThreadId; SynchronizationContext.SetSynchronizationContext(null); Gpu.Wake = N.CreateEvent(0, false, false, null); Gpu.Init(); L.Pick();
        var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = N.GetModuleHandle(null), lpszClassName = "FlipsideLock" }; N.RegisterClassEx(ref wc);
        var faces = new List<Face>();
        foreach (var d in Gpu.Displays)
        {
            var f = new Face { W = d.Mon.W, Hh = d.Mon.H, Main = d.Main }; f.H = N.CreateWindowEx(0x88, "FlipsideLock", "Flipside", 0x80000000, d.Mon.L, d.Mon.T, f.W, f.Hh, 0, 0, N.GetModuleHandle(null), 0);
            f.Sc = Gpu.Factory.CreateSwapChainForHwnd(Gpu.Dev, f.H, new SwapChainDescription1((uint)f.W, (uint)f.Hh, Format.B8G8R8A8_UNorm, false, Usage.RenderTargetOutput, 2, Scaling.Stretch, SwapEffect.FlipDiscard, Vortice.DXGI.AlphaMode.Ignore));
            using (var s = f.Sc.GetBuffer<IDXGISurface>(0)) f.Out = Gpu.Dc.CreateBitmapFromDxgiSurface(s, Props(BitmapOptions.Target | BitmapOptions.CannotDraw)); f.Wall = new Page(f.W, f.Hh); f.Look = new Look(f.W, f.Hh, f.Main); faces.Add(f);
        }
        if (Config.I.LockMore) Media.Start(); var clock = Stopwatch.StartNew(); double last = 0, gone = 0; bool first = true;
        while (true)
        {
            while (N.PeekMessage(out var m, 0, 0, 0, 1)) { N.TranslateMessage(ref m); N.DispatchMessage(ref m); } Ui.Run();
            double t = clock.Elapsed.TotalSeconds, dt = Math.Min(.1, t - last); last = t; if (leaving) gone += dt; if (gone > .34) break;
            foreach (var f in faces) lock (Gpu.Lock)
            {
                Wallpaper.Draw(f.Wall, f.W, f.Hh, (float)t); Gpu.Dc.Target = f.Out; f.Look.Draw(f.Wall.B, (float)t, (float)Math.Min(1, gone / .32), DateTime.Now); Gpu.Dc.Target = null; f.Sc.Present(0, PresentFlags.None);
            }
            if (first) { first = false; foreach (var f in faces) N.SetWindowPos(f.H, N.TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_SHOW); N.SetForegroundWindow(faces.Find(f => f.Main).H); SetCursor(0); }
            bool quick = leaving || t < 1.6 || Wallpaper.Lively; int left = (quick ? 15 : 33) - (int)((clock.Elapsed.TotalSeconds - t) * 1000); if (left > 0) N.MsgWaitForMultipleObjectsEx(0, Array.Empty<IntPtr>(), (uint)left, 0x4FF, 4);
        }
        foreach (var f in faces) N.DestroyWindow(f.H); Environment.Exit(0);
    }

    /// <summary>Draws one picture of it into a file, for testing: Flipside.exe --lock out.png width height [seconds] [how far gone]</summary>
    public static int Picture(string[] a)
    {
        int w = int.Parse(a[2]), h = int.Parse(a[3]); float t = a.Length > 4 ? float.Parse(a[4]) : 3, g = a.Length > 5 ? float.Parse(a[5]) : 0; Gpu.Init(); L.Pick();
        if (a.Length > 6) { Media.Title = a[6]; Media.Artist = a.Length > 7 ? a[7] : ""; Media.Any = Media.Playing = true; }
        var s = Still(w, h, t, g, new DateTime(2026, 12, 28, 9, 41, 0)); var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(s)); using var fs = File.Create(a[1]); e.Save(fs); return 0;
    }

    /// <summary>What it looks like right now, for Settings.</summary>
    public static System.Windows.Media.Imaging.BitmapSource Still(int w, int h, float t, float gone, DateTime now)
    {
        lock (Gpu.Lock)
        {
            var was = Gpu.Dc.Target; try
            {
                using var wall = new Page(w, h); using var o = new Page(w, h, true); using var look = new Look(w, h, true); Wallpaper.Forget(); Wallpaper.Draw(wall, w, h, t); Gpu.Dc.Target = o.B; look.Draw(wall.B, t, gone, now); Gpu.Dc.Target = null;
                var px = Gpu.ReadBack(o.T, w, h); for (int i = 3; i < px.Length; i += 4) px[i] = 255; var s = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, w * 4); s.Freeze(); return s;
            }
            finally { Gpu.Dc.Target = was; was?.Dispose(); Wallpaper.Forget(); }
        }
    }

    /// <summary>The same wallpaper as the desktop: one of Flipside's, a video, or the ordinary picture, which drifts slowly.</summary>
    static class Wallpaper
    {
        static string film; static ID2D1Bitmap1 pic; static bool looked; static long heard;
        public static bool Lively => (Config.I.Wallpaper ?? "") is var w && w.StartsWith("own:v") && Media.Playing;
        /// <summary>Starts again, for a copy that stays open while the wallpaper changes.</summary>
        public static void Forget() { pic?.Dispose(); pic = null; film = null; looked = false; still = true; } static bool still;
        static void Find()
        {
            looked = true; var w = Config.I.Wallpaper ?? ""; if (w.StartsWith("own:")) return;
            if (still) { } else if (w.StartsWith("video:")) film = w[6..]; else if (w.StartsWith("steam:")) try { film = Live.SteamItems().Find(s => s.Project == w[6..])?.Film; } catch { } if (string.IsNullOrEmpty(film) || !File.Exists(film)) film = null;
            var p = File_; if (p != null) try { using var s = File.OpenRead(p); var (px, pw, ph) = Pictures.Read(s, false, 3840); pic = Icons.Upload(px, pw, ph); } catch (Exception e) { Log.Write("lock screen picture: " + e.Message); }
        }
        /// <summary>The picture Windows itself has on the desktop.</summary>
        public static string File_ { get { var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper"); if (File.Exists(p)) return p; using var k = Registry.CurrentUser.OpenSubKey(Desk); p = k?.GetValue("WallPaper") as string; return !string.IsNullOrEmpty(p) && File.Exists(p) ? p : null; } }
        public static void Draw(Page to, int w, int h, float t)
        {
            if (!looked) Find(); var c = Config.I.Wallpaper ?? ""; if (!Config.I.WallpaperMotion) t = 0;
            if (c.StartsWith("own:")) { if (Live.Music.Contains(c[4..]) && Environment.TickCount64 > heard) { heard = Environment.TickCount64 + 250; Beat.Want(); } Live.Scene(to.R, w, h, c, null, 1, t); return; }
            if (film != null && Live.FilmScene(to.R, w, h, film)) return;
            if (pic == null) { Live.Scene(to.R, w, h, "own:graphite", null, 1, t); return; }
            using var s = to.T.QueryInterface<IDXGISurface>(); using var b = Gpu.Dc.CreateBitmapFromDxgiSurface(s, Props(BitmapOptions.Target)); Gpu.Dc.Target = b; Gpu.Dc.BeginDraw(); float z = Math.Max(w / pic.Size.Width, h / pic.Size.Height) * (1.03f + .03f * MathF.Sin(t * .05f)), pw = pic.Size.Width * z, ph = pic.Size.Height * z;
            Gpu.Dc.Transform = Matrix3x2.Identity; Gpu.Dc.DrawBitmap(pic, new Rect((w - pw) / 2, (h - ph) / 2, pw, ph), 1, BitmapInterpolationMode.Linear, null); Gpu.Dc.EndDraw(); Gpu.Dc.Target = null;
        }
    }

    /// <summary>Everything in front of the wallpaper: the big clock, the date, what's playing and the battery.</summary>
    sealed class Look : IDisposable
    {
        readonly int W, H; readonly bool main; readonly float k; readonly Dictionary<string, (ID2D1Geometry g, float w, float top, float bottom)> made = new(); readonly Dictionary<(float, int, int), IDWriteTextFormat> formats = new(); Vortice.Direct2D1.Effects.GaussianBlur blur; float songIn;
        public Look(int w, int h, bool m) { W = w; H = h; main = m; k = Math.Min(w / 1920f, h / 1080f); if (h > w) k = w / 1080f; }
        public void Dispose() { foreach (var m in made.Values) m.g.Dispose(); foreach (var f in formats.Values) f.Dispose(); blur?.Dispose(); }
        static Color4 White(float a) => new(1, 1, 1, a); static Color4 Black(float a) => new(0, 0, 0, a);
        static Color4 Ink(float a) { int c = Config.I.LockColour; return c < 0 ? White(a) : new Color4(((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f, a); }
        static float Ease(float t) { t = Math.Clamp(t, 0, 1); return 1 - MathF.Pow(1 - t, 3); }

        public void Draw(ID2D1Bitmap1 wall, float t, float gone, DateTime now)
        {
            var dc = Gpu.Dc; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; dc.DrawBitmap(wall, new Rect(0, 0, W, H), 1, BitmapInterpolationMode.Linear, null); if (!main) { Fade(t); dc.EndDraw(); return; }
            Shade(); float come = Ease((t - .25f) / .8f), leave = gone * gone * (3 - 2 * gone), all = come * (1 - leave); string spot = Config.I.LockSpot;
            if (all > .002f)
            {
                dc.Transform = Matrix3x2.CreateTranslation(0, (1 - come) * 26 * k - leave * H * .16f); using var none = (ID2D1Layer)null; dc.PushLayer(new LayerParameters1 { ContentBounds = new Vortice.RawRectF(-W, -H, W * 2, H * 2), MaskTransform = Matrix3x2.Identity, Opacity = all }, null);
                var shape = Shape(now.ToString(Config.I.Clock24 ? "HH:mm" : "h:mm")); float cw = shape.w, ch = shape.bottom - shape.top, x, y, dx, dw = W * .8f; int al = 1;
                if (spot == "Corner") { x = 84 * k; y = H - 96 * k - ch; dx = x + 4 * k; al = 0; } else { x = (W - cw) / 2; y = spot == "Middle" ? H * .5f - ch * .5f + 22 * k : H * .165f; dx = (W - dw) / 2; }
                Say(now.ToString(L.Culture.TwoLetterISOLanguageName == "en" ? "dddd d MMMM" : "dddd", L.Culture) + (L.Culture.TwoLetterISOLanguageName == "en" ? "" : "  " + L.Date(now)), dx, y - 66 * k, dw, 44 * k, 27 * k, 600, al);
                Clock_(shape.g, x, y - shape.top, new Rect(x - 20 * k, y - 20 * k, cw + 40 * k, ch + 40 * k), wall); if (Config.I.LockMore) { Song(wall, spot); Power_(); }
                float hint = Math.Clamp((t - 2.2f) / 1.2f, 0, 1) * .62f; if (hint > 0) Say(trying ? "Press any key to go back" : "Press any key to sign in", 0, H - 58 * k, W, 30 * k, 14.5f * k, 500, 1, hint);
                dc.PopLayer(); dc.Transform = Matrix3x2.Identity;
            }
            Fade(t); dc.EndDraw();
        }
        /// <summary>A little darker behind the words, so they can be read on any wallpaper.</summary>
        void Shade()
        {
            bool low = Config.I.LockSpot == "Corner"; using var st = Gpu.Dc.CreateGradientStopCollection(new[] { new Vortice.Direct2D1.GradientStop(0, Black(low ? .06f : .30f)), new Vortice.Direct2D1.GradientStop(.5f, Black(.05f)), new Vortice.Direct2D1.GradientStop(1, Black(low ? .42f : .26f)) });
            using var b = Gpu.Dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(0, 0), new Vector2(0, H)), st); Gpu.Dc.FillRectangle(new Rect(0, 0, W, H), b);
        }
        void Fade(float t) { float a = 1 - Ease(t / .55f); if (a <= .002f) return; using var b = Gpu.Dc.CreateSolidColorBrush(Black(a)); Gpu.Dc.FillRectangle(new Rect(0, 0, W, H), b); }

        // ---------- glass ----------

        /// <summary>Fills a shape with what's behind it, blurred and slightly enlarged, and gives it a bright edge.</summary>
        void Glass(ID2D1Geometry g, Matrix3x2 at, Rect r, ID2D1Bitmap1 wall, float soft, Color4 tint, float rim)
        {
            var dc = Gpu.Dc; var world = dc.Transform; blur ??= new Vortice.Direct2D1.Effects.GaussianBlur(dc) { BorderMode = BorderMode.Hard }; blur.StandardDeviation = soft; blur.SetInput(0, wall, true);
            dc.PushLayer(new LayerParameters1 { ContentBounds = new Vortice.RawRectF(r.Left, r.Top, r.Right, r.Bottom), GeometricMask = g, MaskAntialiasMode = AntialiasMode.PerPrimitive, MaskTransform = at, Opacity = 1 }, null);
            var mid = new Vector2(r.Left + r.Width / 2, r.Top + r.Height / 2); dc.Transform = Matrix3x2.CreateScale(1.10f, mid) * world; using (var o = blur.Output) dc.DrawImage(o); dc.Transform = world;
            using (var b = dc.CreateSolidColorBrush(tint)) dc.FillRectangle(r, b); dc.Transform = at * world;
            using (var b = dc.CreateSolidColorBrush(White(.16f))) dc.DrawGeometry(g, b, rim * 6); using (var b = dc.CreateSolidColorBrush(White(.13f))) dc.DrawGeometry(g, b, rim * 3); dc.Transform = world; dc.PopLayer();
            using var stops = dc.CreateGradientStopCollection(new[] { new Vortice.Direct2D1.GradientStop(0, White(.95f)), new Vortice.Direct2D1.GradientStop(.45f, White(.28f)), new Vortice.Direct2D1.GradientStop(1, White(.7f)) }); Matrix3x2.Invert(at, out var back);
            using var edge = dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(Vector2.Transform(new(r.Left, r.Top), back), Vector2.Transform(new(r.Left + r.Width * .25f, r.Bottom), back)), stops); dc.Transform = at * world; dc.DrawGeometry(g, edge, rim); dc.Transform = world;
        }
        void Shadow(ID2D1Geometry g, Matrix3x2 at, float a) { var dc = Gpu.Dc; var world = dc.Transform; for (int i = 4; i > 0; i--) { dc.Transform = at * Matrix3x2.CreateTranslation(0, 2 * k) * world; using var b = dc.CreateSolidColorBrush(Black(a / 4)); dc.DrawGeometry(g, b, i * 5 * k); } dc.Transform = world; }

        void Clock_(ID2D1Geometry g, float x, float y, Rect r, ID2D1Bitmap1 wall)
        {
            var dc = Gpu.Dc; var at = Matrix3x2.CreateTranslation(x, y); var world = dc.Transform; Shadow(g, at, .13f);
            if (Config.I.LockClock == "Glass") { Glass(g, at, r, wall, 17 * k, Ink(Config.I.LockColour < 0 ? .34f : .46f), 1.8f * k); return; }
            dc.Transform = at * world; using var b = dc.CreateSolidColorBrush(Ink(.96f)); if (Config.I.LockClock == "Outline") dc.DrawGeometry(g, b, 3.4f * k); else dc.FillGeometry(g, b); dc.Transform = world;
        }

        /// <summary>The time as a shape, so it can be filled with glass. Placed so its left edge is at 0; top and bottom say where the ink is.</summary>
        (ID2D1Geometry g, float w, float top, float bottom) Shape(string s)
        {
            if (made.TryGetValue(s, out var v)) return v; foreach (var o in made.Values) o.g.Dispose(); made.Clear();
            using var all = Gpu.DW.GetSystemFontCollection(false); var name = Styles.Fonts.FirstOrDefault(f => f.name == Config.I.LockFont).font ?? Win.Text; if (!all.FindFamilyName(name, out uint i)) all.FindFamilyName("Segoe UI", out i);
            using var fam = all.GetFontFamily(i); using var font = fam.GetFirstMatchingFont(name == Win.Text ? FontWeight.SemiBold : FontWeight.Bold, FontStretch.Normal, Vortice.DirectWrite.FontStyle.Normal); using var face = font.CreateFontFace();
            float em = 268 * k; var id = face.GetGlyphIndices(s.Select(c => (uint)c).ToArray()); var mt = face.GetDesignGlyphMetrics(id, false); float u = em / face.Metrics.DesignUnitsPerEm; var adv = mt.Select(m => m.AdvanceWidth * u * .985f).ToArray();
            var p = Gpu.D2F.CreatePathGeometry(); using (var sink = p.Open()) { sink.SetFillMode(Vortice.Direct2D1.FillMode.Winding); face.GetGlyphRunOutline(em, id, adv, null, false, false, sink); sink.Close(); }
            var b = p.GetBounds(null); var t = Gpu.D2F.CreateTransformedGeometry(p, Matrix3x2.CreateTranslation(-b.Left, 0)); p.Dispose(); return made[s] = (t, b.Right - b.Left, b.Top, b.Bottom);
        }

        // ---------- the small things ----------

        void Say(string s, float x, float y, float w, float h, float size, int weight, int align, float a = .96f)
        {
            s = L.Turned(L.T(s)); if (!formats.TryGetValue((size, weight, align), out var f)) { f = Gpu.DW.CreateTextFormat(Win.Text, (FontWeight)weight, Vortice.DirectWrite.FontStyle.Normal, size); f.TextAlignment = align == 0 ? TextAlignment.Leading : align == 1 ? TextAlignment.Center : TextAlignment.Trailing; f.ParagraphAlignment = ParagraphAlignment.Center; f.WordWrapping = WordWrapping.NoWrap; using var sign = Gpu.DW.CreateEllipsisTrimmingSign(f); f.SetTrimming(new Trimming { Granularity = TrimmingGranularity.Character }, sign); formats[(size, weight, align)] = f; }
            using (var b = Gpu.Dc.CreateSolidColorBrush(Black(.30f * a))) foreach (var (ox, oy) in new[] { (0f, 1.5f), (0f, .5f), (1f, 1f), (-1f, 1f) }) Gpu.Dc.DrawText(s, f, new Rect(x + ox * k, y + oy * k, w, h), b); using var ink = Gpu.Dc.CreateSolidColorBrush(White(a)); Gpu.Dc.DrawText(s, f, new Rect(x, y, w, h), ink);
        }
        void Song(ID2D1Bitmap1 wall, string spot)
        {
            songIn += ((Media.Any ? 1 : 0) - songIn) * .12f; if (!Media.Any || string.IsNullOrEmpty(Media.Title)) return; float w = 390 * k, h = 88 * k, x = spot == "Corner" ? W - w - 84 * k : (W - w) / 2, y = H - (spot == "Corner" ? 96 : 178) * k - (spot == "Corner" ? h : 0), pad = 13 * k, side = h - pad * 2;
            using var g = Gpu.D2F.CreateRoundedRectangleGeometry(new RoundedRectangle(new System.Drawing.RectangleF(x, y, w, h), 24 * k, 24 * k)); Shadow(g, Matrix3x2.Identity, .10f); Glass(g, Matrix3x2.Identity, new Rect(x, y, w, h), wall, 22 * k, new Color4(.08f, .085f, .10f, .34f), 1.2f * k);
            float tx = x + pad; var art = Media.Art; if (art != null) { using var m = Gpu.D2F.CreateRoundedRectangleGeometry(new RoundedRectangle(new System.Drawing.RectangleF(x + pad, y + pad, side, side), 13 * k, 13 * k)); Gpu.Dc.PushLayer(new LayerParameters1 { ContentBounds = new Vortice.RawRectF(x, y, x + w, y + h), GeometricMask = m, MaskAntialiasMode = AntialiasMode.PerPrimitive, MaskTransform = Matrix3x2.Identity, Opacity = 1 }, null); Gpu.Dc.DrawBitmap(art, new Rect(x + pad, y + pad, side, side), 1, BitmapInterpolationMode.Linear, null); Gpu.Dc.PopLayer(); tx += side + 14 * k; } else tx += 9 * k;
            float tw = x + w - tx - 18 * k; bool two = !string.IsNullOrEmpty(Media.Artist); Say(Media.Title, tx, y + (two ? 17 : 29) * k, tw, 30 * k, 17 * k, 600, 0); if (two) Say(Media.Artist, tx, y + 43 * k, tw, 26 * k, 14.5f * k, 400, 0, .74f);
        }
        [StructLayout(LayoutKind.Sequential)] struct POWER { public byte ac, flag, percent, saver; public int left, full; } [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out POWER p);
        void Power_()
        {
            if (!GetSystemPowerStatus(out var p) || p.percent > 100 || (p.flag & 128) != 0) return; float w = 27 * k, h = 13 * k, x = W - 44 * k - w, y = 34 * k; Say(p.percent + "%", x - 90 * k, y - 8 * k, 82 * k, 29 * k, 15 * k, 600, 2);
            using var ink = Gpu.Dc.CreateSolidColorBrush(White(.9f)); using var full = Gpu.Dc.CreateSolidColorBrush(p.ac == 1 ? new Color4(.30f, .85f, .39f, 1) : p.percent <= 20 ? new Color4(1, .27f, .23f, 1) : White(.95f));
            Gpu.Dc.DrawRoundedRectangle(new RoundedRectangle(new System.Drawing.RectangleF(x, y, w, h), 4 * k, 4 * k), ink, 1.3f * k); Gpu.Dc.FillRoundedRectangle(new RoundedRectangle(new System.Drawing.RectangleF(x + 2 * k, y + 2 * k, (w - 4 * k) * p.percent / 100f, h - 4 * k), 2.4f * k, 2.4f * k), full); Gpu.Dc.FillRoundedRectangle(new RoundedRectangle(new System.Drawing.RectangleF(x + w + 1.5f * k, y + 4 * k, 2 * k, h - 8 * k), k, k), ink);
        }
    }
}
