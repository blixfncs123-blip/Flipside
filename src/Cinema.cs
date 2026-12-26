using System.Numerics;
using Vortice;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using D2DAlpha = Vortice.DCommon.AlphaMode;

namespace Flipside;

/// <summary>The cinematic trailer: Flipside's real panels as layers of glass floating in space, with a moving camera, motion blur and glow.</summary>
public static partial class Film
{
    public static bool Cine; const float SlabTop = 235, SlabH = 1245; const float Deg = MathF.PI / 180;
    record struct Shot(float B, float X, float Y, float Zoom, float Yaw, float Pitch, float Roll, float Spread, float Sy, bool Cut, bool Smooth);
    static readonly List<Shot> shots = new(); static readonly List<(float a, float b, string s, float y, float size, float alpha)> words = new(); static readonly List<(float b, float k)> kicks = new();
    /// <summary>The made-up assistant in the example chat.</summary>
    public static readonly AiKind Assistant = new("film", "Your AI", "", false, false, null, null);

    static void CinemaScript()
    {
        void Cam(float b, float x, float y, float zoom, float yaw, float pitch, float roll = 0, float spread = 1, float sy = 760, bool cut = false, bool smooth = false) { shots.Add(new(b, x, y, zoom, yaw, pitch, roll, spread, sy, cut, smooth)); if (cut && b > 4) { cuts.Add(b); kicks.Add((b, .07f)); } }
        void Say(float a, float b, string s, float y, float size = 150, float alpha = 1) => words.Add((a, b, s, y, size, alpha));
        cam.Add((0, 540, 960, 1, true)); cur.Add((0, 5000, 5000)); cur.Add((99, 5000, 5000)); var isl = App.Island; var ctl = App.Control; var chat = App.Chat;
        void Widgets_(bool on) { foreach (var w in App.Widgets) if (on) w.Show(); else w.HideNow(); }
        // the desktop comes apart into layers of glass
        At(0, () => { Media.Title = "Side Two"; Media.Any = Media.Playing = true; Widgets_(true); }); At(3, () => ctl.Open("main", "cc", SW - 320)); At(4, () => isl.Look(3200));
        Cam(0, 540, 1420, 3.0f, -34, 58, -10, .7f, 960, true); Cam(3, 540, 1410, 2.7f, -34, 56, -10, .8f, 960, false, true); Cam(6.4f, 540, 1060, 1.12f, 34, 34, 7, 1.9f, 900, false, true); Cam(10, 540, 840, .86f, -30, 16, -4, 2.3f, 850, false, true);
        Say(4.6f, 7, "your desktop.", 1560); Say(7.2f, 9.85f, "made of glass.", 1560);
        // the Island
        At(9.9f, () => { ctl.HideNow(); Widgets_(false); }); Cam(10, 540, 290, 2.0f, -30, 20, -5, 1.4f, 700, true); Cam(12, 540, 285, 2.3f, -10, 8, -1, 1.1f, 700); Say(10.1f, 11.9f, "meet the\nIsland.", 1330, 168); At(10, () => isl.Look(1100));
        Cam(12, 540, 262, 2.75f, 26, -16, 4, 1.4f, 700, true); Cam(14, 540, 262, 3.0f, 8, -6, 1, 1.1f, 700); Say(12.1f, 13.9f, "volume.", 1300, 178); for (int i = 0; i < 30; i++) { float v = .22f + .56f * Ease(i / 29f); At(12 + i * .055f, () => { Sound.Level = v; isl.ShowVolume(); }); }
        Cam(14, 540, 300, 1.95f, -24, 24, -4, 1.4f, 700, true); Cam(16, 540, 300, 2.15f, -4, 10, 0, 1.1f, 700); Say(14.1f, 15.9f, "timers.", 1330, 178); At(14, () => { Countdown.Start(TimeSpan.FromMinutes(5)); isl.Look(1100); });
        Cam(16, 540, 285, 2.2f, 18, 14, 3, 1.4f, 700, true); Cam(18, 540, 285, 2.4f, 2, 4, 0, 1.1f, 700); Say(16.1f, 17.8f, "ding.", 1300, 190); At(16, () => Config.I.TimerEnd = 1); kicks.Add((16.5f, .035f)); kicks.Add((17, .035f));
        // widgets fly in and land
        At(18, () => { Countdown.Stop(); Config.I.Island = false; isl.HideNow(); }); for (int i = 0; i < 3; i++) { int n = i; At(18 + i * .5f, () => App.Widgets[n].Show()); kicks.Add((18.95f + i * .5f, .03f)); }
        Cam(18, 540, 600, 1.55f, -36, 30, -6, 1.6f, 740, true); Cam(21.5f, 540, 600, 1.8f, 24, 14, 4, 1.3f, 740, false, true); Cam(25, 540, 600, 1.95f, -16, 8, -2, 1, 740, false, true);
        Say(18.3f, 21.9f, "glass widgets.", 1440); Say(22, 24.8f, "light or dark.", 1440); At(22, () => Mode(true)); kicks.Add((22, .05f)); At(23.5f, () => Mode(false)); kicks.Add((23.5f, .05f));
        // the AI in the top bar
        Cam(25, 905, 262, 3.1f, 34, -10, 5, 1.2f, 700, true); Cam(26.5f, 905, 262, 3.5f, 18, -4, 2, 1, 700); At(25, () => Widgets_(false)); Say(25.1f, 27.9f, "now with AI.", 1380, 168); At(26.5f, () => { App.Bar.OpenChat(); chat.Y = App.Bar.Y + 12; }); kicks.Add((26.5f, .05f));
        Cam(28.4f, 585, 480, 1.72f, -26, 12, -3, 1.9f, 720, false, true); Cam(34, 708, 490, 1.84f, 16, 6, 2, 1.5f, 720, false, true);
        const string ask = "Plan a cosy game night"; for (int i = 1; i <= ask.Length; i++) { var w = ask[..i]; At(27.1f + i * .07f, () => chat.Stage(w)); } At(29, () => chat.StageSend(ask)); kicks.Add((29, .03f));
        const string ans = "Easy. Here's a plan for tonight:\n\n1. 7:00, pizza and something to drink\n2. 7:30, a quick co-op game to warm up\n3. 8:30, the big tournament\n4. 10:00, winner picks the film\n\nWant a shopping list?"; int step = 0; for (float b = 29.7f; b < 32.9f; b += .045f) { int k = Math.Min(ans.Length, ++step * 3); At(b, () => chat.StageSay(ans[..k], false)); } 
        Say(28.3f, 33.8f, "built right into\nthe top bar.", 1390, 124); Say(28.6f, 33.8f, "example chat", 1640, 34, .55f);
        // two monitors
        At(33.9f, () => { chat.HideNow(); Config.I.Island = true; Media.Playing = true; }); At(34, () => Widgets_(true)); Cam(34, 540, 860, 1.05f, 0, 4, 0, 1, 820, true); Cam(36, 540, 860, .48f, -16, 14, -3, 1.6f, 800, false, true); Cam(38, 540, 860, .50f, 14, 8, 2, 1.4f, 800, false, true); Say(34.5f, 37.8f, "every monitor.", 1440);
        // colours, one on each half beat
        At(37.9f, () => Widgets_(false)); var looks = new (string s, int c)[] { ("Default", 0), ("Dark", 0), ("Tinted", 0x2F7CF6), ("Tinted", 0xE8459A), ("Tinted", 0x2FBF71), ("Tinted", 0xF5A524), ("Default", 0), ("Transparent", 0) };
        for (int i = 0; i < 8; i++) { var l = looks[i]; int n = i; At(38 + i * .5f, () => { Look(l.s, l.c == 0 ? 0x2F7CF6 : l.c); if (n == 6) Mode(true); if (n == 7) Mode(false); }); if (i % 2 == 1) kicks.Add((38 + i * .5f, .05f)); }
        Cam(38, 330, 1400, 2.0f, -36, 40, -8, 1.5f, 760, true); Cam(39, 380, 1400, 2.1f, -28, 36, -6, 1.4f, 760); Cam(39, 760, 1400, 2.0f, 36, 40, 8, 1.5f, 760, true); Cam(40, 700, 1400, 2.1f, 28, 36, 6, 1.4f, 760); Cam(40, 540, 1405, 1.6f, 0, 58, 0, 1.6f, 800, true); Cam(42, 540, 1400, 1.45f, 0, 26, 0, 1.4f, 800); Say(38.1f, 41.9f, "make it yours.", 1330);
        // everything folds back into the ring
        At(42, () => Widgets_(true)); Cam(42, 540, 860, 1.0f, -40, 24, -6, 2.3f, 800, true); Cam(45, 540, 860, .72f, 50, 10, 8, .1f, 760, false, true);
        Say(45.5f, 60, "Flipside 1.1", 1130, 150); Say(46.5f, 60, "December 27", 1290, 104); Say(47.5f, 60, "free for Windows 11", 1420, 52, .8f);
        shots.Add(new(60, 540, 860, .72f, 50, 10, 8, .1f, 760, false, true));
    }

