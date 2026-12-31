using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using D2DAlpha = Vortice.DCommon.AlphaMode;

namespace Flipside;

/// <summary>The time everything animates by. While filming it advances exactly one frame at a time.</summary>
public static class Clock { public static long Film = -1; public static long Now => Film >= 0 ? Film : Environment.TickCount64; }

/// <summary>
/// Films the trailer: draws Flipside's real panels on a made-up portrait desktop, frame by frame, into a video file.
/// Nothing appears on screen and nothing of yours (files, windows, wallpaper) is in the picture.
/// Use: Flipside.exe --film out.mp4 [folder with demo window pictures] [first beat] [last beat] [frames per beat] [teaser or cinema]
/// </summary>
public static partial class Film
{
    public static bool On; public static int SW = 2160, SH = 3840; public const int OW = 1080, OH = 1920; public static int Top;
    static int Beats = 54, Last = 47, BF = 24; public static bool Teaser; // 150 beats a minute at 60 frames a second
    static int f; static float Beat => f / (float)BF; static float light;
    static readonly List<(int frame, Action a)> todo = new();
    static readonly List<(float b, float x, float y, float z, bool cut)> cam = new();
    static readonly List<(float b, float x, float y)> cur = new();
    static readonly List<(float a, float b, string s, float y, float size)> titles = new();
    static readonly List<float> cuts = new(), clicks = new();

    static void At(float b, Action a) => todo.Add(((int)MathF.Round(b * BF), a));
    static float Ease(float t) { t = Math.Clamp(t, 0, 1); return t < .5f ? 4 * t * t * t : 1 - MathF.Pow(-2 * t + 2, 3) / 2; }
    static float Out(float t) { t = Math.Clamp(t, 0, 1); return 1 - MathF.Pow(1 - t, 4); }
    static float Ramp(float a, float b) => Math.Clamp((Beat - a) / (b - a), 0, 1);

    static void Dirty() { foreach (var s in Surface.All) s.Dirty = true; }
    static void Look(string style, int colour = 0x2F7CF6) { Config.I.IconStyle = style; Config.I.IconColour = colour; Dirty(); }
    static void Mode(bool l) { Theme.Light = l; Config.I.Appearance = l ? "Light" : "Dark"; Dirty(); }
    static AppItem Item(string n) => Apps.Items.Find(i => i.Name == n);

    /// <summary>What the clocks show while filming.</summary>
    public static DateTime Time => Teaser ? new DateTime(2026, 12, 27, 10, 9, 0) : new DateTime(2026, 12, 24, 10, 24, 0);
    static void TeaserScript()
    {
        void Cam(float b, float x, float y, float z, bool cut = false) { cam.Add((b, x, y, z, cut)); if (cut && b > 0) cuts.Add(b); }
        void Say(float a, float b, string s, float y, float size = 142) => titles.Add((a, b, s, y, size));
        cur.Add((0, 5000, 5000)); cur.Add((99, 5000, 5000)); var isl = App.Island;
        Cam(0, 540, 960, 1.0f, true); Cam(4, 540, 900, 1.12f); Say(.3f, 3.9f, "something\nnew.", 760, 178);
        // the Island: a song, the volume, a timer
        Cam(4, 540, 352, 2.15f, true); Cam(7, 540, 356, 2.3f); Say(4.4f, 6.9f, "meet the\nIsland.", 1240, 168); At(4.2f, () => { Media.Title = "Side Two"; Media.Any = Media.Playing = true; });
        Cam(7, 540, 330, 2.7f, true); Cam(10, 540, 330, 2.85f); Say(7.2f, 9.9f, "volume.", 1240, 168); for (int i = 0; i < 24; i++) { float v = .30f + .45f * Ease(i / 23f); At(7 + i * .09f, () => { Sound.Level = v; isl.ShowVolume(); }); }
        Cam(10, 540, 372, 2.15f, true); Cam(16, 540, 372, 2.35f); Say(10.2f, 12.9f, "timers.", 1300, 168); Say(13, 15.9f, "ding.", 1300, 168);
        At(10, () => Countdown.Start(TimeSpan.FromMinutes(5))); At(11.6f, () => isl.Look(1500)); At(13, () => Config.I.TimerEnd = 1); At(16, () => { Countdown.Stop(); Config.I.Island = false; });
        At(4, () => App.Bar.HideNow()); At(22, () => App.Bar.Show()); // half a menu bar at the edge of a close-up looks untidy
        // widgets, one on each beat
        Cam(16, 540, 600, 2.15f, true); Cam(22, 540, 600, 2.4f); Say(16.2f, 21.9f, "glass\nwidgets.", 1530, 150);
        At(16, () => App.Widgets[0].Show()); At(17, () => App.Widgets[1].Show()); At(18, () => App.Widgets[2].Show()); At(20, () => Mode(true)); At(21, () => Mode(false)); At(22, () => { foreach (var w in App.Widgets) w.Hide(); });
        // the rest in words
        Cam(22, 540, 1160, 1.10f, true); Cam(24, 540, 1160, 1.15f); Say(22, 23.95f, "every\nmonitor.", 760, 168); Cam(24, 540, 960, 1.1f, true); Cam(26, 540, 960, 1.16f); Say(24, 25.95f, "your\nown AI.", 760, 168);
        Cam(26, 540, 960, 1.35f, true); Cam(36, 540, 960, 1.0f);
    }

