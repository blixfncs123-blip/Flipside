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
        ("silk", "Silk", 6), ("snow", "First snow", 14), ("aurora", "Northern lights", 21), ("space", "Deep space", 30), ("sea", "Evening sea", 9), ("rain", "Rainy window", 17),
    };
    /// <summary>Why the last choice didn't play, or null.</summary>
    public static volatile string Problem; public static volatile bool Playing;

    static Thread thread; static volatile int version; static volatile bool stop; static readonly AutoResetEvent kick = new(false); static bool quietedWE;

    /// <summary>Shows what the settings say. Safe to call from any thread, any number of times.</summary>
    public static void Apply()
    {
        if (Film.On) return; Problem = null; version++; kick.Set();
        if (string.IsNullOrEmpty(Config.I.Wallpaper)) { if (quietedWE) { quietedWE = false; Steam("play"); } return; }
        if (!quietedWE && SteamRunning) { quietedWE = true; Steam("stop"); }   // two moving wallpapers at once would only waste power
        if (thread == null) { stop = false; thread = new Thread(Loop) { IsBackground = true, Name = "wallpaper", Priority = ThreadPriority.BelowNormal }; thread.SetApartmentState(ApartmentState.MTA); thread.Start(); }
    }
    public static void Stop()
    {
        stop = true; kick.Set(); try { thread?.Join(1500); } catch { } thread = null; if (quietedWE) { quietedWE = false; Steam("play"); }
    }
    /// <summary>For the guard process: wakes Wallpaper Engine again if Flipside died while standing in for it.</summary>
    public static void GiveBack() { if (!string.IsNullOrEmpty(Config.I.Wallpaper) && SteamRunning) Steam("play"); }
    public static string Stats() => string.Join(" | ", screens.Select(s => $"{s.R.W}x{s.R.H} at {s.R.L}: {s.Drawn} pictures{(s.Hidden ? ", paused" : "")}"));
    public static void Choose(string w) { Config.I.Wallpaper = w; Config.Save(); Apply(); }

    // ---------- the wallpapers people already have in Wallpaper Engine ----------

    public record SteamItem(string Title, string Project, string Preview);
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
    static void Steam(string cmd, params string[] more)
    {
        try { var i = new ProcessStartInfo(Engine) { UseShellExecute = false, CreateNoWindow = true }; i.ArgumentList.Add("-control"); i.ArgumentList.Add(cmd); foreach (var m in more) i.ArgumentList.Add(m); if (Engine != null) Process.Start(i)?.Dispose(); }
        catch (Exception e) { Log.Write("wallpaper engine: " + e.Message); }
    }
    /// <summary>Everything in the user's own Wallpaper Engine library, without anything marked as adult.</summary>
    public static List<SteamItem> SteamItems()
    {
        var l = new List<SteamItem>(); if (Engine == null) return l; var home = Path.GetDirectoryName(Engine); var apps = Path.GetFullPath(Path.Combine(home, "..", ".."));
        foreach (var root in new[] { Path.Combine(home, "projects", "myprojects"), Path.Combine(apps, "workshop", "content", "431960") })
        {
            if (!Directory.Exists(root)) continue;
            foreach (var d in Directory.GetDirectories(root)) try
                {
                    var f = Path.Combine(d, "project.json"); if (!File.Exists(f)) continue; using var j = JsonDocument.Parse(File.ReadAllText(f), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); var r = j.RootElement;
                    string S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                    if (S("file") == null || S("contentrating") is string c && !c.Equals("Everyone", StringComparison.OrdinalIgnoreCase)) continue;
                    if (r.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Array && t.EnumerateArray().Any(x => x.ToString() is "Mature" or "Questionable" or "NSFW")) continue;
                    var pic = S("preview") is string pv ? Path.Combine(d, pv) : null; l.Add(new SteamItem(S("title") ?? Path.GetFileName(d), f, pic != null && File.Exists(pic) ? pic : null));
                }
                catch (Exception e) { Log.Write("wallpaper " + d + ": " + e.Message); }
        }
        return l.OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    /// <summary>Asks Wallpaper Engine itself to show one of its wallpapers.</summary>
    public static void OpenSteam(SteamItem s)
    {
        quietedWE = false; Config.I.Wallpaper = ""; Config.Save(); Apply();
        Task.Run(() =>
        {
            if (!SteamRunning) { N.Open(Engine); for (int i = 0; i < 40 && !SteamRunning; i++) Thread.Sleep(150); Thread.Sleep(2500); }
            Steam("play"); Thread.Sleep(250); Steam("openWallpaper", "-file", s.Project);
        });
    }

    // ---------- windows behind the icons ----------

    sealed class Screen { public IntPtr H; public RECT R; public IDXGISwapChain1 Sc; public ID3D11RenderTargetView Rtv; public int W, Hh, Drawn; public bool Hidden; }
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
    static void DropWindows() { foreach (var s in screens) { s.Rtv?.Dispose(); s.Sc?.Dispose(); if (s.H != 0) N.DestroyWindow(s.H); } screens.Clear(); ctx?.ClearState(); ctx?.Flush(); }

    /// <summary>True when a maximised or full-screen window hides this whole screen, so there is nothing to draw for.</summary>
    static bool Buried(RECT m)
    {
        bool hit = false; var work = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() }; N.GetMonitorInfo(N.MonitorFromPoint(new POINT { X = m.L + 5, Y = m.T + 5 }, 2), ref work); var w = work.rcWork;
        N.EnumWindows((h, _) =>
        {
            if (!N.IsWindowVisible(h) || N.IsIconic(h)) return true; long ex = (long)N.GetWindowLongPtr(h, -20); if ((ex & 0x80020) != 0 || N.Cloaked(h)) return true;
            var c = N.Class(h); if (c is "Progman" or "WorkerW" || c.StartsWith("Flipside")) return true; var r = N.Frame(h); if (r.L <= w.L + 2 && r.T <= w.T + 2 && r.R >= w.R - 2 && r.B >= w.B - 2) { hit = true; return false; } return true;
        }, 0); return hit;
    }
    static bool Saving() { var b = new byte[12]; return GetSystemPowerStatus(b) && b[3] == 1; }

    // ---------- the thread ----------

    [StructLayout(LayoutKind.Sequential)] struct CB { public Vector4 A, B; } // seconds, shape of the screen, width, height | fade, video width, video height, -
    static void Loop()
    {
        int seen = -1; ID3D11PixelShader ps = null; Movie film = null; double clock = 0, shown = 0; long last = Stopwatch.GetTimestamp(), look = 0; string now = null; var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = N.GetModuleHandle(null), lpszClassName = Cls }; N.RegisterClassEx(ref wc);
        void Clear() { film?.Dispose(); film = null; ps?.Dispose(); ps = null; DropWindows(); now = null; Playing = false; }
        while (!stop)
        {
            try
            {
                while (N.PeekMessage(out var m, 0, 0, 0, 1)) { N.TranslateMessage(ref m); N.DispatchMessage(ref m); }
                if (seen != version)
                {
                    seen = version; var want = Config.I.Wallpaper ?? "";
                    if (want != now)
                    {
                        Clear(); if (want.Length == 0) continue; if (dev == null) Device();
                        if (want.StartsWith("video:")) { film = new Movie(want[6..]); ps = dev.CreatePixelShader(Gpu.Shader("play", "ps_5_0", Art)); }
                        else { var id = want.Replace("own:", ""); if (!Own.Any(x => x.id == id)) throw new Exception("no wallpaper called " + id); ps = dev.CreatePixelShader(Gpu.Shader(id, "ps_5_0", Art)); }
                        MakeWindows(film != null); now = want; shown = 0; clock = 5; look = 0; bool open = false; Log.Write("wallpaper " + (film != null ? "video" : want) + $" on {screens.Count} screens"); _ = open; first = true;
                    }
                }
                if (now == null) { kick.WaitOne(1000); continue; }
                long t = Environment.TickCount64;
                if (t > look)
                {
                    look = t + 500; if (!N.IsWindow(parent) || screens.Any(s => !N.IsWindow(s.H))) { Log.Write("desktop restarted, putting the wallpaper back"); DropWindows(); Thread.Sleep(1500); MakeWindows(film != null); first = true; }
                    bool save = Saving(); foreach (var s in screens) s.Hidden = save || Buried(s.R); bool any = screens.Any(s => !s.Hidden); film?.Run(any); Playing = any;
                }
                if (film?.Failed != null) { Problem = film.Failed; Log.Write("wallpaper video: " + film.Failed); Clear(); if (quietedWE) { quietedWE = false; Steam("play"); } continue; }
                long n0 = Stopwatch.GetTimestamp(); double dt = Math.Min(.1, (n0 - last) / (double)Stopwatch.Frequency); last = n0;
                if (!first && screens.All(s => s.Hidden)) { kick.WaitOne(250); continue; }
                clock += dt; bool fresh = film == null || film.Next(); if (film != null && !film.Ready) { kick.WaitOne(15); continue; }
                if (fresh || first)
                {
                    shown += dt; foreach (var s in screens) if (!s.Hidden || first) Draw(s, ps, film, (float)clock, 1);
                    if (first) { first = false; ShowWindows(); }
                }
                int left = (film == null ? 33 : 12) - (int)((Stopwatch.GetTimestamp() - n0) * 1000 / Stopwatch.Frequency); if (left > 0) kick.WaitOne(left);
            }
            catch (Exception e)
            {
                Log.Write("wallpaper: " + e.Message); Problem = "This wallpaper couldn't be shown."; try { Clear(); } catch { } if (dev != null && dev.DeviceRemovedReason.Failure) { DropDevice(); seen = -1; } Thread.Sleep(500);
            }
        }
        try { Clear(); DropDevice(); } catch { }
    }
    static bool first;
    static void Device()
    {
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport, new[] { FeatureLevel.Level_11_0 }, out dev, out ctx).CheckError(); using (var mt = ctx.QueryInterface<ID3D11Multithread>()) mt.SetMultithreadProtected(true);
        using (var d = dev.QueryInterface<IDXGIDevice1>()) { d.SetMaximumFrameLatency(1); using var a = d.GetAdapter(); fac = a.GetParent<IDXGIFactory2>(); }
        vs = dev.CreateVertexShader(Gpu.Shader("full", "vs_5_0", Art)); cb = dev.CreateBuffer((uint)Marshal.SizeOf<CB>(), BindFlags.ConstantBuffer);
        samp = dev.CreateSamplerState(new SamplerDescription { Filter = Filter.MinMagMipLinear, AddressU = TextureAddressMode.Clamp, AddressV = TextureAddressMode.Clamp, AddressW = TextureAddressMode.Clamp, MaxLOD = float.MaxValue, MaxAnisotropy = 1 });
    }
    static void DropDevice() { samp?.Dispose(); cb?.Dispose(); vs?.Dispose(); fac?.Dispose(); ctx?.Dispose(); dev?.Dispose(); dev = null; ctx = null; }

    static unsafe void Paint(ID3D11DeviceContext c, ID3D11RenderTargetView rtv, int w, int h, ID3D11VertexShader v, ID3D11PixelShader p, ID3D11Buffer b, ID3D11SamplerState sm, ID3D11ShaderResourceView tex, in CB k)
    {
        fixed (CB* q = &k) c.UpdateSubresource(b, 0, null, (IntPtr)q, 0, 0); c.OMSetRenderTargets(rtv); c.OMSetBlendState(null); c.RSSetViewport(0, 0, w, h); c.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip); c.IASetInputLayout(null);
        c.VSSetShader(v); c.PSSetShader(p); c.PSSetConstantBuffer(1, b); if (tex != null) { c.PSSetSampler(0, sm); c.PSSetShaderResource(0, tex); } c.Draw(4, 0); if (tex != null) c.PSSetShaderResource(0, null);
    }
    static void Draw(Screen s, ID3D11PixelShader ps, Movie f, float t, float fade)
    {
        s.Drawn++;
        Paint(ctx, s.Rtv, s.W, s.Hh, vs, ps, cb, samp, f?.Srv, new CB { A = new(t, s.W / (float)s.Hh, s.W, s.Hh), B = new(fade, f?.W ?? 1, f?.H ?? 1, 0) });
        if ((uint)s.Sc.Present(0, PresentFlags.None).Code == 0x087A0001) s.Hidden = true; // the screen is off or locked; looked at again in half a second
    }

    /// <summary>A still of one of the built-in wallpapers, for the picker.</summary>
    public static BitmapSource Still(string id, int w, int h)
    {
        lock (Gpu.Lock)
        {
            using var v = Gpu.Dev.CreateVertexShader(Gpu.Shader("full", "vs_5_0", Art)); using var p = Gpu.Dev.CreatePixelShader(Gpu.Shader(id, "ps_5_0", Art)); using var b = Gpu.Dev.CreateBuffer((uint)Marshal.SizeOf<CB>(), BindFlags.ConstantBuffer);
            using var t = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.RenderTarget)); using var r = Gpu.Dev.CreateRenderTargetView(t);
            Paint(Gpu.Ctx, r, w, h, v, p, b, null, null, new CB { A = new(Own.First(x => x.id == id).look, w / (float)h, w, h), B = new(1, 1, 1, 0) }); var px = Gpu.ReadBack(t, w, h); for (int i = 3; i < px.Length; i += 4) px[i] = 255;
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

    const string Art = @"