    // ---------- the camera ----------

    static Shot Now3(float b)
    {
        int i = 0; for (int k = 0; k < shots.Count; k++) if (shots[k].B <= b) i = k; var p = shots[i]; var n = i + 1 < shots.Count ? shots[i + 1] : p; if (n.Cut || n.B <= p.B) n = p;
        float t = n.B <= p.B ? 0 : (b - p.B) / (n.B - p.B), e = n.Smooth ? t * t * t * (t * (t * 6 - 15) + 10) * .85f + t * .15f : (1 - MathF.Pow(1 - t, 5)) * .72f + t * .28f; float L(float x, float y) => x + (y - x) * e;
        var s = new Shot(b, L(p.X, n.X), L(p.Y, n.Y), MathF.Exp(L(MathF.Log(p.Zoom), MathF.Log(n.Zoom))), L(p.Yaw, n.Yaw), L(p.Pitch, n.Pitch), L(p.Roll, n.Roll), L(p.Spread, n.Spread), L(p.Sy, n.Sy), false, false);
        foreach (var (kb, k) in kicks) { float d = (b - kb) * BF; if (d is >= 0 and < 45) s.Zoom *= 1 + k * MathF.Exp(-d / 7); } return s;
    }
    static Matrix4x4 Lens(Shot s) { var pr = Matrix4x4.Identity; pr.M34 = -1 / 2300f; pr.M33 = 1e-4f; return Matrix4x4.CreateTranslation(-s.X, -s.Y, 0) * Matrix4x4.CreateScale(s.Zoom) * Matrix4x4.CreateRotationY(s.Yaw * Deg) * Matrix4x4.CreateRotationX(s.Pitch * Deg) * Matrix4x4.CreateRotationZ(s.Roll * Deg) * pr * Matrix4x4.CreateTranslation(OW / 2f + jx, s.Sy + jy, 0); }
    static float jx, jy;
    static (float x, float y, float w) Project(Matrix4x4 m, Vector3 p) { var v = Vector4.Transform(new Vector4(p, 1), m); return (v.X / v.W, v.Y / v.W, v.W); }