    static void Script()
    {
        var (dock, bar, ctl, find, menu, prev) = (App.Dock, App.Bar, App.Control, App.Search, App.Popup, App.Preview);
        float o = 0; void At(float b, Action a) => Film.At(b + o, a);
        void Cam(float b, float x, float y, float z, bool cut = false) { cam.Add((b + o, x, y, z, cut)); if (cut) cuts.Add(b + o); }
        void Cur(params (float b, float x, float y)[] k) { foreach (var p in k) cur.Add((p.b + o, p.x, p.y)); }
        void Say(float a, float b, string s, float y, float size = 142) => titles.Add((a + o, b + o, s, y, size));
        float dy = 1425; // height of the dock's icons on the demo desktop

        // the ordinary desktop, then the whole screen turns over
        Say(.3f, 4, "this is\nWindows.", 640, 168); Cur((0, 820, 900), (1.6f, 700, 1180), (3.4f, 470, 1432), (4, 470, 1440)); clicks.Add(3.6f);
        Cam(0, 540, 960, 1.0f, true); Cam(6, 540, 960, 1.0f);
        Say(6, 9.4f, "so is this.", 700, 178);
        // dock
        Cam(7.4f, 540, 960, 1.0f); Cam(9.2f, 540, 1290, 1.62f); Cam(12, 575, 1300, 1.72f); Cur((6, 540, 1250), (7.6f, 300, dy), (11.7f, 790, dy));
        Say(9.6f, 12, "hover it.", 760);
        // search
        Cam(12, 540, 640, 1.45f, true); Cam(16.9f, 540, 665, 1.56f); Cur((12, 905, 1010), (16.9f, 905, 1010)); Say(12.2f, 16.8f, "find it.", 1290);
        At(12, () => find.Toggle()); string word = "discord"; for (int i = 1; i <= word.Length; i++) { var w = word[..i]; At(13 + i * .28f, () => find.Demo(w)); }
        At(16, () => find.Hide());
        // light and dark
        Cam(17, 640, 860, 1.12f, true); Cam(22, 640, 860, 1.20f); Cur((17, 640, 760), (18.2f, 797, 468), (22, 797, 468)); Say(17.2f, 21.9f, "flip it.", 1240);
        At(17, () => ctl.Open("main", "cc", SW - 320)); foreach (var b in new[] { 19f, 20, 21 }) { clicks.Add(b); bool l = b != 20; At(b, () => Mode(l)); }
        // control centre
        At(22, () => Mode(false)); Cam(22, 910, 600, 2.05f, true); Cam(24.4f, 905, 640, 2.2f); Cam(26.8f, 905, 690, 2.3f); Cam(28, 905, 690, 2.3f); Say(22.2f, 27.8f, "all in reach.", 1560, 132);
        Cur((22, 850, 560), (23, 895, 640), (24.6f, 1000, 640), (25, 868, 720), (26.6f, 950, 720), (28, 950, 735)); At(27.2f, () => ctl.Hide());
        // previews
        Cam(28, 540, 1210, 1.32f, true); Cam(33, 540, 1190, 1.42f); Cur((28, 200, 1330), (29.6f, 300, 1300), (30.4f, 300, 1290), (31.2f, 540, 1290), (32, 790, 1290), (33, 790, 1300)); Say(28.2f, 32.9f, "peek inside.", 560, 138);
        At(28, () => prev.OpenDemo(Item("Spotify") ?? Apps.Files, OW, ("Mixer", Demo("mix")), ("Holiday.jpg", Demo("photo")), ("Notes", Demo("notes")))); At(32.3f, () => prev.Hide());
        // a window opens out of the dock, pours back into it, returns and closes
        Cam(33, 540, 930, 1.10f, true); Cam(39, 540, 930, 1.16f); Say(33.1f, 34.9f, "open it.", 1655); Say(35, 36.9f, "tuck it away.", 1655, 132); Say(37, 38.9f, "bring it back.", 1655, 132);
        Cur((33, 700, 1000), (34.7f, 918, 324), (35.3f, 918, 324), (36.7f, 176, 1425), (37.2f, 176, 1425), (38.2f, 888, 324), (39, 890, 330)); foreach (var b in new[] { 35f, 37, 38.35f }) clicks.Add(b);
        o = 6; // everything below happens six beats later than written
        // quick montage, one change per beat
        Cam(33, 292, 540, 1.72f, true); Say(33, 35, "every menu.", 1330, 138); Cur((33, 30, 268), (33.8f, 120, 380), (35, 130, 440)); At(33, () => bar.Poke(24, 15, 1)); At(34.6f, () => menu.Hide());
        Cam(35, 540, 690, 1.42f, true); Cam(37, 540, 690, 1.5f); Say(35, 37, "every app.", 1420, 138); Cur((35, 960, 1000), (37, 960, 1010)); At(35, () => find.Toggle("Apps")); At(36.6f, () => find.Hide());
        Cam(37, 540, 1380, 1.66f, true); Cam(41, 540, 1390, 1.8f); Say(37, 41, "your colours.", 700, 138); Cur((37, 900, 1300), (41, 900, 1300));
        At(37, () => Look("Default")); At(37.5f, () => Look("Dark")); At(38, () => Look("Tinted", 0x2F7CF6)); At(38.5f, () => Look("Tinted", 0xE8459A)); At(39, () => Look("Tinted", 0x2FBF71)); At(39.5f, () => Look("Tinted", 0xF5A524)); At(40, () => { Look("Default"); Mode(true); }); At(40.5f, () => { Look("Transparent"); Mode(false); });
        // name
        Cam(41, 540, 960, 1.35f, true); Cam(48, 540, 960, 1.0f);
        foreach (var a in new[] { 0f, 4 }) cuts.Remove(a);
    }

