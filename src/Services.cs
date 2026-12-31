using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Vortice.Direct2D1;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Media.Control;
using Windows.Networking.Connectivity;

namespace Flipside;

// ---------- sound ----------

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d); }
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice d); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int OpenPropertyStore(int a, out IPropertyStore s); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); [PreserveSig] int GetState(out int s); }
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume
{
    [PreserveSig] int RegisterControlChangeNotify(IntPtr p); [PreserveSig] int UnregisterControlChangeNotify(IntPtr p); [PreserveSig] int GetChannelCount(out int n);
    [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid c); [PreserveSig] int SetMasterVolumeLevelScalar(float v, ref Guid c); [PreserveSig] int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
    [PreserveSig] int SetChannelVolumeLevel(int n, float db, ref Guid c); [PreserveSig] int SetChannelVolumeLevelScalar(int n, float v, ref Guid c); [PreserveSig] int GetChannelVolumeLevel(int n, out float db); [PreserveSig] int GetChannelVolumeLevelScalar(int n, out float v);
    [PreserveSig] int SetMute(bool m, ref Guid c); [PreserveSig] int GetMute(out bool m);
}
[ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfig { }
[ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPolicyConfig { void a(); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j(); [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }

public static class Sound
{
    public static float Level = .5f; public static bool Muted; public static string Device = ""; public static string DeviceId;
    public static List<(string id, string name)> Outputs = new(); static readonly BlockingCollection<Action> q = new(); static IMMDeviceEnumerator en; static IAudioEndpointVolume vol; static Guid none; static long mine; static float pending = -1;
    public static void Start() => new Thread(() =>
    {
        try { en = (IMMDeviceEnumerator)new MMDeviceEnumerator(); } catch (Exception e) { Log.Write("sound: " + e.Message); return; }
        while (true) { if (q.TryTake(out var a, Lean.Away ? 3000 : 700)) try { a(); } catch (Exception e) { Log.Write("sound: " + e.Message); } else try { Poll(); } catch { vol = null; DeviceId = null; } }
    }) { IsBackground = true, Name = "sound" }.Start();
    static void Poll()
    {
        if (en.GetDefaultAudioEndpoint(0, 1, out var d) != 0) return; d.GetId(out var id);
        if (id != DeviceId || vol == null) { var g = typeof(IAudioEndpointVolume).GUID; if (d.Activate(ref g, 23, 0, out var o) != 0) return; vol = (IAudioEndpointVolume)o; DeviceId = id; Device = NameOf(d); }
        Marshal.ReleaseComObject(d); vol.GetMasterVolumeLevelScalar(out var v); vol.GetMute(out var m);
        if (Environment.TickCount64 - mine > 500 && (Math.Abs(v - Level) > .004f || m != Muted)) { Level = v; Muted = m; Ui.Post(App.RedrawAll); }
    }
    /// <summary>A volume key was just pressed: look at once instead of at the next regular check.</summary>
    public static void Soon() { if (en != null && q.Count < 2) q.Add(() => { Thread.Sleep(30); Poll(); }); }
    public static bool Ready => vol != null;
    /// <summary>A volume key: one step of two, up or down, just like Windows. Nought is the mute key.</summary>
    public static void Step(int dir) => q.Add(() =>
    {
        if (vol == null) Poll(); if (vol == null) return; vol.GetMasterVolumeLevelScalar(out var v); vol.GetMute(out var m); mine = Environment.TickCount64;
        if (dir == 0) vol.SetMute(m = !m, ref none); else { v = Math.Clamp((MathF.Round(v * 50) + dir) / 50, 0, 1); vol.SetMasterVolumeLevelScalar(v, ref none); if (m && dir > 0) vol.SetMute(m = false, ref none); }
        Level = v; Muted = m; Ui.Post(() => { App.RedrawAll(); App.Island?.ShowVolume(); });
    });
    static PROPERTYKEY nameKey = new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
    static string NameOf(IMMDevice d) { if (d.OpenPropertyStore(0, out var s) != 0) return "Speakers"; s.GetValue(ref nameKey, out var v); var r = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : "Speakers"; N.PropVariantClear(ref v); Marshal.ReleaseComObject(s); return r; }
    public static void Set(float v)
    {
        Level = Math.Clamp(v, 0, 1); mine = Environment.TickCount64; if (Muted && Level > 0) Mute(false);
        bool idle = pending < 0; pending = Level; if (idle) q.Add(() => { var p = pending; pending = -1; vol?.SetMasterVolumeLevelScalar(p, ref none); });
    }
    public static void Mute(bool m) { Muted = m; mine = Environment.TickCount64; q.Add(() => vol?.SetMute(m, ref none)); App.RedrawAll(); }
    public static void List() => q.Add(() =>
    {
        var l = new List<(string, string)>(); if (en.EnumAudioEndpoints(0, 1, out var c) != 0) return; c.GetCount(out int n);
        for (int i = 0; i < n; i++) if (c.Item(i, out var d) == 0) { d.GetId(out var id); l.Add((id, NameOf(d))); Marshal.ReleaseComObject(d); }
        Outputs = l; Ui.Post(App.RedrawAll);
    });
    public static void Use(string id) => q.Add(() => { var p = (IPolicyConfig)new PolicyConfig(); for (int r = 0; r < 3; r++) p.SetDefaultEndpoint(id, r); Marshal.ReleaseComObject(p); Poll(); Ui.Post(App.RedrawAll); });
}

// ---------- screen brightness (works on monitors that allow it over the cable, and laptops' own screens) ----------

public static class Brightness
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PM { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string s; }
    [DllImport("dxva2")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
    [DllImport("dxva2", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] PM[] a);
    [DllImport("dxva2")] static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
    [DllImport("dxva2")] static extern bool SetMonitorBrightness(IntPtr h, uint v);
    public static float Level = .7f; public static bool Works = true; static bool panel; static IntPtr mon; static uint lo, hi = 100; static float want = -1; static readonly AutoResetEvent go = new(false); static bool read;
    public static void Start() { new Thread(Run) { IsBackground = true, Name = "brightness" }.Start(); if (LaptopScreen.Laptop) LaptopScreen.Listen(); }
    static void Run()
    {
        while (true)
        {
            go.WaitOne();
            try
            {
                if (mon == 0) { var m = N.MonitorFromPoint(new POINT { X = 5, Y = 5 }, 1); if (GetNumberOfPhysicalMonitorsFromHMONITOR(m, out uint n) && n > 0) { var a = new PM[n]; GetPhysicalMonitorsFromHMONITOR(m, n, a); mon = a[0].h; } }
                if (read) { read = false; bool ok = false; for (int t = 0; t < 3 && !ok; t++) { ok = GetMonitorBrightness(mon, out lo, out uint c, out hi) && hi > lo; if (ok) Level = (c - lo) / (float)(hi - lo); } panel = false; if (!ok && LaptopScreen.Read() is >= 0 and var b) { ok = panel = true; Level = b / 100f; } Works = ok; Ui.Post(App.RedrawAll); }
                while (want >= 0 && Works) { float w = want; want = -1; if (panel) LaptopScreen.Set(w); else SetMonitorBrightness(mon, lo + (uint)(w * (hi - lo) + .5f)); Thread.Sleep(45); }
            }
            catch (Exception e) { Log.Write("brightness: " + e.Message); Works = false; }
        }
    }
    /// <summary>The brightness keys were used.</summary>
    internal static void Heard(int b) { if (panel) { if (Environment.TickCount64 - set < 700) return; Level = b / 100f; } Ui.Post(() => { App.RedrawAll(); App.Island?.ShowBrightness(b / 100f); }); }
    static long set;
    public static void Read() { read = true; go.Set(); }
    public static void Set(float v) { Level = Math.Clamp(v, 0, 1); want = Level; set = Environment.TickCount64; go.Set(); }
}

/// <summary>A laptop's own screen doesn't answer over a cable like other monitors do. Windows dims it itself, and this asks Windows to.</summary>
public static class LaptopScreen
{
    // for trying it on a PC without a battery: FLIPSIDE_BATTERY=64 or 64+ for one that's charging
    static readonly string pretend = Environment.GetEnvironmentVariable("FLIPSIDE_BATTERY"); public static int Charge { get; private set; } = -1; public static bool Charging { get; private set; }
    /// <summary>Reads the battery now and then, and draws the bar again if it says something else. Charge is 0 to 100, or -1 on a PC without one.</summary>
    public static void Watch() { Look(); Ui.Every(5000, Look); }
    static void Look()
    {
        int c = -1; bool on = false; if (pretend != null) { on = pretend.EndsWith('+'); c = int.TryParse(pretend.TrimEnd('+'), out int v) ? Math.Clamp(v, 0, 100) : -1; } else if (GetSystemPowerStatus(out var p) && p.flag != 255 && (p.flag & 128) == 0 && p.percent <= 100) { c = p.percent; on = p.ac == 1; }
        if (c == Charge && on == Charging) return; (Charge, Charging) = (c, on); foreach (var b in App.Bars) b.Dirty = true;
    }
    [StructLayout(LayoutKind.Sequential)] struct POWER { public byte ac, flag, percent, saver; public int left, full; } [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out POWER p);
    public static bool Laptop => GetSystemPowerStatus(out var p) && p.flag != 255 && (p.flag & 128) == 0; static bool told;
    static dynamic Open() { dynamic l = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator")); return l.ConnectServer(".", @"root\WMI"); }
    /// <summary>From 0 to 100, or -1 if there is no such screen.</summary>
    public static int Read()
    {
        try { foreach (dynamic o in Open().ExecQuery("SELECT * FROM WmiMonitorBrightness WHERE Active=TRUE")) if (o != null) return Convert.ToInt32((object)o.Properties_.Item("CurrentBrightness").Value); }
        catch (Exception e) { if (!told) Log.Write("no laptop screen: " + e.Message.Trim()); told = true; } return -1;
    }
    public static void Set(float v) { foreach (dynamic o in Open().ExecQuery("SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE")) if (o != null) o.ExecMethod_("WmiSetBrightness", Ask(o, v)); }
    static dynamic Ask(dynamic o, float v) { dynamic q = o.Methods_.Item("WmiSetBrightness").InParameters.SpawnInstance_(); q.Properties_.Item("Timeout").Value = 0; q.Properties_.Item("Brightness").Value = (int)MathF.Round(Math.Clamp(v, 0, 1) * 100); return q; }
    /// <summary>For testing on a PC without such a screen: fills in the request without sending it.</summary>
    public static string Try() { dynamic q = Ask(Open().Get("WmiMonitorBrightnessMethods"), .37f); return $"brightness {q.Properties_.Item("Brightness").Value}, timeout {q.Properties_.Item("Timeout").Value}, now {Read()}, laptop {Laptop}"; }
    public static void Listen() => new Thread(() =>
    {
        try { Thread.Sleep(6000); if (Read() < 0) return; dynamic s = Open().ExecNotificationQuery("SELECT * FROM WmiMonitorBrightnessEvent"); while (true) Brightness.Heard(Convert.ToInt32((object)s.NextEvent(-1).Properties_.Item("Brightness").Value)); }
        catch (Exception e) { Log.Write("brightness keys: " + e.Message.Trim()); }
    }) { IsBackground = true, Name = "brightness keys" }.Start();
}

// ---------- what's playing ----------

public static class Media
{
    public static string Title, Artist, AppId; public static bool Playing, Any; public static ID2D1Bitmap1 Art; public static string Album; /* the liveliest colour of the cover, for the visualizers */ public static volatile int Tone = Plain; const int Plain = 0x8FB4D9; static GlobalSystemMediaTransportControlsSessionManager mgr; static GlobalSystemMediaTransportControlsSession cur; static string artFor;
    public static async void Start()
    {
        try { mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); mgr.CurrentSessionChanged += (_, _) => Hook(); mgr.SessionsChanged += (_, _) => Hook(); Hook(); }
        catch (Exception e) { Log.Write("media: " + e.Message); }
    }
    static void Hook()
    {
        try
        {
            var s = mgr.GetCurrentSession(); cur = s; if (s == null) { Any = Playing = false; Title = Artist = null; Ui.Post(App.RedrawAll); return; }
            s.MediaPropertiesChanged += async (x, _) => { if (x == cur || x.SourceAppUserModelId == cur?.SourceAppUserModelId) await Load(x); }; s.PlaybackInfoChanged += (x, _) => { if (x.SourceAppUserModelId == cur?.SourceAppUserModelId) State(x); };
            State(s); _ = Load(s);
        }
        catch (Exception e) { Log.Write("media: " + e.Message); }
    }
    static void State(GlobalSystemMediaTransportControlsSession s) { try { Playing = s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; } catch { } Ui.Post(App.RedrawAll); }
    static async Task Load(GlobalSystemMediaTransportControlsSession s)
    {
        try
        {
            var p = await s.TryGetMediaPropertiesAsync(); if (p == null) return; Title = p.Title; Album = p.AlbumTitle; Artist = string.IsNullOrEmpty(p.Artist) ? p.AlbumArtist : p.Artist; AppId = s.SourceAppUserModelId; Any = !string.IsNullOrEmpty(Title); Ui.Post(App.RedrawAll);
            var key = Title + "|" + Artist; if (p.Thumbnail == null) { if (key != artFor) { artFor = key; Tone = Plain; SetArt(null); } return; }
            using var st = await p.Thumbnail.OpenReadAsync(); using var ms = new MemoryStream(); await st.AsStreamForRead().CopyToAsync(ms); if (ms.Length == 0) return; ms.Position = 0;
            artFor = key; Cover(Pictures.Read(ms, true, 640));
        }
        catch (Exception e) { Log.Write("media art: " + e.Message); }
    }
    /// <summary>Makes a picture the cover of the song, cut square.</summary>
    public static void Cover(BitmapSource f)
    {
            int side = Math.Min(f.PixelWidth, f.PixelHeight);
            BitmapSource c = new CroppedBitmap(f, new System.Windows.Int32Rect((f.PixelWidth - side) / 2, (f.PixelHeight - side) / 2, side, side)); if (side > 640) c = new TransformedBitmap(c, new ScaleTransform(640.0 / side, 640.0 / side));
            c = new FormatConvertedBitmap(c, PixelFormats.Pbgra32, null, 0); var px = new byte[c.PixelWidth * c.PixelHeight * 4]; c.CopyPixels(px, c.PixelWidth * 4, 0); Cover((px, c.PixelWidth, c.PixelHeight));
    }
    public static void Cover((byte[] px, int w, int h) c) { Tone = Lively(c.px); lock (Gpu.Lock) SetArt(Icons.Upload(c.px, c.w, c.h)); }
    /// <summary>The colour that stands out most in a picture, made light enough to glow on a dark background. Black and white covers give a soft white.</summary>
    static int Lively(byte[] px)
    {
        var sum = new double[12, 4]; for (int i = 0; i + 3 < px.Length; i += 4 * 37)
        {
            double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0, hi = Math.Max(r, Math.Max(g, b)), lo = Math.Min(r, Math.Min(g, b)), d = hi - lo; if (hi < .15 || d < .12) continue;
            double h = hi == r ? ((g - b) / d + 6) % 6 : hi == g ? (b - r) / d + 2 : (r - g) / d + 4; int k = (int)(h * 2) % 12; double w = d * d / hi * hi; sum[k, 0] += w; sum[k, 1] += r * w; sum[k, 2] += g * w; sum[k, 3] += b * w;
        }
        int best = 0; for (int k = 1; k < 12; k++) if (sum[k, 0] > sum[best, 0]) best = k; if (sum[best, 0] < px.Length / 148 * .004) return 0xE8E6E1;
        double R = sum[best, 1] / sum[best, 0], G = sum[best, 2] / sum[best, 0], B = sum[best, 3] / sum[best, 0], up = .92 / Math.Max(R, Math.Max(G, B)); return (int)(R * up * 255) << 16 | (int)(G * up * 255) << 8 | (int)(B * up * 255);
    }
    /// <summary>How far into the song it is, and how long it is, in seconds. Players only say so now and then, so the time since is added on.</summary>
    public static (double at, double len) Where()
    {
        if (Pretend is { } q) return q; var s = cur; if (s == null) return (0, 0);
        try { var t = s.GetTimelineProperties(); if (t == null) return (0, 0); double len = (t.EndTime - t.StartTime).TotalSeconds, at = (t.Position - t.StartTime).TotalSeconds; if (len <= 0) return (0, 0); if (Playing && t.LastUpdatedTime.Year > 2000) at += Math.Clamp((DateTimeOffset.UtcNow - t.LastUpdatedTime).TotalSeconds, 0, len); return (Math.Clamp(at, 0, len), len); } catch { return (0, 0); }
    }
    public static (double at, double len)? Pretend; // only for the film and the test script
    public static void Seek(double at) { try { var s = cur; if (s != null) _ = s.TryChangePlaybackPositionAsync((long)(at * TimeSpan.TicksPerSecond)); } catch (Exception e) { Log.Write("media: " + e.Message); } }
    static void SetArt(ID2D1Bitmap1 b) { lock (Gpu.Lock) { var o = Art; Art = b; o?.Dispose(); } Ui.Post(App.RedrawAll); }
    static async void Do(Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> f) { try { if (cur != null) await f(cur); } catch (Exception e) { Log.Write("media: " + e.Message); } }
    public static void Toggle() { if (cur == null) { N.Keys(0xB3); return; } Playing = !Playing; Do(s => s.TryTogglePlayPauseAsync()); }
    public static void Next() => Do(s => s.TrySkipNextAsync()); public static void Prev() => Do(s => s.TrySkipPreviousAsync());
}

// ---------- Bluetooth and network ----------

public static class Radios
{
    public static bool HasBt, BtOn; public static List<(string name, bool on, string icon)> Devices = new(); static Radio bt;
    public static string Net = "Not connected", NetKind = "Network"; public static bool NetOn, NetWifi;
    public static async void Start()
    {
        ReadNet(); NetworkInformation.NetworkStatusChanged += _ => ReadNet();
        try { await Radio.RequestAccessAsync(); bt = (await Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == RadioKind.Bluetooth); HasBt = bt != null; if (bt != null) { BtOn = bt.State == RadioState.On; bt.StateChanged += (r, _) => { BtOn = r.State == RadioState.On; Ui.Post(App.RedrawAll); }; } }
        catch (Exception e) { Log.Write("bluetooth: " + e.Message); }
        Ui.Post(App.RedrawAll);
    }
    static void ReadNet()
    {
        try
        {
            var p = NetworkInformation.GetInternetConnectionProfile(); NetOn = p != null; NetWifi = p?.IsWlanConnectionProfile == true; NetKind = NetWifi ? "Wi-Fi" : p == null ? "Network" : "Ethernet"; Net = p == null ? "Not connected" : NetWifi ? p.ProfileName : "Connected";
        }
        catch (Exception e) { Log.Write("network: " + e.Message); }
        Ui.Post(App.RedrawAll);
    }
    public static async void Toggle() { if (bt == null) return; bool on = !BtOn; BtOn = on; App.RedrawAll(); try { await bt.SetStateAsync(on ? RadioState.On : RadioState.Off); BtOn = bt.State == RadioState.On; } catch (Exception e) { Log.Write("bluetooth: " + e.Message); BtOn = !on; } Ui.Post(App.RedrawAll); if (BtOn) List(); }
    public static async void List()
    {
        try
        {
            var l = new List<(string, bool, string)>();
            foreach (var d in await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true))) { using var b = await BluetoothDevice.FromIdAsync(d.Id); l.Add((d.Name, b?.ConnectionStatus == BluetoothConnectionStatus.Connected, Glyph(d.Name, b?.ClassOfDevice?.MajorClass))); }
            foreach (var d in await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true))) { if (l.Any(x => x.Item1 == d.Name)) continue; using var b = await BluetoothLEDevice.FromIdAsync(d.Id); l.Add((d.Name, b?.ConnectionStatus == BluetoothConnectionStatus.Connected, Glyph(d.Name, null))); }
            Devices = l.OrderByDescending(x => x.Item2).ThenBy(x => x.Item1).ToList();
        }
        catch (Exception e) { Log.Write("bluetooth list: " + e.Message); }
        Ui.Post(App.RedrawAll);
    }
    static string Glyph(string n, BluetoothMajorClass? c) { n = n.ToLowerInvariant(); if (c == BluetoothMajorClass.AudioVideo || n.Contains("pod") || n.Contains("bud") || n.Contains("head")) return "\uE7F6"; if (c == BluetoothMajorClass.Phone || n.Contains("phone") || n.Contains("galaxy")) return "\uE8EA"; if (n.Contains("controller") || n.Contains("xbox") || n.Contains("dual")) return "\uE7FC"; if (n.Contains("mouse")) return "\uE962"; if (n.Contains("keyboard")) return "\uE765"; return "\uE702"; }
}

