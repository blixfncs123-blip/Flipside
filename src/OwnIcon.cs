using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Flipside;

/// <summary>Pictures somebody picked for apps in the dock. Each is kept as a copy next to the settings, so moving or deleting the original does no harm.</summary>
public static class OwnIcon
{
    const int Side = 256; static readonly string dir = Path.Combine(Config.Dir, "Icons"); static readonly ConcurrentDictionary<string, bool> there = new(); static readonly ConcurrentDictionary<string, string> plain = new();

    // folders named after a version are left out, or the picture would be gone after the app's next update
    static string KeyOf(AppItem i) { var k = i.Aumid ?? i.Exe ?? i.Launch; return k == null ? null : plain.GetOrAdd(k, s => Regex.Replace(s, @"\\(app-)?\d+(\.\d+)+(?=\\)", @"\*").ToLowerInvariant()) + (i.Who is { Length: > 0 } w ? "|" + w.ToLowerInvariant() : ""); }
    /// <summary>The picture picked for this app, or null.</summary>
    public static string Of(AppItem i)
    {
        var all = Config.I.OwnIcons; if (all.Count == 0 || KeyOf(i) is not { } k || !all.TryGetValue(k, out var f)) return null;
        f = Path.Combine(dir, Path.GetFileName(f)); return there.GetOrAdd(f, File.Exists) ? f : null;
    }
    public static bool Mine(string path) => path.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase);

    public static void Set(AppItem i, string from)
    {
        if (KeyOf(i) is not { } k) return; string name = null;
        if (from != null) { name = Guid.NewGuid().ToString("N") + ".png"; Directory.CreateDirectory(dir); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(Side, Side, 96, 96, PixelFormats.Bgra32, null, Read(from), Side * 4))); using var f = File.Create(Path.Combine(dir, name)); e.Save(f); }
        // a new list instead of a change in the old one, because the drawing reads it too
        var all = new Dictionary<string, string>(Config.I.OwnIcons); all.Remove(k, out var old); if (name != null) all[k] = name; Config.I.OwnIcons = all; Config.Changed(); Ui.Post(App.RedrawAll);
        if (old != null) try { File.Delete(Path.Combine(dir, Path.GetFileName(old))); } catch (Exception e) { Log.Write("old icon: " + e.Message); }
    }
    public static void Pick(AppItem i)
    {
        var t = new Thread(() =>
        {
            try
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = L.T("Choose an icon"), Filter = "Pictures, icons, apps|*.png;*.ico;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.exe;*.lnk", DereferenceLinks = false }; if (d.ShowDialog() != true) return;
                try { Set(i, d.FileName); } catch (Exception e) { Log.Write("own icon: " + e.Message); MessageBox.Show(L.T("Flipside can't read that picture. Try a PNG or JPG."), "Flipside"); }
            }
            catch (Exception e) { Log.Write("own icon: " + e.Message); }
        }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start();
    }

    /// <summary>One of our own copies as pixels.</summary>
    public static byte[] Load(string path) { using var s = File.OpenRead(path); return Pixels(new FormatConvertedBitmap(BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0), Side, Side); }
    static byte[] Pixels(BitmapSource b, int w, int h) { var q = new byte[w * h * 4]; b.CopyPixels(new Int32Rect(0, 0, w, h), q, w * 4, 0); return q; }

    /// <summary>Any picture as a 256 pixel square. A photo is cut to a square from its middle, a drawing with see-through parts is kept whole.</summary>
    public static byte[] Read(string file)
    {
        if (Path.GetExtension(file).ToLowerInvariant() is ".exe" or ".lnk") return Icons.Load(file) ?? throw new Exception("no icon in it");
        BitmapSource b; using (var s = File.OpenRead(file)) { var d = BitmapDecoder.Create(s, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad); b = d is IconBitmapDecoder ? d.Frames.OrderByDescending(f => f.PixelWidth).ThenByDescending(f => f.Format.BitsPerPixel).First() : d.Frames[0]; }
        int turn = 0; try { if ((b as BitmapFrame)?.Metadata is BitmapMetadata m && m.GetQuery("System.Photo.Orientation") is ushort o) turn = o switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 }; } catch { } // photos from a phone often lie on their side
        if (turn != 0) b = new TransformedBitmap(b, new RotateTransform(turn)); b = new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0); int w = b.PixelWidth, h = b.PixelHeight, small = Math.Min(w, h);
        if (w != h && Solid(b)) { b = new CroppedBitmap(b, new Int32Rect((w - small) / 2, (h - small) / 2, small, small)); w = h = small; }
        double z = (double)Side / Math.Max(w, h); b = new FormatConvertedBitmap(new TransformedBitmap(b, new ScaleTransform(z, z)), PixelFormats.Bgra32, null, 0);
        int tw = Math.Min(Side, b.PixelWidth), th = Math.Min(Side, b.PixelHeight), x = (Side - tw) / 2, y = (Side - th) / 2; var p = Pixels(b, tw, th); var q = new byte[Side * Side * 4]; for (int j = 0; j < th; j++) Buffer.BlockCopy(p, j * tw * 4, q, ((y + j) * Side + x) * 4, tw * 4); return q;
    }
    static bool Solid(BitmapSource b) { double z = 32.0 / Math.Max(b.PixelWidth, b.PixelHeight); var s = z < 1 ? new TransformedBitmap(b, new ScaleTransform(z, z)) : b; var p = Pixels(s, s.PixelWidth, s.PixelHeight); for (int i = 3; i < p.Length; i += 4) if (p[i] < 250) return false; return true; }
}
