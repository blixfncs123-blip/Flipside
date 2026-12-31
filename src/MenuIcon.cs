using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct2D1;
using Vortice.Mathematics;
using GradientStop = Vortice.Direct2D1.GradientStop;
using BezierSegment = Vortice.Direct2D1.BezierSegment;

namespace Flipside;

/// <summary>The little picture at the left end of the menu bar. It can wear Flipside's own mark, a Windows or Apple logo, or a picture of the user's choosing,
/// in colour or as a single black or white mark that stays readable over any wallpaper.</summary>
public static class MenuIcon
{
    static ID2D1Bitmap custom; static string customKey;

    public static void Draw(Surface on, float x, float y, float s, bool darkInk)
    {
        var c = Config.I; Color4 ink = darkInk ? new Color4(.07f, .07f, .09f, .90f) : new Color4(1, 1, 1, .97f);
        string kind = c.MenuIcon ?? "Flipside";
        if (kind == "Custom")
        {
            var pic = CustomBitmap(c.MenuIconPath, c.MenuIconColour, darkInk); if (pic != null) { on.ImagePublic(pic, x, y, s, s); return; }
            kind = "Flipside";
        }
        if (kind == "Windows") { Windows(on, x, y, s, c.MenuIconColour, ink); return; }
        if (kind == "macOS") { Apple(on, x, y, s, c.MenuIconColour, ink); return; }
        if (c.MenuIconColour) on.ImagePublic(Logo.Small, x, y, s, s); else Orbit(on, x, y, s, ink);
    }

