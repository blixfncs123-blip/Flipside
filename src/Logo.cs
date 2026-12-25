using System.Windows.Media.Imaging;
using Vortice.Direct2D1;
using Vortice.DXGI;

namespace Flipside;

/// <summary>Flipside's own icon, for the bar at the top, the About page and anywhere else it introduces itself.</summary>
public static class Logo
{
    public static BitmapSource Read(string name) { using var s = typeof(Logo).Assembly.GetManifestResourceStream(name); var b = BitmapFrame.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad); b.Freeze(); return b; }
    static BitmapSource picture; public static BitmapSource Picture => picture ??= Read("Logo.png");
    static ID2D1Bitmap small;
    /// <summary>The small one for the glass panels. Only ask for it while drawing.</summary>
    public static unsafe ID2D1Bitmap Small
    {
        get
        {
            if (small != null) return small; var b = new FormatConvertedBitmap(Read("LogoSmall.png"), System.Windows.Media.PixelFormats.Pbgra32, null, 0); int w = b.PixelWidth, h = b.PixelHeight; var px = new byte[w * h * 4]; b.CopyPixels(px, w * 4, 0);
            fixed (byte* p = px) return small = Gpu.Dc.CreateBitmap(new Vortice.Mathematics.SizeI(w, h), (IntPtr)p, (uint)(w * 4), new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied)));
        }
    }
}