    // ---------- the picture ----------

    static ID2D1Bitmap1 slabB, edgeB, shadeB, accB, frameB; static ID3D11Texture2D slabT, edgeT, accT, frameT, glowT; static ID3D11ShaderResourceView glowV; static ID3D11RenderTargetView finalR; static ID3D11PixelShader post, logo; static ID3D11RenderTargetView accR; static (float x, float y, float r, float yaw, float pitch, float draw, float half) model; static ID2D1BitmapBrush1 wallBrush; static (Vector3 p, float r, float v)[] dust;
    static (ID3D11Texture2D, ID2D1Bitmap1) Sheet(int w, int h, Format f = Format.B8G8R8A8_UNorm)
    {
        var t = Gpu.Dev.CreateTexture2D(new Texture2DDescription(f, (uint)w, (uint)h, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)); using var s = t.QueryInterface<IDXGISurface>();
        return (t, Gpu.Dc.CreateBitmapFromDxgiSurface(s, new BitmapProperties1(new Vortice.DCommon.PixelFormat(f, D2DAlpha.Premultiplied), 96, 96, BitmapOptions.Target)));
    }
    static unsafe void Studio(ID3D11Texture2D final)
    {
        (slabT, slabB) = Sheet(2160, (int)(SlabH * 2)); (edgeT, edgeB) = Sheet(540, (int)(SlabH / 2)); (accT, accB) = Sheet(OW, OH, Format.R16G16B16A16_Float); (frameT, frameB) = Sheet(OW, OH); finalR = Gpu.Dev.CreateRenderTargetView(final);
        glowT = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, OW, OH, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.GenerateMips)); glowV = Gpu.Dev.CreateShaderResourceView(glowT); post = Gpu.Dev.CreatePixelShader(Gpu.Shader("post", "ps_5_0", Post)); logo = Gpu.Dev.CreatePixelShader(Gpu.Shader("logo", "ps_5_0", Logo)); accR = Gpu.Dev.CreateRenderTargetView(accT);
        const int N = 160; var px = new byte[N * N * 4]; for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float dx = Math.Max(0, MathF.Abs(x - N / 2f + .5f) - 34), dy = Math.Max(0, MathF.Abs(y - N / 2f + .5f) - 34), d = 1 - Math.Clamp(MathF.Sqrt(dx * dx + dy * dy) / 45, 0, 1); px[(y * N + x) * 4 + 3] = (byte)(255 * d * d * (3 - 2 * d)); }
        fixed (byte* q = px) shadeB = Gpu.Dc.CreateBitmap(new SizeI(N, N), (IntPtr)q, N * 4, new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, D2DAlpha.Premultiplied), 96, 96, BitmapOptions.None));
        var dc = Gpu.Dc; dc.Target = edgeB; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; dc.Clear(new Color4(0, 0, 0, 0)); dc.FillRoundedRectangle(new RoundedRectangle(new System.Drawing.RectangleF(0, 0, 540, SlabH / 2), 17, 17), Br(.17f, .15f, .24f, 1)); dc.EndDraw(); dc.Target = null;
        var rnd = new Random(5); dust = new (Vector3, float, float)[90]; for (int i = 0; i < dust.Length; i++) dust[i] = (new(rnd.Next(-900, 1980), rnd.Next(-200, 2000), rnd.Next(-700, 800)), 1.2f + rnd.NextSingle() * 2.2f, .5f + rnd.NextSingle());
    }

    /// <summary>The screen itself: wallpaper with round corners, a lit rim and a sheen that slides as the camera turns.</summary>
    static void Slab(ID2D1Bitmap1 wall, Shot s)
    {
        var dc = Gpu.Dc; wallBrush?.Dispose(); wallBrush = dc.CreateBitmapBrush(wall, new BitmapBrushProperties1(ExtendMode.Clamp, ExtendMode.Clamp, InterpolationMode.Linear)); wallBrush.Transform = Matrix3x2.CreateTranslation(0, -SlabTop * 2);
        var r = new RoundedRectangle(new System.Drawing.RectangleF(0, 0, 2160, SlabH * 2), 68, 68); dc.Target = slabB; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; dc.Clear(new Color4(0, 0, 0, 0)); dc.FillRoundedRectangle(r, wallBrush);
        float c = 1080 + s.Yaw * 44 - s.Pitch * 10; using (var st = dc.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = new Color4(1, 1, 1, 0) }, new GradientStop { Position = .5f, Color = new Color4(1, 1, 1, .17f) }, new GradientStop { Position = .56f, Color = new Color4(1, 1, 1, .05f) }, new GradientStop { Position = 1, Color = new Color4(1, 1, 1, 0) } }))
        using (var lg = dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(c - 700, 0), new Vector2(c + 700, 560)), st)) dc.FillRoundedRectangle(r, lg);
        dc.DrawRoundedRectangle(new RoundedRectangle(new System.Drawing.RectangleF(2.5f, 2.5f, 2155, SlabH * 2 - 5), 66, 66), Br(1, 1, 1, .34f), 5); dc.EndDraw(); dc.Target = null;
    }

    static void Place3(ID2D1Bitmap b, float x, float y, float z, float scale, Matrix4x4 own, Matrix4x4 lens, float a = 1)
    {
        float w = b.Size.Width * scale, h = b.Size.Height * scale; var m = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(-w / 2, -h / 2, 0) * own * Matrix4x4.CreateTranslation(x + w / 2, y + h / 2, z) * lens;
        foreach (var k in new[] { new Vector3(0, 0, 0), new(b.Size.Width, 0, 0), new(0, b.Size.Height, 0), new(b.Size.Width, b.Size.Height, 0) }) if (Vector4.Transform(new Vector4(k, 1), m).W < .12f) return; // too close to the lens to draw
        Gpu.Dc.DrawBitmap(b, new RawRectF(0, 0, b.Size.Width, b.Size.Height), a, InterpolationMode.Anisotropic, null, m);
    }
    static float Back(float t) { t = Math.Clamp(t, 0, 1) - 1; return 1 + 2.1f * t * t * t + 1.1f * t * t; }

    static void World(List<(ID2D1Bitmap1 b, Surface s)> list, Shot s, float beat)
    {
        var dc = Gpu.Dc; var lens = Lens(s); dc.Clear(new Color4(.012f, .009f, .024f, 1)); bool two = beat is >= 34 and < 38; float part = two ? Ease((beat - 34) / 1.6f) : 0, lit = .55f + .3f * light;
        // coloured light spilling out from behind the screen
        foreach (var (gx, gy, r, g, b, size) in new[] { (180f, 420f, .30f, .12f, .85f, 980f), (900f, 900f, .85f, .14f, .55f, 900f), (420f, 1420f, 1f, .42f, .25f, 820f) }) { var (px, py, pw) = Project(lens, new Vector3(gx, gy, -240)); if (pw < .2f) continue; float rad = size * s.Zoom / pw; using var st = dc.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = new Color4(r, g, b, .42f * lit) }, new GradientStop { Position = .45f, Color = new Color4(r, g, b, .13f * lit) }, new GradientStop { Position = 1, Color = new Color4(r, g, b, 0) } }); using var rg = dc.CreateRadialGradientBrush(new RadialGradientBrushProperties(new Vector2(px, py), Vector2.Zero, rad, rad), st); dc.FillRectangle(new Rect(0, 0, OW, OH), rg); }
        Dust(lens, beat, false);
        for (int mon = 0; mon < (two ? 2 : 1); mon++)
        {
            var place = !two ? lens : Matrix4x4.CreateTranslation(-540, 0, 0) * Matrix4x4.CreateRotationY((mon == 0 ? 20 : -20) * Deg * part) * Matrix4x4.CreateTranslation(540 + (mon == 0 ? -590 : 590) * part, 0, 0) * lens; if (mon == 1 && part < .02f) continue;
            for (int k = 7; k >= 1; k--) Place3(edgeB, 0, SlabTop, -k * 3.2f, 2, Matrix4x4.Identity, place); Place3(slabB, 0, SlabTop, 0, .5f, Matrix4x4.Identity, place);
            foreach (var (b, p) in list)
            {
                if (two && mon == 1 && p is Widget or Island && mon == 1) continue; float z = p switch { Widget => 58, Dock => 74, MenuBar => 34, Island => 92, ControlCenter => 104, Chat => 96, _ => 80 } * (s.Spread - .1f), a = 1; var own = Matrix4x4.Identity; float x = p.X / 2f, y = p.Y / 2f;
                if (p is Widget w && beat is >= 18 and < 25)
                {
                    int n = App.Widgets.IndexOf(w); float t = (beat - 18 - n * .5f) / .95f, e = 1 - Back(t); if (t <= 0) continue; if (t < 1) { a = Math.Clamp(t * 4, 0, 1); z += e * 720 / s.Zoom * 1.4f; own = Matrix4x4.CreateRotationY(e * (n == 1 ? -150 : 150) * Deg) * Matrix4x4.CreateRotationX(e * (n == 2 ? -80 : 40) * Deg); x += e * (n == 1 ? 260 : -200); y += e * (n == 2 ? 260 : -160); }
                }
                RawRectF? sh = p switch { Dock d => new RawRectF(d.Bounds.L / 2f, d.Bounds.T / 2f, d.Bounds.R / 2f, d.Bounds.B / 2f), Widget => new RawRectF(x + 20, y + 20, x + p.W / 2f - 20, y + p.H / 2f - 20), Chat c => new RawRectF(x + 34, y + 34, x + 464, y + 34 + c.Tall), _ => null };
                if (sh is { } q && z > 8) { float grow = 26 + z * .16f, sw = q.Right - q.Left + grow * 2, shh = q.Bottom - q.Top + grow * 2; var m = Matrix4x4.CreateScale(sw / 160, shh / 160, 1) * Matrix4x4.CreateTranslation(q.Left - grow, q.Top - grow + z * .30f, 1) * place; if (Vector4.Transform(new Vector4(0, 0, 0, 1), m).W > .12f && Vector4.Transform(new Vector4(160, 160, 0, 1), m).W > .12f && Vector4.Transform(new Vector4(160, 0, 0, 1), m).W > .12f && Vector4.Transform(new Vector4(0, 160, 0, 1), m).W > .12f) dc.DrawBitmap(shadeB, new RawRectF(0, 0, 160, 160), .5f * a, InterpolationMode.Linear, null, m); }
                Place3(b, x, y, z, .5f, own, place, a);
            }
        }
        if (beat is >= 26.42f and < 27.6f) { var (rx, ry, rw) = Project(lens, new Vector3(AiSpot, App.Bar.Y / 2f + 15, 34 * s.Spread)); float t = (beat - 26.42f) / 1.1f; dc.DrawEllipse(new Ellipse(new Vector2(rx, ry), 30 + 260 * Out(t), 30 + 260 * Out(t)), Br(1, 1, 1, .8f * MathF.Pow(1 - Math.Clamp(t, 0, 1), 2)), 5); }
        Dust(lens, beat, true);
    }
    static float AiSpot => App.Bar.SpotOf("ai");
    static void Dust(Matrix4x4 lens, float beat, bool front)
    {
        foreach (var (p, r, v) in dust) { if (p.Z > 60 != front) continue; var q = new Vector3(p.X + 40 * MathF.Sin(beat * .3f * v + p.Y), p.Y - beat * 16 * v, p.Z); var (x, y, w) = Project(lens, q); if (w < .25f || x < -40 || x > OW + 40 || y < -40 || y > OH + 40) continue; float far = MathF.Abs(1 / w - 1), rad = r * (1 / w) * (1 + far * 5); if (rad > 8) continue; Gpu.Dc.FillEllipse(new Ellipse(new Vector2(x, y), rad, rad), Br(1, .86f, .95f, Math.Clamp(.5f / (1 + far * 9), .012f, .5f))); }
    }

    static void Compose3(Surface[] order, ID2D1Bitmap1 final)
    {
        var dc = Gpu.Dc; var list = new List<(ID2D1Bitmap1 b, Surface s)>(); foreach (var s in order) if (s.OnScreen) { using var t = s.Buffer(); list.Add((Copy(s, t, s.W, s.H), s)); }
        var wall = Copy("wall", Gpu.Desk, SW, SH); Slab(wall, Now3(Beat));
        // several pictures spread over the time the shutter is open, averaged into one
        bool world = Beat >= 2.95f && Beat < 45.4f; int n = !world ? 1 : Beat is (>= 2.95f and < 5) or (>= 18 and < 20.2f) or (>= 26.4f and < 28.4f) or (>= 42 and < 45.4f) ? 14 : 7; dc.Target = accB; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; dc.Clear(new Color4(.012f, .009f, .024f, 1)); dc.EndDraw(); dc.Target = null;
        if (world) for (int i = 0; i < n; i++) { float b = Beat + i / (float)n * .55f / BF; jx = ((i * .5f + .25f) % 1 - .5f) * .9f; jy = ((i + .5f) / n - .5f) * .9f; dc.Target = frameB; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; World(list, Now3(b), b); if (dc.EndDraw() is { Failure: true } bad) throw new Exception("drawing failed " + bad); dc.Target = accB; dc.BeginDraw(); dc.DrawBitmap(frameB, new RawRectF(0, 0, OW, OH), 1f / (i + 1), InterpolationMode.NearestNeighbor, null, null); dc.EndDraw(); dc.Target = null; }
        dc.Target = accB; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; Ring3(); dc.EndDraw(); dc.Target = null; Model3(); dc.Target = accB; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; foreach (var t in words) if (Beat >= t.a && Beat < t.b) Letters(t.s, t.y, t.size, (Beat - t.a) * BF, (t.b - Beat) * BF, t.alpha); dc.EndDraw(); dc.Target = null;
        // glow, lens fringe, vignette and grain
        Gpu.Ctx.CopySubresourceRegion(glowT, 0, 0, 0, 0, accT, 0); Gpu.Ctx.GenerateMips(glowV); float hit = 0; foreach (var k in cuts.Append(4)) { float d = (Beat - k) * BF; if (d is >= 0 and < 30) hit = Math.Max(hit, MathF.Exp(-d / 5)); }
        float fade = Math.Clamp(1 - Ramp(Beats - 1.4f, Beats - .1f), 0, 1); Gpu.Ctx.PSSetShaderResource(0, null); Gpu.Shape(finalR, OW, OH, new GlassCB { Rect = new Vector4(0, 0, OW, OH), Surf = new Vector4(OW, OH, 0, 0), Desk = new Vector4(OW, OH, 0, 2), P0 = new Vector4(.0016f + hit * .013f, .55f * (1 - .7f * light), 1.0f, hit * .10f), P1 = new Vector4(fade, 0, 0, f) }, glowV, post); Gpu.Ctx.PSSetShaderResource(0, null); Gpu.Ctx.OMSetRenderTargets((ID3D11RenderTargetView)null);
    }

    /// <summary>The logo ring: draws itself, opens up as a window into the desktop, and closes again at the end.</summary>
    static void Ring3()
    {
        var dc = Gpu.Dc; float b = Beat, x = OW / 2f; model.r = 0; if (b is >= 4 and < 43.4f) return; bool end = b >= 43.4f; float y = end ? 700 : 900, r = 185, half = 0, spin = 0, draw = 1, big = 1;
        if (!end) { draw = Ease(b / 1.7f); half = Out((b - 1.7f) / .8f); spin = (1 - half) * -180; float t = Math.Clamp((b - 2.95f) / 1.05f, 0, 1); big = MathF.Exp(t * t * 2.55f); half *= 1 - Math.Clamp(t * 5, 0, 1); r = 185 * big; if (b < 2.95f) { float pulse = MathF.Exp(-Math.Max(0, (b - 1.7f) * BF) / 8); if (b > 1.7f) r *= 1 + .12f * pulse; } }
        else { float t = Math.Clamp((b - 43.4f) / 1.6f, 0, 1); big = MathF.Exp((1 - t) * (1 - t) * 2.4f); r = 185 * big; half = Out((b - 45) / .9f); spin = (1 - half) * 180; float d = (b - 45) * BF; if (d > 0) r *= 1 + .14f * MathF.Exp(-d / 7) * MathF.Cos(d / 4.5f); }
        // black outside the ring
        if (end || b >= 2.95f) { float reach = r + 1400; dc.DrawEllipse(new Ellipse(new Vector2(x, y), (r + reach) / 2 + 700, (r + reach) / 2 + 700), Br(.012f, .009f, .024f, 1), 1400 + 1400); }
        if (end && b > 44.8f) { float a = Ramp(44.8f, 45.4f); dc.FillEllipse(new Ellipse(new Vector2(x, y), r + 2, r + 2), Br(.012f, .009f, .024f, a)); Aura(x, y, a); }
        else if (!end) Aura(x, y, Ramp(.2f, 2.5f) * (1 - Ramp(3, 3.6f)));
        float yaw = end ? (b < 45 ? 0 : -6.2832f * (1 - Out((b - 45) / 3.2f)) + .42f * MathF.Sin((b - 45) * .55f) * Ramp(45, 47)) : -3.6f * (1 - Out(b / 2.7f)), pitch = end ? .16f * MathF.Sin((b - 45) * .8f) * Ramp(45, 47) : .9f * (1 - Out(b / 2.5f));
        model = (x, y, r, yaw, pitch, draw, half);
        dc.Transform = Matrix3x2.Identity;
    }
    /// <summary>The logo as a solid 3D object: a glass ring round a half porcelain, half glass disc, traced ray by ray.</summary>
    static void Model3()
    {
        if (model.r <= 0) return; Gpu.Ctx.PSSetShaderResource(0, null); Gpu.Ctx.CopySubresourceRegion(glowT, 0, 0, 0, 0, accT, 0); Gpu.Ctx.GenerateMips(glowV);
        Gpu.Shape(accR, OW, OH, new GlassCB { Rect = new Vector4(0, 0, OW, OH), Surf = new Vector4(OW, OH, 0, 0), Desk = new Vector4(OW, OH, 0, 2), Tint = new Vector4(model.x, model.y, model.r, Beat), Fill = new Color4(model.yaw, model.pitch, 0, model.draw), P0 = new Vector4(model.half, 0, 0, 0) }, glowV, logo);
        Gpu.Ctx.PSSetShaderResource(0, null); Gpu.Ctx.OMSetRenderTargets((ID3D11RenderTargetView)null);
    }
    static void Aura(float x, float y, float a)
    {
        var dc = Gpu.Dc; if (a <= 0) return; int k = 0; foreach (var (r, g, b) in new[] { (.36f, .14f, .95f), (.9f, .16f, .55f), (1f, .45f, .25f) }) { float an = Beat * .22f + k++ * 2.1f, gx = x + 330 * MathF.Cos(an), gy = y + 260 + 420 * MathF.Sin(an); using var st = dc.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = new Color4(r, g, b, .34f * a) }, new GradientStop { Position = .5f, Color = new Color4(r, g, b, .10f * a) }, new GradientStop { Position = 1, Color = new Color4(r, g, b, 0) } }); using var rg = dc.CreateRadialGradientBrush(new RadialGradientBrushProperties(new Vector2(gx, gy), Vector2.Zero, 900, 900), st); dc.FillRectangle(new Rect(0, 0, OW, OH), rg); }
        foreach (var (p, r, v) in dust) { float px = (p.X + 900) / 2880 * OW + 20 * MathF.Sin(Beat * .4f * v + p.Y), py = ((p.Y - Beat * 22 * v + 4000) % 2200) / 2200 * OH; dc.FillEllipse(new Ellipse(new Vector2(px, py), r, r), Br(1, .88f, .96f, .30f * a)); }
    }

    // ---------- letters that rise into place one after another ----------

    static readonly Dictionary<(string, float), float> wide = new();
    static IDWriteTextFormat Face(float size) { var fm = Gpu.DW.CreateTextFormat("Segoe UI Variable Display", (FontWeight)750, Vortice.DirectWrite.FontStyle.Normal, size); fm.TextAlignment = TextAlignment.Leading; fm.ParagraphAlignment = ParagraphAlignment.Center; fm.WordWrapping = WordWrapping.NoWrap; return fm; }
    static float Wide(string s, float size) { if (s.Length == 0) return 0; if (wide.TryGetValue((s, size), out var w)) return w; using var fm = Face(size); using var l = Gpu.DW.CreateTextLayout(s, fm, 4000, 400); return wide[(s, size)] = l.Metrics.WidthIncludingTrailingWhitespace - s.Length * size * .035f; }
    static readonly Dictionary<(char, float), IDWriteTextLayout> glyphs = new();
    static void Letters(string text, float y, float size, float inF, float outF, float alpha)
    {
        var dc = Gpu.Dc; dc.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale; bool ink = Beat is >= 22 and < 23.5f; var lines = text.Split('\n'); int n = 0; float q = Math.Clamp(outF / 7, 0, 1), push = 1 + .0006f * inF;
        for (int row = 0; row < lines.Length; row++)
        {
            string s = lines[row]; float x0 = -Wide(s, size) / 2, cy = y + (row - (lines.Length - 1) / 2f) * size * .98f;
            for (int i = 0; i < s.Length; i++, n++)
            {
                if (s[i] == ' ') continue; float t = Out((inF - n * .85f) / 17); if (t <= 0) continue; if (!glyphs.TryGetValue((s[i], size), out var l)) { using var fm = Face(size); glyphs[(s[i], size)] = l = Gpu.DW.CreateTextLayout(s[i].ToString(), fm, 600, 500); }
                float gx = x0 + Wide(s[..i], size), a = Math.Clamp((inF - n * .85f) / 7, 0, 1) * q * alpha, up = (1 - t) * size * .62f - (1 - q) * size * .22f; var m = Matrix3x2.CreateTranslation(0, -250) * Matrix3x2.CreateScale(1, .35f + .65f * t) * Matrix3x2.CreateRotation((1 - t) * .22f) * Matrix3x2.CreateTranslation(gx, up) * Matrix3x2.CreateScale(push) * Matrix3x2.CreateTranslation(OW / 2f, cy);
                for (int k = 0; k < 6; k++) { float an = k * 1.047f; dc.Transform = m * Matrix3x2.CreateTranslation(9 * MathF.Cos(an), 8 + 9 * MathF.Sin(an)); dc.DrawTextLayout(Vector2.Zero, l, ink ? Br(1, 1, 1, .07f * a) : Br(0, 0, 0, .10f * a), DrawTextOptions.None); }
                dc.Transform = m; dc.DrawTextLayout(Vector2.Zero, l, ink ? Br(.10f, .06f, .16f, a) : Br(1, 1, 1, a), DrawTextOptions.None);
            }
        }
        dc.Transform = Matrix3x2.Identity;
    }

    // p0 = colour fringe, glow, vignette, flash; p1.x = fade, p1.w = frame number
    const string Post = @"