    static void Windows(Surface on, float x, float y, float s, bool colour, Color4 ink)
    {
        int[] brand = { 0xF25022, 0x7FBA00, 0x00A4EF, 0xFFB900 }; float gap = s * .085f, q = (s - gap) / 2;
        for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++)
        {
            int k = brand[j * 2 + i]; Color4 c = colour ? new Color4(((k >> 16) & 255) / 255f, ((k >> 8) & 255) / 255f, (k & 255) / 255f, 1) : ink;
            on.FillPublic(x + i * (q + gap), y + j * (q + gap), q, q, q * .08f, c);
        }
    }

    static void Orbit(Surface on, float x, float y, float s, Color4 ink)
    {
        float cx = x + s * .5f, cy = y + s * .5f, r = s * .355f; on.StrokePublic(cx - r, cy - r, r * 2, r * 2, r, ink, s * .155f);
        on.FillPublic(cx - s * .10f, cy - s * .10f, s * .20f, s * .20f, s * .10f, ink);
    }

    static ID2D1PathGeometry Path(Action<ID2D1GeometrySink> build) { var g = Gpu.D2F.CreatePathGeometry(); using (var k = g.Open()) { build(k); k.Close(); } return g; }

    /// <summary>An apple with a bite, drawn as two smooth shapes so it stays sharp at any size.</summary>
    static void Apple(Surface on, float x, float y, float s, bool colour, Color4 ink)
    {
        using var body = Path(k =>
        {
            k.BeginFigure(new Vector2(50, 31), FigureBegin.Filled);
            k.AddBezier(new BezierSegment(new Vector2(41, 24), new Vector2(25, 24), new Vector2(16, 39))); k.AddBezier(new BezierSegment(new Vector2(7, 54), new Vector2(10, 77), new Vector2(24, 89)));
            k.AddBezier(new BezierSegment(new Vector2(34, 98), new Vector2(43, 91), new Vector2(50, 91))); k.AddBezier(new BezierSegment(new Vector2(57, 91), new Vector2(66, 98), new Vector2(76, 89)));
            k.AddBezier(new BezierSegment(new Vector2(86, 81), new Vector2(90, 70), new Vector2(91, 62))); k.AddBezier(new BezierSegment(new Vector2(83, 61), new Vector2(77, 55), new Vector2(77, 47)));
            k.AddBezier(new BezierSegment(new Vector2(77, 39), new Vector2(82, 33), new Vector2(89, 30))); k.AddBezier(new BezierSegment(new Vector2(83, 21), new Vector2(72, 20), new Vector2(62, 25)));
            k.AddBezier(new BezierSegment(new Vector2(57, 28), new Vector2(53, 30), new Vector2(50, 31))); k.EndFigure(FigureEnd.Closed);
        });
        using var leaf = Path(k =>
        {
            k.BeginFigure(new Vector2(52, 24), FigureBegin.Filled);
            k.AddBezier(new BezierSegment(new Vector2(52, 15), new Vector2(60, 8), new Vector2(74, 7))); k.AddBezier(new BezierSegment(new Vector2(74, 17), new Vector2(66, 24), new Vector2(52, 24))); k.EndFigure(FigureEnd.Closed);
        });
        var dc = Gpu.Dc; var old = dc.Transform; dc.Transform = Matrix3x2.CreateScale(s / 100f) * Matrix3x2.CreateTranslation(x, y) * old;
        if (colour)
        {
            using var stops = dc.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = new Color4(1f, .56f, .32f, 1) }, new GradientStop { Position = .52f, Color = new Color4(.91f, .32f, .48f, 1) }, new GradientStop { Position = 1, Color = new Color4(.43f, .38f, .98f, 1) } });
            using var br = dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(12, 6), new Vector2(86, 94)), stops);
            dc.FillGeometry(body, br); dc.FillGeometry(leaf, br);
        }
        else { var br = on.BrushPublic(ink); dc.FillGeometry(body, br); dc.FillGeometry(leaf, br); }
        dc.Transform = old;
    }

    // ---------- a picture from the user's own files ----------

    static ID2D1Bitmap CustomBitmap(string path, bool colour, bool darkInk)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        long stamp = 0; try { stamp = File.GetLastWriteTimeUtc(path).Ticks; } catch { }
        string key = path + "|" + stamp + "|" + (colour ? "colour" : darkInk ? "black" : "white");
        if (key == customKey) return custom;
        custom?.Dispose(); custom = null; customKey = key;
        try { var (px, w, h) = Pixels(path, colour, darkInk); custom = Icons.Upload(px, w, h); }
        catch (Exception e) { Log.Write("menu icon: " + e.Message); }
        return custom;
    }

    /// <summary>Turns a PNG, JPG, ICO or BMP into pixels ninety-six across at most. For black and white, the transparent parts (or, on an opaque picture, everything unlike its corners) become one solid ink colour.</summary>
    static (byte[] px, int w, int h) Pixels(string path, bool colour, bool darkInk)
    {
        BitmapSource frame; using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            frame = BitmapDecoder.Create(f, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        double k = Math.Min(1, 96.0 / Math.Max(frame.PixelWidth, frame.PixelHeight)); int w = Math.Max(1, (int)Math.Round(frame.PixelWidth * k)), h = Math.Max(1, (int)Math.Round(frame.PixelHeight * k));
        BitmapSource src = frame; if (k < 1) src = new TransformedBitmap(src, new ScaleTransform(k, k)); src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        w = src.PixelWidth; h = src.PixelHeight; var a = new byte[w * h * 4]; src.CopyPixels(a, w * 4, 0); var o = new byte[a.Length];
        if (colour)
        {
            for (int i = 0; i < a.Length; i += 4) { int al = a[i + 3]; o[i] = (byte)(a[i] * al / 255); o[i + 1] = (byte)(a[i + 1] * al / 255); o[i + 2] = (byte)(a[i + 2] * al / 255); o[i + 3] = (byte)al; }
            return (o, w, h);
        }
        // An opaque picture (or one with a filled background) is cut out by comparing each pixel with the colour along its rim. A picture with a clear rim uses its own transparency.
        int b = 0, g = 0, r = 0, n = 0;
        for (int x = 0; x < w; x++) for (int y = 0; y < h; y++)
        {
            if (x != 0 && y != 0 && x != w - 1 && y != h - 1) continue; int i = (y * w + x) * 4; if (a[i + 3] < 200) continue; b += a[i]; g += a[i + 1]; r += a[i + 2]; n++;
        }
        bool cut = n > 0; int bgB = cut ? b / n : 255, bgG = cut ? g / n : 255, bgR = cut ? r / n : 255;
        int tint = darkInk ? 0 : 255;
        for (int i = 0; i < a.Length; i += 4)
        {
            int al = a[i + 3], m = al; if (cut)
            {
                int d = Math.Max(Math.Abs(a[i] - bgB), Math.Max(Math.Abs(a[i + 1] - bgG), Math.Abs(a[i + 2] - bgR))); m = Math.Clamp(d * 3, 0, 255) * al / 255;
            }
            byte q = (byte)(m * tint / 255); o[i] = o[i + 1] = o[i + 2] = q; o[i + 3] = (byte)m;
        }
        return (o, w, h);
    }
}
