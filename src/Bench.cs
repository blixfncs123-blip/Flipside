using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Windows.Media.Imaging;
using Vortice;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Flipside;

/// <summary>
/// A pretend desktop that never appears on screen, for testing panels and filming them. It follows a list of orders from a text file.
/// Use: Flipside.exe --bench orders.txt. Orders: size w h scale, set Setting value, wait ms, save file [x y w h], record file, stop, music file.wav [start],
/// art picture, apps a,b,c, move x y [ms], click, right, wheel n, say Title|Artist, and anything the running app understands.
/// </summary>
public static partial class Film
{
    public static bool Benching; static readonly List<Surface> extra = new(); static ID3D11RenderTargetView deskRtv; static (ID3D11Texture2D t, ID2D1Bitmap1 b) whole; static Process rec; static Task recWrite = Task.CompletedTask; static long made; static double musicAt = -1; static string wallNow; static double wallTurn = 1, wallClock; static string wallWas; static float px_ = -100, py_ = -100; static bool pointer;
    static float Num(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    public static int Bench(string[] a) { try { return Orders(File.ReadAllLines(a[1])); } catch (Exception e) { Log.Write("bench: " + e); return 1; } finally { StopRecording(); } }
    static int Orders(string[] lines)
    {
        On = Benching = true; App.Hold = true; App.UiThread = Environment.CurrentManagedThreadId; lines = lines.Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').ToArray(); float scale = 2; SW = 2560; SH = 1440; if (lines[0].StartsWith("size ")) { var z = lines[0].Split(' '); SW = int.Parse(z[1]); SH = int.Parse(z[2]); scale = Num(z[3]); }
        Config.I = new Config { DockHide = "Never", Previews = false, SearchFiles = false, SearchClipboard = false, TrayIcons = false, Wallpaper = "own:silk" }; Clock.Film = 100000; Gpu.Init(); Gpu.Main.Scale = scale; Theme.Light = false; Apps.LoadKnown();
        App.Popup = new Popup(); App.Preview = new Preview(); App.Control = new ControlCenter(); App.Dock = new Dock(Gpu.Main); App.Bar = new MenuBar(Gpu.Main); App.Search = new Search(); App.Chat = new Chat(); App.Island = new Island(); App.Folder = new FolderView(); App.Picker = new Picker(); App.Docks.Add(App.Dock); App.Bars.Add(App.Bar); App.Bench();
        foreach (var i in new[] { Apps.Files, Apps.Launcher, Apps.Trash }) i.Appear.Snap(1); Apps.Items.Add(Apps.Files); Apps.Items.Add(Apps.Launcher); Apps.ActiveName = "Flipside"; Radios.HasBt = Radios.BtOn = Radios.NetOn = Radios.NetWifi = true; Radios.NetKind = "Wi-Fi"; Radios.Net = "Home"; Sound.Level = .35f; Brightness.Level = .45f;
        deskRtv = Gpu.Dev.CreateRenderTargetView(Gpu.Desk, new RenderTargetViewDescription(RenderTargetViewDimension.Texture2D, Format.B8G8R8A8_UNorm, 0)); wallNow = Config.I.Wallpaper; wallClock = 5;
        whole.t = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)SW, (uint)SH, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)); using (var s = whole.t.QueryInterface<IDXGISurface>()) whole.b = Gpu.Dc.CreateBitmapFromDxgiSurface(s, Props(BitmapOptions.Target));
        App.Dock.Show(); App.Bar.Show(); Frames(3); var sw = Stopwatch.StartNew();
        foreach (var l in lines)
        {
            int c = l.IndexOf(' '); string cmd = c < 0 ? l : l[..c], arg = c < 0 ? "" : l[(c + 1)..].Trim(); var p = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (cmd)
            {
                case "size": break;
                case "setup": App.Command(l); Ui.Run(); Theme.Update(); App.Bench(); App.Dock.Settle(); foreach (var w in App.Widgets) w.Settle(); Icons_(); break;
                case "set": Set(p[0], arg[p[0].Length..].Trim()); L.Pick(); Surface.Refont(); Theme.Update(); App.Bench(); App.Dock.Settle(); foreach (var w in App.Widgets) w.Settle(); Dirty(); break;
                case "wait": Frames((int)MathF.Round(Num(arg) * 60 / 1000)); break;
                case "pause": { var w = Stopwatch.StartNew(); while (w.ElapsedMilliseconds < Num(arg)) { Frames(1); Thread.Sleep(10); } break; } // real time, for things that happen outside
                case "save": Save_(p); break;
                case "record": StopRecording(); made = 0; rec = Process.Start(new ProcessStartInfo("ffmpeg", $"-v error -y -f rawvideo -pix_fmt bgra -s {SW}x{SH} -r 60 -i - -vf scale=out_color_matrix=bt709:out_range=tv,format=yuv420p -c:v libx264 -preset ultrafast -crf 8 -colorspace bt709 -color_primaries bt709 -color_trc bt709 \"{arg}\"") { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true }); break;
                case "stop": StopRecording(); break;
                case "music": { int k = arg.LastIndexOf(' '); if (k > 0 && double.TryParse(arg[(k + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var at)) { Flipside.Beat.Load(arg[..k]); musicAt = at; } else { Flipside.Beat.Load(arg); musicAt = 0; } break; }
                case "art": { using var f = File.OpenRead(arg); Media.Cover(BitmapDecoder.Create(f, 0, BitmapCacheOption.OnLoad).Frames[0]); break; }
                case "say": { var v = arg.Split('|'); Media.Title = v[0]; Media.Artist = v.Length > 1 ? v[1] : ""; Media.Any = v[0].Length > 0; Media.Playing = Media.Any; Dirty(); break; }
                case "words": Config.I.Lyrics = true; Lyrics.Pretend(File.ReadAllText(arg)); break;
                case "place": Media.Pretend = (Num(p[0]), Num(p[1])); break;
                case "apps": Pretend(arg.Split(',')); break;
                case "move": { float x0 = px_, y0 = py_, x1 = Num(p[0]), y1 = Num(p[1]); int n = p.Length > 2 ? Math.Max(1, (int)(Num(p[2]) * 60 / 1000)) : 1; pointer = true; if (x0 < 0) (x0, y0) = (x1, y1); for (int i = 1; i <= n; i++) { float e = Ease(i / (float)n); (px_, py_) = (x0 + (x1 - x0) * e, y0 + (y1 - y0) * e); Mouse_(0); Frames(1); } break; }
                case "click": Mouse_(1); Frames(1); break; case "right": Mouse_(2); Frames(1); break;
                case "down": Mouse_(3); Frames(1); break; case "up": Mouse_(4); Frames(1); break;
                case "active": Apps.ActiveApp = Apps.All.FirstOrDefault(i => i.Name == arg); Apps.ActiveName = arg; if (Apps.ActiveApp != null && arg == "Roblox Studio") Apps.ActiveApp.Exe = "RobloxStudioBeta.exe"; Dirty(); break;
                case "away": pointer = false; px_ = py_ = -100; foreach (var s in Surface.All) s.Leave(); break;
                case "page": SettingsWindow.Photo(arg[..arg.LastIndexOf(' ')], arg[(arg.LastIndexOf(' ') + 1)..]); break;
                case "log": Log.Write("bench " + arg); break;
                case "hide": case "show": { Surface s = p[0] == "dock" ? App.Dock : App.Bar; if (cmd == "hide") s.Hide(); else s.Show(); break; }
                case "still": Log.Write("moving at rest: " + string.Join(" ", Order_().Where(s => s.OnScreen && s.Animating).Select(s => s.GetType().Name)) + "."); break;
                case "hop": { var i = Apps.Items.First(x => x.Name == arg); i.BounceT = 0; i.Land = i.Settling = false; Dirty(); break; }
                case "opened": { var i = Apps.Items.First(x => x.Name == arg); i.Wins.Add(1); if (i.BounceT >= 0) i.Land = true; Dirty(); break; }
                case "peek": { var i = Apps.Items.First(x => x.Name == arg); App.Preview.OpenDemo(i, App.Dock.CenterOf(i), ("One", null), ("Two", null), ("Three", null)); break; }
                case "adding": App.Search.Adding(null); break;
                case "ownicon": { int k = arg.IndexOf('|'); OwnIcon.Set(Apps.All.First(x => x.Name == arg[..k]), k == arg.Length - 1 ? null : arg[(k + 1)..]); Ui.Run(); App.Bench(); Icons_(); break; }
                case "keep": { int k = arg.IndexOf('|'); var w = Apps.Known.First(x => x.Value == arg[..k]); bool on = arg[(k + 1)..] == "on"; Apps.Keep(w.Key, w.Value, on); Log.Write($"keep {w.Value} {on}: kept {Apps.Kept(w.Key, w.Value)}, dock: " + string.Join(", ", Apps.Items.Where(i => !i.Gone).Select(i => i.Name))); break; }
                case "jump": { var i = Apps.Items.First(x => x.Name == arg); i.Jump(); float top = 0; int hops = 0; bool up = false; for (int f = 0; f < 480; f++) { Frames(1); float t = i.BounceT; if (t >= 0 && !up) { up = true; hops++; } else if (t < 0) up = false; top = Math.Max(top, t); } Log.Write($"jump {Config.I.Hop}: hopping time {top:0.00}, still going {i.BounceT >= 0}, started {hops}"); break; }
                case "reel": { long mem = GC.GetTotalAllocatedBytes(); var b = new System.Windows.Media.Imaging.WriteableBitmap(1038, 450, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null); var w = Stopwatch.StartNew(); var r = new Verse.Reel(Verse.Looks.Select(x => (x, 0xB48CFF)).ToArray(), 1038, 450); double worst = 0, sum = 0; int n = 0; for (int go = 0; go < 2; go++) { worst = sum = n = 0; for (int k = 0; k < 5; k++) for (double t = 0; t < 2.3; t += 1 / 30.0) { w.Restart(); r.Draw(k, t, 1, b); double ms = w.Elapsed.TotalMilliseconds; sum += ms; n++; worst = Math.Max(worst, ms); } Log.Write($"reel round {go}: {sum / n:0.00} ms a frame, slowest {worst:0.0}"); } r.Dispose(); r.Dispose(); Log.Write($"reel made {(GC.GetTotalAllocatedBytes() - mem) / 1048576.0:0.0} MB of rubbish in {n * 2} frames"); break; }
                case "find": { var w = Stopwatch.StartNew(); var got = Voidtools.Find(arg); Log.Write($"everything {arg}: {(got == null ? "not there" : got.Count + " found")} in {w.ElapsedMilliseconds} ms"); w.Restart(); foreach (var x in Search.Files(arg)) Log.Write($"  file {x.Title} | {x.Sub} | {x.Score:0.00}"); Log.Write($"  list in {w.ElapsedMilliseconds} ms"); break; }
                case "round": { Film.On = false; Config.I.WindowCorners = Rounding.Kinds[(int)Num(p[0])]; Rounding.Sync(new() { (IntPtr)long.Parse(p[1]) }); Film.On = true; Log.Write("corners " + Config.I.WindowCorners + ", size " + Rounding.Size); break; }
                case "tiles": { var v = arg.Split('|'); Config.I.ControlOrder = v[0].Split(',').ToList(); Config.I.HiddenControls = v[1].Split(',').ToList(); Dirty(); break; }
                case "restless": { double now = 1e6; int held = 0; var r = new Dock.Restless(); for (int i = 0; i < 40; i++) { now += Num(arg); if (r.Flip(now)) held++; } Log.Write($"a flip every {arg} ms: held {held} of 40"); break; }
                case "using": { var h = arg == "none" ? 0 : long.TryParse(arg, out var hn) ? (IntPtr)hn : N.FindWindow(arg, null); Log.Write($"using {arg} (there: {h != 0}): {Live.Using(h, false)}, was busy: {Live.Using(h, true)}"); break; }
                case "peekgone": App.Preview.Lose((int)Num(arg)); break;
                default: App.Command(l); Frames(1); break;
            }
        }
        StopRecording(); Log.Write($"bench done in {sw.ElapsedMilliseconds} ms"); return 0;
    }
    static void Set(string name, string v)
    {
        var f = typeof(Config).GetProperty(name) ?? throw new Exception("no setting called " + name); var t = f.PropertyType;
        f.SetValue(Config.I, t == typeof(string) ? v : t == typeof(bool) ? v is "on" or "true" : t == typeof(int) ? (v.StartsWith("0x") ? Convert.ToInt32(v, 16) : int.Parse(v)) : t == typeof(float) ? Num(v) : t == typeof(List<string>) ? v.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList() : System.Text.Json.JsonSerializer.Deserialize(v, t));
    }
    static void Pretend(string[] names)
    {
        Apps.Items.RemoveAll(i => i.Kind == Kind.App); foreach (var q in names) { var n = q.TrimEnd('*').Trim(); var k = Apps.Known.FirstOrDefault(p => p.Value == n).Key; if (k == null) { Log.Write("bench: no app called " + n); continue; } var it = new AppItem { Key = k, Aumid = k, Name = n, Pinned = true }; it.Appear.Snap(1); if (q.EndsWith('*')) it.Wins.Add(1); Apps.Items.Add(it); } Icons_();
    }
    static void Icons_() { var w = Stopwatch.StartNew(); bool all = false; while (!all && w.ElapsedMilliseconds < 9000) { all = true; Ui.Run(); lock (Gpu.Lock) foreach (var i in Apps.Items) foreach (var k in i.Pictures) if (Icons.Get(k) == null | Config.I.IconStyle == "Dotted" && Icons.Get(k, "Default") == null) all = false; Thread.Sleep(15); } Dirty(); }
    static Surface[] Order_() => Singer.All_.Cast<Surface>().Concat(App.Widgets).Concat(extra).Concat(new Surface[] { App.Preview, App.Dock, App.Bar, App.Island, App.Control, App.Search, App.Folder, App.Popup, App.Chat, App.Picker }).Where(s => s != null).ToArray();
    static void Mouse_(int press)
    {
        float x = px_ * Gpu.Scale, y = py_ * Gpu.Scale; Surface on = null; var o = Order_(); on = o.FirstOrDefault(s => s.Held); for (int i = o.Length - 1; i >= 0 && on == null; i--) { var s = o[i]; if (s.Visible && s.Contains((int)x, (int)y) && (s != App.Dock || y > App.Dock.Bounds.T - 40) && (s != App.Island || App.Island.Under(x, y))) on = s; }
        foreach (var s in o) if (s != on) s.Leave(); on?.Poke((x - on.X) / on.S, (y - on.Y) / on.S, press);
    }
    internal static void Idle() => Ui.Run();
    static void Frames(int n) { for (int i = 0; i < n; i++) One(rec != null); }
    static void One(bool keep)
    {
        App.Frame++; Clock.Film += made++ % 3 == 0 ? 16 : 17; if (musicAt >= 0) { Flipside.Beat.Play(musicAt, 1 / 60f); musicAt += 1 / 60.0; if (Media.Pretend is { } q && Media.Playing) Media.Pretend = (Math.Min(q.at + 1 / 60.0, q.len), q.len); } Ui.Run();
        var want = Config.I.Wallpaper ?? ""; if (want != wallNow) { wallWas = wallNow; wallNow = want; wallTurn = 0; } if (wallTurn < 1) wallTurn = Math.Min(1, wallTurn + 1 / 60.0 / .85); if (Config.I.WallpaperMotion) wallClock += 1 / 60.0;
        byte[] px = null; lock (Gpu.Lock)
        {
            Live.Scene(deskRtv, SW, SH, wallNow, wallTurn < 1 ? wallWas : null, (float)wallTurn, (float)wallClock); Gpu.Ctx.OMSetRenderTargets((ID3D11RenderTargetView)null); Gpu.Ctx.GenerateMips(Gpu.Main.DeskSrv); if (made % 6 == 1) Gpu.Main.ReadLum();
            foreach (var s in Order_()) if (s.OnScreen) { s.Dirty |= s.Animating; s.Render(1 / 60f); s.FinishClose(); }
            if (keep) px = Whole();
        }
        if (px != null) { recWrite.Wait(); var q = px; var to = rec.StandardInput.BaseStream; recWrite = Task.Run(() => to.Write(q)); }
    }
    static byte[] Whole()
    {
        var dc = Gpu.Dc; var list = new List<(ID2D1Bitmap1 b, Surface s)>(); foreach (var s in Order_()) if (s.OnScreen) { using var t = s.Buffer(); list.Add((Copy(s, t, s.W, s.H), s)); } var desk = Copy("desk", Gpu.Desk, SW, SH);
        dc.Target = whole.b; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; dc.DrawBitmap(desk, new RawRectF(0, 0, SW, SH), 1, InterpolationMode.NearestNeighbor, null, null);
        foreach (var (b, s) in list) dc.DrawBitmap(b, new RawRectF(s.X, s.Y, s.X + s.W, s.Y + s.H), 1, InterpolationMode.NearestNeighbor, null, null); if (pointer) Arrow(px_ * Gpu.Scale, py_ * Gpu.Scale, 1.1f * Gpu.Scale); dc.EndDraw(); dc.Target = null; return Gpu.ReadBack(whole.t, SW, SH);
    }
    static void Save_(string[] p)
    {
        byte[] d; lock (Gpu.Lock) d = Whole(); for (int i = 3; i < d.Length; i += 4) d[i] = 255; BitmapSource b = BitmapSource.Create(SW, SH, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, d, SW * 4);
        if (p.Length >= 5) { int I(string s) => (int)(Num(s) * Gpu.Scale); b = new CroppedBitmap(b, new System.Windows.Int32Rect(I(p[1]), I(p[2]), Math.Min(I(p[3]), SW - I(p[1])), Math.Min(I(p[4]), SH - I(p[2])))); }
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(p[0]); e.Save(f);
    }
    static void StopRecording() { if (rec == null) return; try { recWrite.Wait(); rec.StandardInput.Close(); rec.WaitForExit(); } catch (Exception e) { Log.Write("recording: " + e.Message); } rec = null; }
}