float3 soft(float2 uv,float m){ float2 o=exp2(m)/float2(1080,1920)*.75; return (T.SampleLevel(S,uv+o,m).rgb+T.SampleLevel(S,uv-o,m).rgb+T.SampleLevel(S,uv+float2(o.x,-o.y),m).rgb+T.SampleLevel(S,uv+float2(-o.x,o.y),m).rgb)*.25; }
float4 post(V i):SV_Target{
  float2 uv=i.pos.xy/float2(1080,1920), d=uv-.5; float k=dot(d,d); float2 ca=d*p0.x*(.4+k*3);
  float3 c=float3(T.SampleLevel(S,uv+ca,0).r,T.SampleLevel(S,uv,0).g,T.SampleLevel(S,uv-ca,0).b);
  float3 g=max(soft(uv,2)-.55,0)*.30+max(soft(uv,3)-.45,0)*.34+max(soft(uv,4)-.34,0)*.38+max(soft(uv,5)-.24,0)*.42+max(soft(uv,6)-.16,0)*.40;
  c+=g*p0.y; c*=1-k*p0.z; c*=1+p0.w*6; c+=p0.w*.25; c=c/(1+max(c-.85,0)*.45);
  c+=(frac(sin(dot(i.pos.xy+p1.w*7.13,float2(12.9898,78.233)))*43758.5453)-.5)*.016;
  return float4(saturate(c)*p1.x,1);
}";

    // tint = centre, radius, time; fill = turn, tilt, -, how much of the ring is drawn; p0.x = how far the two halves are in
    const string Logo = @"