cbuffer W:register(b1){ float4 wa,wb; };
struct Q{ float4 pos:SV_Position; float2 uv:TEXCOORD0; };
Q full(uint id:SV_VertexID){ Q o; o.uv=float2(id&1,id>>1); o.pos=float4(o.uv.x*2-1,1-o.uv.y*2,0,1); return o; }
float h1(float n){ return frac(sin(n*127.1)*43758.5453); }
float h2(float2 p){ p=frac(p*float2(123.34,456.21)); p+=dot(p,p+45.32); return frac(p.x*p.y); }
float2 h22(float2 p){ float n=h2(p); return float2(n,h2(p+n+7.3)); }
float vn(float2 p){ float2 i=floor(p),f=frac(p); f=f*f*(3-2*f); return lerp(lerp(h2(i),h2(i+float2(1,0)),f.x),lerp(h2(i+float2(0,1)),h2(i+1),f.x),f.y); }
float fbm(float2 p){ float a=.5,s=0; [unroll] for(int i=0;i<5;i++){ s+=a*vn(p); p=float2(p.x*1.6-p.y*1.2,p.x*1.2+p.y*1.6)+3.1; a*=.5; } return s; }
float4 fin(float3 c,float2 px){ return float4(saturate(c*wb.x+(noise(px)-.5)/180.0),1); }
float2 mid(Q i){ return (i.uv-.5)*float2(wa.y,1); }  // y down, height 1
float stars(float2 p,float n,float t){ float2 g=p*n,c=floor(g),f=frac(g)-.5; float2 r=h22(c); float d=length(f-(r-.5)*.8); float b=h2(c+3.7); return step(.80,b)*smoothstep(.09,0,d)*(.45+.55*sin(t*(.6+r.x*1.8)+r.y*40))*(b-.8)*5; }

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