// ---------- one-shot actions ----------

public static class Actions
{
    const string NL = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";
    public static bool NightOn { get { try { using var k = Registry.CurrentUser.OpenSubKey(NL); return k?.GetValue("Data") is byte[] d && d.Length > 18 && d[18] == 0x15; } catch { return false; } } }
    /// <summary>Night light has no official switch, so this edits its saved state only when the data looks exactly as expected; otherwise it opens the settings page.</summary>
    public static void NightLight()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(NL, true); var d = k?.GetValue("Data") as byte[]; byte[] n = null;
            if (d is { Length: 43 } && d[18] == 0x15 && d[22] == 0 && d[23] == 0x10 && d[24] == 0) { n = new byte[41]; Array.Copy(d, 0, n, 0, 23); Array.Copy(d, 25, n, 23, 18); n[18] = 0x13; }
            else if (d is { Length: 41 } && d[18] == 0x13 && d[22] == 0) { n = new byte[43]; Array.Copy(d, 0, n, 0, 23); Array.Copy(d, 23, n, 25, 18); n[18] = 0x15; n[23] = 0x10; n[24] = 0; }
            if (n != null) { for (int i = 10; i < 15; i++) if (n[i] != 0xFF) { n[i]++; break; } k.SetValue("Data", n, RegistryValueKind.Binary); Ui.After(120, App.RedrawAll); return; }
        }
        catch (Exception e) { Log.Write("night light: " + e.Message); }
        N.Open("ms-settings:nightlight");
    }
    public static void TaskView() => N.Keys(0x5B, 0x09); public static void Project() => N.Keys(0x5B, 0x50); public static void Desktop() => N.Keys(0x5B, 0x44); public static void Notifications() => N.Keys(0x5B, Win.Ten ? 0x41 : 0x4E);
    public static void Record() => N.Keys(0x5B, 0x10, 0x52); public static void Screenshot() { Snap.Show(6000); N.Open("ms-screenclip:"); } public static void Lock() => App.LockNow(); public static void Sleep() => Task.Run(() => N.SetSuspendState(false, false, false));
    static void Ask(string q, Action yes) { var t = new Thread(() => { if (System.Windows.MessageBox.Show(q, "Flipside", System.Windows.MessageBoxButton.OKCancel, System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.Cancel, System.Windows.MessageBoxOptions.DefaultDesktopOnly) == System.Windows.MessageBoxResult.OK) yes(); }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
    public static void EmptyTrash() => Ask("Permanently delete everything in the Recycle Bin? You can't undo this.", () => N.SHEmptyRecycleBin(0, null, 1));
    public static void Restart() => Ask("Restart your PC now? Save your work first.", () => Process.Start(new ProcessStartInfo("shutdown", "/r /t 0") { CreateNoWindow = true }));
    public static void ShutDown() => Ask("Shut down your PC now? Save your work first.", () => Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { CreateNoWindow = true }));
}