float2x2 rot(float a){ float s=sin(a),c=cos(a); return float2x2(c,-s,s,c); }
float3 turn(float3 p){ p.xz=mul(rot(fill.x),p.xz); p.yz=mul(rot(fill.y),p.yz); return p; }
float3 back(float3 p){ p.yz=mul(p.yz,rot(fill.y)); p.xz=mul(p.xz,rot(fill.x)); return p; }
float paperEdge(float d,float z,float h){ float2 w=float2(d,abs(z)-h); return min(max(w.x,w.y),0)+length(max(w,0))-.022; }
float wrapArc(float3 p,float side){ float g=saturate(fill.w); if(g<.004) return 9; float2 m=float2(-.70711,-.70711)*side, q=float2(dot(p.xy,float2(-m.y,m.x)),dot(p.xy,m)); float len=max(length(p.xy),.2);
  float s=dot(p.xy,float2(.70711,-.70711))/len; float a=g*1.5708; float2 sc=float2(sin(a),cos(a)); q.x=abs(q.x); float d=sc.y*q.x>sc.x*q.y?length(q-sc):abs(length(q)-1); return paperEdge(d-.234*saturate(g*7),p.z+side*.092*s,.052); }
float bead(float3 p){ float h=max(p0.x,.02), o=1-h; p.z+=o*1.6; p/=h; return paperEdge(length(p.xy)-.328,p.z,.052)*h; }
float2 map(float3 p){ float2 r=float2(wrapArc(p,1),0); float c=wrapArc(p,-1); if(c<r.x) r=float2(c,1); if(p0.x>.03){ float d=bead(p); if(d<r.x) r=float2(d,2); } return r; }
float3 nor(float3 p){ float2 e=float2(.0015,0); return normalize(float3(map(p+e.xyy).x-map(p-e.xyy).x,map(p+e.yxy).x-map(p-e.yxy).x,map(p+e.yyx).x-map(p-e.yyx).x)); }
float3 env(float3 d){
  float3 c=lerp(float3(.55,.16,.10),float3(.16,.06,.46),saturate(d.y*-.6+.5)); c+=float3(.55,.10,.34)*saturate(d.x)*.7;
  c+=2.6*smoothstep(.55,.72,-d.y)*smoothstep(.75,.45,abs(d.x+.15)); c+=float3(1.5,1.35,1.9)*smoothstep(.09,.03,abs(d.x+.72))*smoothstep(.8,.5,abs(d.y)); c+=float3(1.7,.9,.7)*smoothstep(.07,.02,abs(d.x-.80))*smoothstep(.7,.4,abs(d.y)); return c; }