float ridge(float x,float s,float f){ return fbm(float2(x*f+s,s))*.62+abs(sin(x*f*.9+s))*.16; }
float pines(float2 p,float base,float s,float n,float hh){
  float a=0; [unroll] for(int k=-1;k<=1;k++){ float g=floor(p.x*n)+k; float r=h1(g+s); float x=(g+.5+(r-.5)*.7)/n; float H=hh*(.55+.7*h1(g*1.7+s)); float y=(base-p.y)/H; if(y>0&&y<1){ float saw=.55+.45*frac(-y*7); float w=H*.22*(1-y)*saw; a=max(a,smoothstep(w+1.5/wa.w,w,abs(p.x-x))); } }
  return max(a,smoothstep(-1/wa.w,1/wa.w,p.y-base-.004*sin(p.x*9+s)));
}
float4 snow(Q i):SV_Target{
  float2 p=mid(i); float t=wa.x; float y=i.uv.y; float3 c=lerp(float3(.035,.055,.13),float3(.30,.33,.50),pow(saturate(y*1.25),1.5)); c+=float3(.55,.36,.42)*exp(-abs(y-.62)*7)*.42;
  float2 m=p-float2(.38,-.27); float d=length(m); c+=float3(.75,.80,1)*(smoothstep(.052,.048,d)*(.86-.18*fbm(m*22+4))+.18*exp(-d*7)); c+=stars(p,26,t)*saturate(.55-y)*1.5;
  float f1=.02-ridge(p.x,3.1,1.1)*.34+.10; c=lerp(c,lerp(float3(.44,.47,.66),float3(.62,.62,.78),saturate(.5+(fbm(p*9+float2(p.y*7,0))-.5)*2.4)),smoothstep(0,2/wa.w,p.y-f1)*.62);
  float f2=.17-ridge(p.x,8.7,1.7)*.27+.06; float3 n2=lerp(float3(.20,.24,.42),float3(.42,.45,.64),saturate((fbm(p*13+2)-.35)*1.9)); c=lerp(c,n2,smoothstep(0,2/wa.w,p.y-f2)); c=lerp(c,float3(.40,.42,.60),smoothstep(.02,.26,p.y)*.45);
  float b1=.265+.018*sin(p.x*3.1+1); c=lerp(c,lerp(float3(.13,.17,.31),float3(.36,.40,.58),saturate((p.y-b1)*9)),pines(p,b1,2,30,.085));
  float b2=.345+.022*sin(p.x*2.3+4); c=lerp(c,lerp(float3(.055,.08,.17),float3(.50,.54,.72),saturate((p.y-b2)*8+step(b2,p.y)*.35)),pines(p,b2,9,15,.17));
  [loop] for(int k=0;k<6;k++){ float z=1-k*.13; float n=7+k*4.5; float2 g=p*n; g.y-=t*(.95-k*.02); g.x+=sin(t*.35+k*1.7+p.y*2.2)*.42+t*.10; float2 id=floor(g),f=frac(g)-.5; float2 r=h22(id+k*17); f-=(r-.5)*.62; float rr=.030+.055*r.y; float soft=k==0?.10:.035; c+=step(.42,h2(id+k*5.1))*smoothstep(rr+soft,rr*.3,length(f))*(k==0?.30:.62*z+.12); }
  return fin(c,i.pos.xy);
}