// ---------- hiding the Windows taskbar, and always giving it back ----------

public static class Taskbar
{
    static bool hidden; static readonly int me = Environment.ProcessId;
    public static IEnumerable<IntPtr> Bars(bool all)
    {
        IntPtr h = 0; while ((h = N.FindWindowEx(0, h, "Shell_TrayWnd", null)) != 0) { N.GetWindowThreadProcessId(h, out uint p); if (p != me) yield return h; }
        if (all) { h = 0; while ((h = N.FindWindowEx(0, h, "Shell_SecondaryTrayWnd", null)) != 0) yield return h; }
    }
    public static IntPtr Real => Bars(false).FirstOrDefault();
    static uint oldState = 99;
    public static void Update()
    {
        if (Config.I.HideTaskbar)
        {
            if (!hidden)
            {
                var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = Real }; oldState = (uint)Tray.AppBar(4, ref d); if (Config.I.TaskbarWas >= 0) oldState = (uint)Config.I.TaskbarWas; else { Config.I.TaskbarWas = (int)oldState; Config.Save(); } // still written down means the PC went off before it could be put back, so what Windows says now is ours, not theirs
                if ((Tray.AppBar(4, ref d) & 1) == 0) { d.lParam = 1; Tray.AppBar(10, ref d); } // auto-hide frees the space the taskbar was using
                hidden = true;
            }
            foreach (var h in Bars(false)) if (N.IsWindowVisible(h)) N.ShowWindow(h, 0);
            foreach (var h in Bars(true).Except(Bars(false))) { bool vis = N.IsWindowVisible(h); bool hide = Config.I.HideAllTaskbars || Config.I.AllScreens && Config.I.DockOn; if (hide && vis) N.ShowWindow(h, 0); else if (!hide && !vis) N.ShowWindow(h, 8); }
        }
        else if (hidden) Restore(oldState);
    }
    public static uint OldState => oldState == 99 ? 1 : oldState;
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public static void Restore(uint state)
    {
        hidden = false; foreach (var h in Bars(true)) N.ShowWindow(h, 8);
        if (Config.I.TaskbarWas >= 0) state = (uint)Config.I.TaskbarWas; if (Real == 0) return; // Windows is closing: it stays written down for next time
        if ((state & 1) == 0) { var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = Real, lParam = (IntPtr)state }; Tray.AppBar(10, ref d); }
        if (Config.I.TaskbarWas >= 0) { Config.I.TaskbarWas = -1; Config.Save(); }
    }
}