    // ---------- machinery ----------

    static string demo; static readonly Dictionary<string, ID3D11ShaderResourceView> demos = new();
    static ID3D11ShaderResourceView Demo(string n) => demos.TryGetValue(n, out var s) ? s : null;
    static unsafe void LoadDemo(string n)
    {
        var p = Path.Combine(demo ?? "", n + ".png"); if (!File.Exists(p)) { Log.Write("no demo picture " + p); return; }
        using var st = File.OpenRead(p); System.Windows.Media.Imaging.BitmapSource b = System.Windows.Media.Imaging.BitmapDecoder.Create(st, 0, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
        b = new System.Windows.Media.Imaging.FormatConvertedBitmap(b, System.Windows.Media.PixelFormats.Bgra32, null, 0); int w = b.PixelWidth, h = b.PixelHeight; var px = new byte[w * h * 4]; b.CopyPixels(px, w * 4, 0);
        var t = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.GenerateMips));
        fixed (byte* q = px) Gpu.Ctx.UpdateSubresource(t, 0, null, (IntPtr)q, (uint)(w * 4), 0); var v = Gpu.Dev.CreateShaderResourceView(t); Gpu.Ctx.GenerateMips(v); demos[n] = v;
    }

    static readonly Dictionary<object, (ID3D11Texture2D t, ID2D1Bitmap1 b, int w, int h)> copies = new();
    static ID2D1Bitmap1 Copy(object key, ID3D11Texture2D src, int w, int h)
    {
        if (!copies.TryGetValue(key, out var c) || c.w != w || c.h != h)
        {
            c.b?.Dispose(); c.t?.Dispose(); c.t = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget));
            using var s = c.t.QueryInterface<IDXGISurface>(); c.b = Gpu.Dc.CreateBitmapFromDxgiSurface(s, Props(BitmapOptions.None)); c.w = w; c.h = h; copies[key] = c;
        }
        Gpu.Ctx.CopySubresourceRegion(c.t, 0, 0, 0, 0, src, 0); return c.b;
    }
    static BitmapProperties1 Props(BitmapOptions o) => new(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, D2DAlpha.Premultiplied), 96, 96, o);
    static (ID3D11Texture2D t, ID2D1Bitmap1 b) Target()
    {
        var t = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, OW, OH, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget));
        using var s = t.QueryInterface<IDXGISurface>(); return (t, Gpu.Dc.CreateBitmapFromDxgiSurface(s, Props(BitmapOptions.Target)));
    }

    public static int Run(string[] a)
    {
        try { return Shoot(a); } catch (Exception e) { Log.Write("film: " + e); return 1; }
    }
    static int Shoot(string[] a)
    {
        On = true; App.Hold = true; App.UiThread = Environment.CurrentManagedThreadId; demo = a.Length > 2 ? a[2] : null; if (a.Length > 5) BF = int.Parse(a[5]); if (a.Length > 6 && a[6] == "teaser") { Teaser = true; Beats = 36; Last = 26; } if (a.Length > 6 && a[6] == "cinema") { Teaser = Cine = true; Beats = 54; Last = 99; } float from = a.Length > 3 ? float.Parse(a[3]) : 0, to = a.Length > 4 ? float.Parse(a[4]) : Beats;
        var c = Config.I = new Config { DockSize = 62, DockHide = "Never", Previews = false, SearchFiles = false, SearchClipboard = false, TrayIcons = false, IconStyle = "Transparent", Island = Teaser };
        Clock.Film = 1000; Gpu.Init(); Gpu.Main.Scale = 2; Theme.Light = false; Top = 235;
        App.Popup = new Popup(); App.Preview = new Preview(); App.Control = new ControlCenter(); App.Dock = new Dock(Gpu.Main); App.Bar = new MenuBar(Gpu.Main); App.Search = new Search(); App.Chat = new Chat(); App.Island = new Island(); App.Island.Y = Top * 2;
        if (Teaser) { c.WidgetSpots["clock"] = new[] { 372f, 418 }; c.WidgetSpots["stats"] = new[] { 548f, 418 }; c.WidgetSpots["calendar"] = new[] { 372f, 594 }; foreach (var k in Widget.Kinds.Take(3)) App.Widgets.Add(new Widget(k.id)); }
        App.Bar.Y = Top * 2; App.Dock.Y = (1480 - 300) * 2;

        // demo content: a short list of well-known apps, a made-up song, everything switched on
        Apps.LoadKnown(); string[] show = { "Discord", "Spotify", "Google Chrome", "Steam", "Claude", "Visual Studio Code", "OBS Studio", "Roblox Studio", "Obsidian", "Calculator", "Calendar", "Camera", "Clock", "Notepad", "Paint", "Photos", "Settings", "Snipping Tool", "Weather", "Epic Games Launcher", "Microsoft Edge", "Microsoft Store", "Media Player", "Sound Recorder" };
        foreach (var p in Apps.Known.ToArray()) if (!show.Contains(p.Value) || Apps.Known.Any(o => o.Value == p.Value && string.CompareOrdinal(o.Key, p.Key) < 0)) Apps.Known.TryRemove(p.Key, out _);
        foreach (var i in new[] { Apps.Files, Apps.Launcher, Apps.Trash, Apps.Downloads }) i.Appear.Snap(1); Apps.Items.Add(Apps.Files); Apps.Items.Add(Apps.Launcher);
        foreach (var n in show.Take(7)) { var k = Apps.Known.FirstOrDefault(p => p.Value == n).Key; if (k == null) { Log.Write("film: no " + n); continue; } var it = new AppItem { Key = k, Aumid = k, Name = n, Pinned = true }; it.Appear.Snap(1); if (n is "Discord" or "Spotify" or "Claude") it.Wins.Add(1); Apps.Items.Add(it); }
        Apps.ActiveName = "Flipside"; Apps.TrashFull = true; if (!Teaser) { Media.Any = Media.Playing = true; Media.Title = "Side Two"; } Media.Artist = "Demo track"; Radios.HasBt = Radios.BtOn = Radios.NetOn = Radios.NetWifi = true; Radios.NetKind = "Wi-Fi"; Radios.Net = "Home"; Sound.Level = .35f; Brightness.Level = .45f;
        foreach (var n in new[] { "mix", "photo", "notes", "window" }) LoadDemo(n);

        // get every icon ready first, in every style used
        var styles = new[] { ("Transparent", 0x2F7CF6), ("Default", 0x2F7CF6), ("Dark", 0x2F7CF6), ("Tinted", 0x2F7CF6), ("Tinted", 0xE8459A), ("Tinted", 0x2FBF71), ("Tinted", 0xF5A524) }; var wait = Stopwatch.StartNew(); bool all = false;
        while (!all && wait.ElapsedMilliseconds < 15000)
        {
            all = true; Ui.Run(); lock (Gpu.Lock) foreach (var (s, col) in styles) { c.IconStyle = s; c.IconColour = col; foreach (var i in Apps.Items) if (i.Kind == Kind.App && Icons.Get(i.IconKey) == null) all = false; if (s == "Transparent") foreach (var p in Apps.Known) if (Icons.Get(Apps.Resolve(p.Key, p.Value).icon) == null) all = false; }
            Thread.Sleep(20);
        }
        Log.Write($"film: icons ready {all} after {wait.ElapsedMilliseconds} ms, apps {Apps.Known.Count}"); Look("Transparent");

        if (Cine) CinemaScript(); else if (Teaser) TeaserScript(); else Script(); var ps = Gpu.Dev.CreatePixelShader(Gpu.Shader("wall", "ps_5_0", Wall)); using var rtv = Gpu.Dev.CreateRenderTargetView(Gpu.Desk, new RenderTargetViewDescription(RenderTargetViewDimension.Texture2D, Format.B8G8R8A8_UNorm, 0));
        var back = Target(); backB = back.b; using var backRtv = Gpu.Dev.CreateRenderTargetView(back.t); var scene = Target(); var old = Target(); var final = Target(); App.Dock.Show(); App.Bar.Show();
        var ff = Process.Start(new ProcessStartInfo("ffmpeg", $"-v error -y -f rawvideo -pix_fmt bgra -s {OW}x{OH} -r 60 -i - -vf scale=out_color_matrix=bt709:out_range=tv,format=yuv420p -c:v libx264 -preset fast -crf 14 -colorspace bt709 -color_primaries bt709 -color_trc bt709 \"{a[1]}\"") { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true });
        var pipe = ff.StandardInput.BaseStream; Task write = Task.CompletedTask; var order = App.Widgets.Cast<Surface>().Concat(new Surface[] { App.Preview, App.Dock, App.Bar, App.Island, App.Control, App.Search, App.Popup, App.Chat }).ToArray(); if (Cine) Studio(final.t); var sw = Stopwatch.StartNew(); int made = 0;
        for (f = 0; f < to * BF; f++)
        {
            Clock.Film = 1000 + f * 1000L / 60; foreach (var t in todo) if (t.frame == f) t.a(); Ui.Run(); bool shoot = Beat >= from;
            light += ((Theme.Light ? 1 : 0) - light) * .22f; Pointer(order);
            byte[] px = null;
            lock (Gpu.Lock)
            {
                if (shoot || f % 6 == 0) { var g = new GlassCB { Rect = new Vector4(0, 0, SW, SH), Surf = new Vector4(SW, SH, 0, 0), Desk = new Vector4(SW, SH, 0, 2), P0 = new Vector4(f / 60f, light, 0, 0), P1 = new Vector4(0, 0, 1, 0) }; Gpu.Ctx.PSSetShaderResource(0, null); Gpu.Shape(rtv, SW, SH, g, null, ps);
                    // the same wallpaper painted straight through the camera, so it is sharp at any zoom and never runs out
                    var (vx, vy, vz) = View(); g.Rect = new Vector4(0, 0, OW, OH); g.Surf = new Vector4(OW, OH, 0, 0); g.P1 = new Vector4(2 * (vx - OW / 2f / vz), 2 * (vy - OH / 2f / vz), 2 / vz, 0); Gpu.Shape(backRtv, OW, OH, g, null, ps); if (!Teaser && Beat is >= 33 and < 39) Window(backRtv, vx, vy, vz); Gpu.Ctx.OMSetRenderTargets((ID3D11RenderTargetView)null); Gpu.Ctx.GenerateMips(Gpu.Main.DeskSrv); }
                if (f % 6 == 0) Gpu.Main.ReadLum();
                foreach (var s in order) if (s.OnScreen) { if (s is not MenuBar) s.Dirty |= s.Animating; s.Render(1 / 60f); s.FinishClose(); }
                if (shoot) { if (Cine) Compose3(order, final.b); else Compose(order, scene.b, old.b, final.b); px = Gpu.ReadBack(final.t, OW, OH); }
            }
            if (px != null) { write.Wait(); var q = px; write = Task.Run(() => pipe.Write(q)); made++; }
        }
        write.Wait(); pipe.Close(); ff.WaitForExit(); Log.Write($"film: {made} frames in {sw.ElapsedMilliseconds} ms, encoder {ff.ExitCode}"); return ff.ExitCode;
    }
    static Vector2 At2(List<(float b, float x, float y)> k)
    {
        for (int i = 0; i < k.Count - 1; i++) if (Beat >= k[i].b && Beat < k[i + 1].b) { float t = Ease((Beat - k[i].b) / (k[i + 1].b - k[i].b)); return new(k[i].x + (k[i + 1].x - k[i].x) * t, k[i].y + (k[i + 1].y - k[i].y) * t); }
        return new(k[^1].x, k[^1].y);
    }
    static void Pointer(Surface[] order)
    {
        var p = At2(cur); if (Beat < 5 || Beat >= Last) { foreach (var s in order) s.Leave(); return; }
        if (Teaser) return; // sliders follow the pointer in the control centre shot
        if (Beat is >= 23 and < 24.7f) Brightness.Level = Math.Clamp((p.X - 800) / 235, 0, 1); if (Beat is >= 25 and < 26.8f) Sound.Level = Math.Clamp((p.X - 800) / 190, 0, 1);
        Surface on = null; for (int i = order.Length - 1; i >= 0 && on == null; i--) { var s = order[i]; if (s.Visible && s.Contains((int)(p.X * 2), (int)(p.Y * 2)) && (s != App.Dock || p.Y * 2 > App.Dock.Bounds.T - 40 && p.X * 2 > App.Dock.Bounds.L - 40 && p.X * 2 < App.Dock.Bounds.R + 40)) on = s; }
        foreach (var s in order) if (s != on) s.Leave(); on?.Poke(p.X - on.X / 2f, p.Y - on.Y / 2f, 0); if (App.Control.Visible) App.Control.Dirty = true;
    }

    // ---------- the picture ----------

    static (float x, float y, float z) View()
    {
        (float b, float x, float y, float z, bool cut) p = cam[0], n = cam[^1]; for (int i = 0; i < cam.Count; i++) if (cam[i].b <= Beat) { p = cam[i]; n = i + 1 < cam.Count ? cam[i + 1] : p; }
        float t = n.cut || n.b <= p.b ? 0 : Ease((Beat - p.b) / (n.b - p.b)), z = p.z + (n.z - p.z) * t; foreach (var k in cuts) if (Beat >= k) { float d = (Beat - k) * BF; if (d < 40) z *= 1 + .07f * MathF.Exp(-d / 6); }
        return (p.x + (n.x - p.x) * t, p.y + (n.y - p.y) * t, z);
    }
    static readonly Dictionary<uint, ID2D1SolidColorBrush> brushes = new();
    static ID2D1SolidColorBrush Br(float r, float g, float b, float a) { uint k = (uint)(a * 255) << 24 | (uint)(r * 255) << 16 | (uint)(g * 255) << 8 | (uint)(b * 255); if (!brushes.TryGetValue(k, out var q)) brushes[k] = q = Gpu.Dc.CreateSolidColorBrush(new Color4(r, g, b, a)); return q; }

    static ID2D1Bitmap1 backB;
    static void Compose(Surface[] order, ID2D1Bitmap1 scene, ID2D1Bitmap1 old, ID2D1Bitmap1 final)
    {
        var dc = Gpu.Dc; var (cx, cy, z) = View(); float flip = Teaser ? 1 : Ease(Ramp(4, 6)); bool end = Beat >= Last; // the turn takes two beats
        if (flip < 1) { dc.Target = old; dc.BeginDraw(); OldDesktop(); dc.EndDraw(); dc.Target = null; }
        if (flip > .4f)
        {
            var list = new List<(ID2D1Bitmap1 b, Surface s)>(); if (!end) foreach (var s in order) if (s.OnScreen) { using var t = s.Buffer(); list.Add((Copy(s, t, s.W, s.H), s)); }
            dc.Target = scene; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; dc.DrawBitmap(backB, new RawRectF(0, 0, OW, OH), 1, InterpolationMode.NearestNeighbor, null, null); dc.Transform = Matrix3x2.CreateScale(.5f) * Matrix3x2.CreateTranslation(-cx, -cy) * Matrix3x2.CreateScale(z) * Matrix3x2.CreateTranslation(OW / 2f, OH / 2f);
            foreach (var (b, s) in list) dc.DrawBitmap(b, new RawRectF(s.X, s.Y, s.X + s.W, s.Y + s.H), 1, InterpolationMode.HighQualityCubic, null, null);
            dc.Transform = Matrix3x2.Identity; if (!end && flip >= 1) { var p = At2(cur); Arrow((p.X - cx) * z + OW / 2f, (p.Y - cy) * z + OH / 2f, 1.5f * MathF.Sqrt(z)); }
            dc.EndDraw(); dc.Target = null;
        }
        dc.Target = final; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; dc.Clear(new Color4(.015f, .01f, .03f, 1));
        if (flip <= 0) dc.DrawBitmap(old, new RawRectF(0, 0, OW, OH), 1, InterpolationMode.Linear, null, null);
        else if (flip >= 1) dc.DrawBitmap(scene, new RawRectF(0, 0, OW, OH), 1, InterpolationMode.Linear, null, null);
        else
        {
            float ang = MathF.PI * flip; bool back = ang > MathF.PI / 2; float s = 1 - .30f * MathF.Sin(ang);
            var m = Matrix4x4.CreateTranslation(-OW / 2f, -OH / 2f, 0) * Matrix4x4.CreateScale(s) * Matrix4x4.CreateRotationY(back ? ang - MathF.PI : ang) * Matrix4x4.CreateRotationZ(.10f * MathF.Sin(ang)); var pr = Matrix4x4.Identity; pr.M34 = -1 / 2400f; pr.M33 = 0; m = m * pr * Matrix4x4.CreateTranslation(OW / 2f, OH / 2f, 0);
            dc.DrawBitmap(back ? scene : old, new RawRectF(0, 0, OW, OH), 1, InterpolationMode.Linear, null, m);
        }
        if (end) EndCard(dc);
        foreach (var t in titles) if (Beat >= t.a && Beat < t.b) Title(t.s, t.y, t.size, (Beat - t.a) * BF, (t.b - Beat) * BF);
        foreach (var k in cuts) { float d = (Beat - k) * BF; if (d is >= 0 and < 7) dc.FillRectangle(new Rect(0, 0, OW, OH), Br(1, 1, 1, .20f * (1 - d / 7))); }
        float fade = Ramp(Beats - .9f, Beats - .05f); if (fade > 0) dc.FillRectangle(new Rect(0, 0, OW, OH), Br(0, 0, 0, fade));
        dc.EndDraw(); dc.Target = null;
    }

    // the same moves, by the same drawing code, that Flipside uses on real windows
    static ID3D11PixelShader winPs; static float S01(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
    static void Window(ID3D11RenderTargetView rtv, float vx, float vy, float vz)
    {
        var pic = Demo("window"); if (pic == null) return; winPs ??= Gpu.Dev.CreatePixelShader(Gpu.Shader("win", "ps_5_0", WinAnim.Code));
        float x = 110, y = 302, w = 860, h = 560, tx = App.Dock.CenterOf(Apps.Files) / 2f, ty = 1425, tw = 50, mode = 0, bend = 0, slide = 0, a = 1, rad = 13, b = Beat;
        void Zoom(float e) { float cx = tx + (x + w / 2 - tx) * e, cy = ty + (y + h / 2 - ty) * e; w = tw + (w - tw) * e; h = tw + (h - tw) * e; x = cx - w / 2; y = cy - h / 2; }
        void Pour(float k) { mode = 1; bend = S01(0, .42f, k); slide = MathF.Pow(Math.Clamp((k - .18f) / .82f, 0, 1), 1.7f); a = 1 - .1f * k; }
        if (b < 33.95f) { float t = (b - 33) / .95f; a = Math.Clamp(t * 5, 0, 1); Zoom(1 - MathF.Pow(1 - t, 3.2f)); } else if (b < 35) { } else if (b < 36.25f) Pour((b - 35) / 1.25f); else if (b < 37) return; else if (b < 38.05f) Pour(1 - (b - 37) / 1.05f); else if (b > 38.35f) { float t = (b - 38.35f) / .6f; if (t >= 1) return; a = Math.Clamp((1 - t) * 2.2f, 0, 1); Zoom(1 - t * t); }
        float X(float v) => (v - vx) * vz + OW / 2f; float Y(float v) => (v - vy) * vz + OH / 2f;
        var c = new GlassCB { Rect = new Vector4(0, 0, OW, OH), Surf = new Vector4(OW, OH, 0, 0), Desk = new Vector4(OW, OH, 0, 2), Tint = new Vector4(X(x), Y(y), w * vz, h * vz), P0 = new Vector4(X(tx), Y(ty), tw * vz, 0), P1 = new Vector4(bend, slide, a, mode), P2 = new Vector4(rad * vz, 0, 0, 0) }; Gpu.Shape(rtv, OW, OH, c, pic, winPs);
    }

    static void OldDesktop()
    {
        var dc = Gpu.Dc; dc.Transform = Matrix3x2.Identity;
        using (var st = dc.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = new Color4(.20f, .31f, .44f, 1) }, new GradientStop { Position = 1, Color = new Color4(.10f, .16f, .25f, 1) } })) using (var lg = dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(0, 0), new Vector2(400, OH)), st)) dc.FillRectangle(new Rect(0, 0, OW, OH), lg);
        dc.FillRectangle(new Rect(0, 1396, OW, 84), Br(.12f, .12f, .135f, 1)); dc.FillRectangle(new Rect(0, 1396, OW, 1.5f), Br(1, 1, 1, .10f));
        var apps = Apps.Items.Where(i => i.Kind == Kind.App).Take(7).ToList(); float x = OW / 2f - (apps.Count + 1) * 42; for (int i = 0; i < 4; i++) dc.FillRectangle(new Rect(x + 16 + i % 2 * 23, 1416 + i / 2 * 23, 20, 20), Br(.45f, .72f, .95f, 1)); x += 84;
        foreach (var i in apps) { var b = Icons.Get(i.IconKey, "Default"); if (b != null) dc.DrawBitmap(b, new RawRectF(x + 14, 1410, x + 70, 1466), 1, InterpolationMode.HighQualityCubic, null, null); if (i.Wins.Count > 0) dc.FillRectangle(new Rect(x + 32, 1473, 20, 3), Br(.7f, .7f, .74f, 1)); x += 84; }
        var p = At2(cur); Arrow(p.X, p.Y, 1.6f);
    }

    static ID2D1PathGeometry arrow;
    static void Arrow(float x, float y, float s)
    {
        if (arrow == null) { arrow = Gpu.D2F.CreatePathGeometry(); using var k = arrow.Open(); k.BeginFigure(new Vector2(0, 0), FigureBegin.Filled); foreach (var (a, b) in new[] { (0f, 17f), (3.9f, 13.4f), (6.6f, 19.6f), (9.3f, 18.4f), (6.6f, 12.4f), (12f, 12f) }) k.AddLine(new Vector2(a, b)); k.EndFigure(FigureEnd.Closed); k.Close(); }
        var dc = Gpu.Dc; float press = 0; foreach (var c in clicks) { float d = (Beat - c) * BF; if (d is > -4 and < 8) press = Math.Max(press, 1 - MathF.Abs(d) / 8); }
        s *= 1.5f * (1 - .18f * press); dc.Transform = Matrix3x2.CreateScale(s) * Matrix3x2.CreateTranslation(x + 2, y + 4); dc.FillGeometry(arrow, Br(0, 0, 0, .30f)); dc.Transform = Matrix3x2.CreateScale(s) * Matrix3x2.CreateTranslation(x, y); dc.FillGeometry(arrow, Br(1, 1, 1, 1)); dc.DrawGeometry(arrow, Br(.05f, .05f, .07f, 1), 1.1f); dc.Transform = Matrix3x2.Identity;
    }

    static readonly Dictionary<(string, float, int), IDWriteTextLayout> texts = new();
    static void Word(string s, float cx, float cy, float size, int weight, float a, float scale, float track = -.035f)
    {
        if (!texts.TryGetValue((s, size, weight), out var l))
        {
            var fm = Gpu.DW.CreateTextFormat("Segoe UI Variable Display", (FontWeight)weight, Vortice.DirectWrite.FontStyle.Normal, size); fm.TextAlignment = TextAlignment.Center; fm.ParagraphAlignment = ParagraphAlignment.Center; fm.WordWrapping = WordWrapping.NoWrap; fm.SetLineSpacing(LineSpacingMethod.Uniform, size * 1.0f, size * .82f);
            l = Gpu.DW.CreateTextLayout(s, fm, 2000, 1000); using var l1 = l.QueryInterface<IDWriteTextLayout1>(); l1.SetCharacterSpacing(0, size * track, 0, new TextRange { StartPosition = 0, Length = (uint)s.Length }); texts[(s, size, weight)] = l;
        }
        var dc = Gpu.Dc; dc.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale; var at = Matrix3x2.CreateTranslation(-1000, -500) * Matrix3x2.CreateScale(scale);
        for (int i = 0; i < 10; i++) { float r = 5 + i % 2 * 9, an = i * .628f; dc.Transform = at * Matrix3x2.CreateTranslation(cx + r * MathF.Cos(an), cy + 7 + r * MathF.Sin(an)); dc.DrawTextLayout(Vector2.Zero, l, Br(0, 0, 0, .055f * a), DrawTextOptions.None); }
        dc.Transform = at * Matrix3x2.CreateTranslation(cx, cy); dc.DrawTextLayout(Vector2.Zero, l, Br(1, 1, 1, a), DrawTextOptions.None); dc.Transform = Matrix3x2.Identity;
    }
    static void Title(string s, float y, float size, float inF, float outF)
    {
        float p = Out(inF / 14), q = Math.Clamp(outF / 6, 0, 1); Word(s, OW / 2f, y + (1 - p) * 60 - (1 - q) * 26, size, 750, Math.Clamp(inF / 5, 0, 1) * q, (.86f + .14f * p) * (.96f + .04f * q));
    }

    static void EndCard(ID2D1DeviceContext dc)
    {
        dc.FillRectangle(new Rect(0, 0, OW, OH), Br(.03f, .01f, .07f, .42f)); float d = (Beat - Last) * BF, p = d <= 0 ? 0 : 1 - MathF.Exp(-d / 6.5f) * MathF.Cos(d / 5.2f), r = 150 * Math.Max(0, p), x = OW / 2f, y = 760;
        dc.Transform = Matrix3x2.CreateRotation((1 - Out(d / 40)) * -2.6f, new Vector2(x, y)); dc.DrawEllipse(new Ellipse(new Vector2(x, y), r, r), Br(1, 1, 1, 1), 22 * Math.Max(.01f, p));
        for (int k = 0; k < 2; k++) { dc.PushAxisAlignedClip(k == 0 ? new RawRectF(x - r, y - r, x, y + r) : new RawRectF(x, y - r, x + r, y + r), AntialiasMode.PerPrimitive); dc.FillEllipse(new Ellipse(new Vector2(x, y), r * .66f, r * .66f), Br(1, 1, 1, k == 0 ? .95f : .30f)); dc.PopAxisAlignedClip(); }
        dc.Transform = Matrix3x2.Identity; float a = (Beat - Last - 1) * BF, b = (Beat - Last - 2) * BF; if (Teaser)
        {
            float e = (Beat - Last - 3.5f) * BF; if (a > 0) Word("Flipside 1.1", x, 1075 + (1 - Out(a / 16)) * 60, 158, 750, Math.Clamp(a / 6, 0, 1), 1);
            if (b > 0) Word("December 27", x, 1235 + (1 - Out(b / 16)) * 40, 104, 700, Math.Clamp(b / 6, 0, 1), 1); if (e > 0) Word("free for Windows 11", x, 1345 + (1 - Out(e / 16)) * 30, 50, 500, Math.Clamp(e / 8, 0, 1) * .85f, 1, -.01f); return;
        }
        if (a > 0) Word("Flipside", x, 1075 + (1 - Out(a / 16)) * 60, 190, 750, Math.Clamp(a / 6, 0, 1), 1); if (b > 0) Word("a glass desktop for Windows 11", x, 1215 + (1 - Out(b / 16)) * 30, 50, 500, Math.Clamp(b / 8, 0, 1) * .9f, 1, -.01f);
    }

    // Flipside's own moving wallpaper: overlapping sheets of silk, deep violet to coral. p0.x = seconds, p0.y = light mode
    const string Wall = @"