float4 aurora(Q i):SV_Target{
  float2 p=mid(i); float t=wa.x; float hor=.27; float2 q=p; bool w=p.y>hor; if(w){ q.y=hor-(p.y-hor)*2.9; q.x+=(vn(float2(p.x*14,p.y*90-t*.9))-.5)*.030*(1+(p.y-hor)*5); }
  float y=q.y+.5; float3 c=lerp(float3(.006,.012,.045),float3(.02,.075,.12),saturate(y*1.2)); c+=(stars(q,30,t)+stars(q+4,17,t*.8))*float3(.85,.92,1)*saturate(1.1-y);
  [loop] for(int k=0;k<34;k++){ float s=k/34.0; float yy=-.30+s*.02; float x=q.x*(1.15+.25*s)+.22*s; float cur=fbm(float2(x*1.35+t*.030+s*.42,t*.036+s*.25)); float line0=.10-cur*.62+s*.17; float h=(line0-q.y); float ray=.55+.45*vn(float2(x*34+cur*9,t*.32+s*3)); float g=smoothstep(-.012,.022,h)*exp(-max(h,0)*(6.4-2.6*ray))*ray; float3 col=lerp(float3(.10,.95,.52),float3(.42,.20,.92),saturate(h*2.7)); col=lerp(col,float3(.10,.72,.88),s*.35); c+=col*g*.052*(1-s*.45)*smoothstep(.18,.55,vn(float2(x*1.1-t*.045,s+t*.02))+.10); }
  float m1=hor-ridge(q.x,5.2,1.3)*.17+.028; c=lerp(c,float3(.010,.020,.042),smoothstep(0,2/wa.w,q.y-m1)); if(w){ c*=.70; c+=float3(.01,.03,.045); c*=.92+.16*vn(float2(p.x*7,p.y*70-t*.7)); } c+=float3(.10,.42,.34)*exp(-abs(p.y-hor)*70)*.13;
  float b=.452+.010*sin(p.x*4)+.20*smoothstep(.62,.16,abs(p.x+.06)/wa.y*1.78); c=lerp(c,float3(.003,.007,.014),pines(p,b,4,11,.26));
  return fin(c,i.pos.xy);
}