// ---------- other programs' tray icons ----------

public class TrayIcon { public IntPtr Hwnd; public uint Id, Msg, Version; public Guid Guid; public IntPtr Icon; public string Tip = ""; public bool Hidden; public ID2D1Bitmap1 Bmp; public byte[] Px; }

/// <summary>
/// Programs send their tray icons to whichever window is named like the taskbar. Flipside listens there,
/// keeps a copy to show in the top bar, and passes every message on to Windows unchanged.
/// </summary>
public static class Tray
{
    public static readonly List<TrayIcon> Icons_ = new(); static IntPtr host; static readonly N.WndProc proc = Proc;
    public static void Start()
    {
        if (host != 0 || !Config.I.TrayIcons) return;
        var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = N.GetModuleHandle(null), lpszClassName = "Shell_TrayWnd" }; N.RegisterClassEx(ref wc);
        host = N.CreateWindowEx(0x88, "Shell_TrayWnd", "", 0x80000000 | 0x04000000, 0, 0, 0, 0, 0, 0, N.GetModuleHandle(null), 0);
        N.ChangeWindowMessageFilterEx(host, 0x4A, 1, 0); Top(); N.SendNotifyMessage(new IntPtr(0xFFFF), N.RegisterWindowMessage("TaskbarCreated"), 0, 0);
        Ui.Every(1500, Top); Ui.Every(3000, () => { if (Icons_.RemoveAll(i => !N.IsWindow(i.Hwnd)) > 0) Redraw(); });
    }
    /// <summary>Some programs animate their tray icon non-stop, so only redraw when the icons are showing.</summary>
    static bool soon; static void Redraw() { if (!Config.I.TrayOpen || App.Bar == null || soon) return; soon = true; Ui.After(350, () => { soon = false; foreach (var b in App.Bars) b.Dirty = true; }); }
    static void Top() { if (host != 0 && N.FindWindow("Shell_TrayWnd", null) != host) N.SetWindowPos(host, N.TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE); }
    /// <summary>Taskbar requests have to reach the real taskbar, so the stand-in steps behind it for a moment.</summary>
    public static IntPtr AppBar(uint m, ref APPBARDATA d)
    {
        if (host != 0) N.SetWindowPos(host, (IntPtr)1, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE);
        try { return N.SHAppBarMessage(m, ref d); } finally { Top(); }
    }
    public static void Stop() { if (host != 0) { N.DestroyWindow(host); host = 0; } }

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        if (m == 0x4A)
        {
            try { var cd = Marshal.PtrToStructure<COPYDATASTRUCT>(l); if ((long)cd.dwData == 1) Read(cd); } catch (Exception e) { Log.Write("tray: " + e.Message); }
            var real = Taskbar.Real; if (real != 0) { N.SendMessageTimeout(real, m, w, l, 2, 1500, out var r); return r; } return 0;
        }
        if (m is >= 0x400 and < 0xC000 or >= 0xC000) { var real = Taskbar.Real; if (real != 0) return N.SendMessageTimeout(real, m, w, l, 2, 1500, out var r) != 0 ? r : 0; }
        return N.DefWindowProc(h, m, w, l);
    }
    static void Read(COPYDATASTRUCT cd)
    {
        // Layout Windows uses here: signature, action, then a 32-bit NOTIFYICONDATA
        IntPtr p = cd.lpData; int I(int o) => o + 4 <= cd.cbData ? Marshal.ReadInt32(p, o) : 0; if (I(0) != 0x34753423) return; int act = I(4); const int D = 8;
        var hwnd = (IntPtr)(uint)I(D + 4); uint id = (uint)I(D + 8), flags = (uint)I(D + 12), msg = (uint)I(D + 16); var icon = (IntPtr)(uint)I(D + 20);
        string tip = (flags & 4) != 0 ? Marshal.PtrToStringUni(p + D + 24, 128).Split('\0')[0] : null; uint state = (uint)I(D + 280), mask = (uint)I(D + 284), ver = (uint)I(D + 800);
        Guid g = default; if ((flags & 0x20) != 0 && cd.cbData >= D + 956) g = Marshal.PtrToStructure<Guid>(p + D + 936);
        var it = Icons_.Find(i => g != default && i.Guid == g || i.Hwnd == hwnd && i.Id == id);
        if (act == 2) { if (it != null) { Icons_.Remove(it); Redraw(); } return; }
        if (it == null) { if (act != 0 && act != 1) return; it = new TrayIcon(); Icons_.Add(it); }
        it.Hwnd = hwnd; it.Id = id; if (g != default) it.Guid = g; if (act == 4) { it.Version = ver; return; }
        bool changed = false, was = it.Hidden; if ((flags & 1) != 0) it.Msg = msg; if (tip != null) it.Tip = tip; if ((flags & 8) != 0 && (mask & 1) != 0) it.Hidden = (state & 1) != 0;
        if ((flags & 2) != 0 && icon != 0) { var px = Icons.FromHIcon(icon, 32); if (px != null && (it.Px == null || !px.AsSpan().SequenceEqual(it.Px))) lock (Gpu.Lock) { it.Px = px; changed = true; var o = it.Bmp; it.Bmp = Icons.Upload(px, 32, 32); o?.Dispose(); } }
        if (changed || it.Hidden != was) Redraw();
    }
    public static void Send(TrayIcon i, bool right, bool dbl, int x, int y)
    {
        N.GetWindowThreadProcessId(i.Hwnd, out uint pid); N.AllowSetForegroundWindow((int)pid);
        void M(uint m) { if (i.Version >= 4) N.PostMessage(i.Hwnd, i.Msg, (IntPtr)((y << 16) | (x & 0xFFFF)), (IntPtr)(((long)(ushort)i.Id << 16) | m)); else N.PostMessage(i.Hwnd, i.Msg, (IntPtr)i.Id, (IntPtr)m); }
        if (right) { M(0x204); M(0x205); if (i.Version >= 3) M(0x7B); } else { M(0x201); if (dbl) M(0x203); M(0x202); if (i.Version >= 3) M(0x400); }
    }
}