float3 pal(float t){ t=saturate(t)*4; float3 a=float3(.07,.035,.19),b=float3(.27,.07,.50),c=float3(.78,.13,.50),d=float3(1,.38,.30),e=float3(1,.70,.36);
  return t<1?lerp(a,b,t):t<2?lerp(b,c,t-1):t<3?lerp(c,d,t-2):lerp(d,e,t-3); }
float4 wall(V i):SV_Target{
  float zz=max(p1.z,1); float2 p=(i.pos.xy*p1.z+p1.xy-float2(1080,1920))/2160; float s=sin(-.52),k0=cos(-.52); float2 q=float2(p.x*k0-p.y*s,p.x*s+p.y*k0); float t=p0.x;
  float3 col=pal(.02+.10*(q.x+.5)); col=lerp(col,float3(.93,.90,.98),p0.y*.75);
  [loop] for(int k=0;k<8;k++){
    float c=-1.02+k*.27+.095*sin(q.x*(2.1+.23*k)+k*1.9+t*.34)+.045*sin(q.x*4.3-k*2.3-t*.27);
    float d=q.y-c; float aa=saturate(d*2160*.8/zz+.5);
    col*=1-lerp(.50,.20,p0.y)*exp(-max(-d,0)*17)*(1-aa);
    float3 b=pal(.10+k*.105+q.x*.34+.05*sin(t*.2+k)); float fold=exp(-max(d,0)*4.6);
    float3 l=b*(.16+.95*fold)+pal(.55+k*.06)*exp(-max(d,0)*70)*.42;
    float3 li=lerp(float3(.97,.95,.99),b,.34)*(.70+.34*fold)+exp(-max(d,0)*70)*.10;
    col=lerp(col,lerp(l,li,p0.y),aa);
  }
  return float4(saturate(col+(noise(i.pos.xy)-.5)/200.0),1);
}";
}