float4 space(Q i):SV_Target{
  float2 p=mid(i); float t=wa.x*.5; float2 d=float2(t*.0045,t*.0018); float2 q=p*1.35+d; float2 w=float2(fbm(q*1.5+t*.010),fbm(q*1.5+5.2-t*.008)); float n=fbm(q*1.9+w*1.7); float n2=fbm(q*3.4-w*1.3+9);
  float3 c=float3(.008,.008,.026); float band=exp(-pow(abs(p.y+p.x*.42-.02+(w.x-.5)*.45),2)*7); c+=float3(.36,.10,.56)*pow(n,2.3)*1.45*(.25+band); c+=float3(.08,.32,.66)*pow(n2,2.6)*1.35*(.22+band*.8); c+=float3(1,.42,.34)*pow(saturate(n*n2*2.5-.30),2)*band*1.5; c*=1-.62*smoothstep(.50,.74,fbm(q*2.7+w*2.4+20))*band;
  c+=stars(p+d*1.2,64,t)*.55*float3(.8,.86,1); c+=stars(p+d*2.4+3,34,t)*float3(1,.93,.86)*.9; c+=stars(p+d*4+9,15,t*1.2)*float3(.88,.94,1)*1.25;
  float2 o=p-float2(-.50,.21); float R=.205; float r=length(o); float3 L=normalize(float3(.72,-.55,.42)); float2 e=float2(o.x*.94+o.y*.34,-o.x*.34+o.y*.94); float ring=length(float2(e.x,e.y*4.6)); float rb=smoothstep(.275,.285,ring)*smoothstep(.42,.40,ring)*(.45+.55*vn(float2(ring*85,2)))*(1-.8*smoothstep(.006,.0,abs(ring-.352)));
  float3 rc=float3(.86,.68,.60)*rb*.62; bool front=e.y>0; if(!front) c=lerp(c,rc,rb*.75); if(r<R+.004){ float z=sqrt(max(R*R-r*r,0)); float3 N=float3(o,z)/R; float lit=saturate(dot(N,L)); float bands=fbm(float2(e.y*17+fbm(e*9+t*.01)*1.1,3)); float3 s=lerp(float3(.52,.24,.42),float3(1,.70,.50),bands)*(lit*1.1+.015)+float3(.42,.36,.95)*pow(1-N.z,3)*(.12+lit)*.8; c=lerp(c,s,smoothstep(R+.0015,R-.0015,r)); } c+=float3(.45,.35,.95)*exp(-max(r-R,0)*34)*.22*saturate(dot(normalize(float3(o,.05)),L)+.35)*step(R,r); if(front) c=lerp(c,rc,rb*.75);
  float ph=frac(wa.x/11); float sd=floor(wa.x/11); float2 a=float2((h1(sd)-.3)*wa.y*.8,-.42+h1(sd+9)*.3); float2 v=normalize(float2(-1,.42)); float2 k=p-a-v*ph*8; float al=dot(k,v); float ac=abs(dot(k,float2(-v.y,v.x))); c+=smoothstep(.0022,0,ac)*step(al,0)*exp(al*9)*step(ph,.16)*.9;
  return fin(c,i.pos.xy);
}