float3 look(float2 px,float2 uv){
  float2 u=(px-tint.xy)/tint.z; float3 bg=T.SampleLevel(S,uv,0).rgb; if(dot(u,u)>6.3) return bg;
  float3 ro=float3(0,0,-5), rd=normalize(float3(u,5)); float t=2.6; float2 h=0; bool hit=false; float near=9;
  [loop] for(int i=0;i<120;i++){ h=map(turn(ro+rd*t)); near=min(near,h.x); if(h.x<.0012){hit=true;break;} t+=h.x*.8; if(t>7.5) break; }
  if(!hit) return bg;
  float3 n=back(nor(turn(ro+rd*t))), v=-rd, l=reflect(rd,n); float nv=saturate(dot(n,v)), fr=.05+.95*pow(1-nv,3.2); float3 e=env(l); float key=saturate(dot(n,normalize(float3(-.45,-.8,-.55))));
  float3 q=turn(ro+rd*t), L=normalize(turn(normalize(float3(-.45,-.8,-.75)))); float sh=1, w=.03; [loop] for(int m=0;m<18;m++){ float d=map(q+L*w).x; sh=min(sh,7*d/w); w+=clamp(d,.012,.09); if(sh<.02||w>1) break; } sh=saturate(sh);
  float lit=.40+.63*key*(.30+.70*sh); float2 a=q.xy/max(length(q.xy),.2); float m1=smoothstep(-.35,.95,dot(a,float2(.70711,.70711)));
  float3 paper=h.y>.5&&h.y<1.5?lerp(float3(.95,.53,.41),float3(.80,.29,.42),m1):float3(.955,.925,.860);
  return paper*lit+e*fr*.10; // matte paper, like the icon
}
float4 logo(V i):SV_Target{ float3 c=0; [loop] for(int k=0;k<4;k++){ float2 j=float2(k&1,k>>1)*.5-.25, p=i.pos.xy+j; c+=look(p,p/float2(1080,1920)); } return float4(c*.25,1); }";
}