float4 sea(Q i):SV_Target{
  float2 p=mid(i); float t=wa.x; float hor=.09; float2 sun=float2(.16,.005); float y=p.y+.5; float3 hi=float3(.13,.12,.34),md=float3(.86,.36,.42),lo=float3(1,.72,.42); float3 sky=y<.36?lerp(hi,md,smoothstep(0,.36,y)):lerp(md,lo,smoothstep(.36,.59,y));
  float2 cq=float2(p.x*1.1+t*.006,p.y*4.2); float cl=smoothstep(.46,.78,fbm(cq*1.7+fbm(cq*2+t*.004)*.9)); float3 c=lerp(sky,lerp(float3(.42,.20,.42),float3(1,.62,.48),saturate(y*1.55)),cl*.72*saturate(1.35-y*1.4)); float d=length(p-sun); c+=float3(1,.66,.36)*exp(-d*4.4)*.46; c=lerp(c,float3(1,.93,.76),smoothstep(.066,.062,d));
  float is0=hor-saturate(fbm(float2(p.x*5+2,1))*.12-.030-abs(p.x+.52)*.13); c=lerp(c,float3(.30,.17,.34),smoothstep(0,.002,p.y-is0)*step(p.y,hor));
  if(p.y>hor){ float z=(p.y-hor); float dep=.05/(z+.012); float2 g=float2(p.x*dep*9,dep*15); float wv=fbm(float2(g.x*.55+t*.10,g.y+t*.42))+.5*fbm(float2(g.x*1.3-t*.13,g.y*2.1+t*.62)); float sl=wv-.75; float ry=saturate(.57-z*1.15+sl*.30); float3 rf=ry<.36?lerp(hi,md,smoothstep(0,.36,ry)):lerp(md,lo,smoothstep(.36,.59,ry)); c=rf*(.60+.18*sl)*lerp(1,.40,saturate(z*2.1)); float wd=.050+z*.42; float gl=exp(-pow((p.x-sun.x)/wd,2)); float sp=smoothstep(.13,.42,sl+.10*gl)*gl; c+=float3(1,.72,.42)*(sp*1.0+gl*.10)*(1-z*.9); c=lerp(c,float3(1,.70,.45),exp(-z*85)*.42); }
  [unroll] for(int k=0;k<5;k++){ float sp=.012+.003*h1(k+2); float2 b=float2(frac(h1(k*3.1)+t*sp)*(wa.y+.4)-wa.y*.5-.2,-.20+.10*h1(k+5)+.012*sin(t*.5+k)); float2 q=(p-b)/(.013+.005*h1(k+8)); float fl=.55+.35*sin(t*(3.1+k*.3)+k*2); float wy=-abs(q.x)*fl+q.x*q.x*.32*fl; c=lerp(c,float3(.16,.09,.20),smoothstep(.17,.05,abs(q.y-wy))*step(abs(q.x),1.25)*.85); }
  return fin(c,i.pos.xy);
}

float3 town(float2 p,float t,float bl){
  float3 c=lerp(float3(.030,.045,.115),float3(.19,.10,.20),saturate(p.y+.62)); [loop] for(int l=0;l<3;l++){ float n=3.0+l*1.7; float2 g=p*n+l*7.7; float2 id=floor(g); [unroll] for(int k=0;k<4;k++){ float2 o=id+float2(k&1,k>>1); float2 r=h22(o+l*31); float2 f=g-o-.0-(r-.5)*.8; float R=.17+.17*r.x; float a=smoothstep(R+.015+bl,R-.015-bl,length(f)); float rim=.62+.38*smoothstep(R*.55,R,length(f)); float hue=h2(o+l*11+2); float3 k0=hue<.36?float3(1,.56,.20):hue<.56?float3(1,.20,.27):hue<.76?float3(.24,.62,1):hue<.88?float3(.30,.92,.66):float3(.88,.40,1); float on=step(.50,h2(o+l*3.3))*(.60+.40*sin(t*(.22+r.y*.5)+r.x*30)); float ban=.30+.70*exp(-pow((o.y/n-l*7.7/n-.10)*2.1,2)); c+=k0*a*rim*on*ban*(.80-l*.13); } }
  return c;
}
float2 drop(float2 uv,float t,out float trail){ // one layer of running drops: x,y bend
  float2 a=float2(6,1),st=uv*a; float col=floor(st.x); st.y+=h1(col+.7)*8-t*.0; float2 g=float2(st.x,uv.y*2.6-t*.055*(.7+.7*h1(col))+h1(col)*9); float2 id=floor(g),f=frac(g)-float2(.5,0); float3 r=float3(h22(id),h2(id+4)); float x=(r.x-.5)*.62; float wg=uv.y*18; x+=(.38-abs(x))*sin(3*wg)*pow(sin(wg),6)*.42; float ti=frac(t*(.075+.05*r.z)+r.z); float y=(smoothstep(0,.86,ti)*(1-smoothstep(.86,1,ti))-.5)*.86+.5; float2 q=(f-float2(x,1-y))*float2(1,2.35); float d=length(q); float m=smoothstep(.15,.0,d)*step(.30,r.y); float tr=smoothstep(.09,.02,abs(f.x-x))*smoothstep(0,.05,(1-y)-f.y)*smoothstep(0,.75,f.y+.12)*step(.30,r.y); trail=saturate(tr+m); return q*m;
}
float4 rain(Q i):SV_Target{
  float2 p=mid(i); float t=wa.x; float tr1,tr2; float2 b=drop(p*1.0+3,t,tr1)*1.15+drop(p*1.75+8.3,t*1.15,tr2)*.75;
  [unroll] for(int k=0;k<2;k++){ float2 g=p*(26+k*17); float2 id=floor(g); float2 r=h22(id+k*9); float2 f=frac(g)-.5-(r-.5)*.6; float life=frac(t*.045+r.x*7+r.y); float R=.10+.20*r.y; b+=f*smoothstep(R,R*.2,length(f))*step(.52,r.x)*smoothstep(0,.05,life)*(1-life)*1.2; }
  float clear=saturate(max(tr1,tr2)*1.1+length(b)*5); float3 c=town(p-b*1.5,t,lerp(.17,.025,clear)); c=lerp(c*.92+float3(.030,.036,.062),c*1.45,clear); c+=saturate(-b.y*1.7-b.x*.5)*float3(.55,.62,.80)*.42; c*=1-.42*dot(i.uv-.5,i.uv-.5)*2; return fin(c,i.pos.xy);
}

// a video, filling the screen without stretching it
float4 play(Q i):SV_Target{ float v=wb.y/max(wb.z,1),s=wa.y; float2 k=v>s?float2(s/v,1):float2(1,v/s); return float4(T.SampleLevel(S,(i.uv-.5)*k+.5,0).rgb*wb.x,1); }
";
}
