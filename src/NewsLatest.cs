using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Flipside;

/// <summary>The moving pictures for 1.3.</summary>
public static partial class News
{
    /// <summary>The words are drawn by the same code that writes them on the desktop, so this is exactly what people get.</summary>
    static Stage Sing()
    {
        const double each = 2.3; const int w = (int)Stage.W * 3 / 2, h = (int)Stage.H * 3 / 2; var looks = new[] { ("Blocks", "silk", 0xB48CFF), ("Poster", "retro", 0x5AA9FF), ("Tower", "galaxy", 0x7FE3D0), ("Sketch", "fern", 0xFFD34D) }; var s = new Stage(null) { Long = each * looks.Length };
        var walls = looks.Select(l => { var r = new Rectangle { Width = Stage.W, Height = Stage.H }; Stage.Paper(l.Item2, r); return s.Put(r, 0, 0); }).ToArray(); var to = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null); s.Put(new Image { Source = to, Width = Stage.W, Height = Stage.H, Stretch = Stretch.Fill }, 0, 0); Panel.SetZIndex(s.Children[^1], 5);
        Verse.Reel reel = null; bool broken = false; s.Unloaded += (_, _) => { reel?.Dispose(); reel = null; };
        s.Step = t =>
        {
            int k = Math.Min((int)(t / each), looks.Length - 1); double q = t - k * each; for (int i = 0; i < walls.Length; i++) { bool next = i == (k + 1) % walls.Length; Panel.SetZIndex(walls[i], next ? 2 : i == k ? 1 : 0); walls[i].Opacity = i == k ? 1 : next ? Stage.In(q, each - .3, .3) : 0; }
            if (broken || !s.IsLoaded && !Stage.Now) return; try { reel ??= new Verse.Reel(looks.Select(l => (l.Item1, l.Item3)).ToArray(), w, h); reel.Draw(k, q, (float)(1 - Stage.In(q, each - .3, .25)), to); } catch (Exception e) { broken = true; Log.Write("what's new lyrics: " + e.Message); } // the wallpapers go on without the words
        }; return s;
    }

    /// <summary>A desktop nobody touches, and then the clock in three of its looks.</summary>
    static Stage Locked()
    {
        const double each = 2.4, before = 1.6; var looks = new[] { ("silk", "Segoe UI Variable Display, Segoe UI", "Glass", 0xFFFFFF, false), ("petals", "Segoe Print", "Solid", 0xFF7A6B, false), ("galaxy", "Segoe UI Variable Display, Segoe UI", "Outline", 0xFFFFFF, true) }; var s = new Stage("silk") { Long = before + each * looks.Length + .5 }; var cu = L.Culture; var now = DateTime.Now; string time = now.ToString(Config.I.Clock24 ? "HH:mm" : "h:mm", cu), day = now.ToString("dddd", cu) + "  " + L.Date(now);
        var desk = new Canvas { Width = Stage.W, Height = Stage.H }; s.Put(desk, 0, 0); var win = Stage.Glass(300, 150, 12); win.Background = Stage.B(0xF3F3F5, .96); win.Child = Lines(0x1B1B1E, 120, 236, 214, 250); Canvas.SetLeft(win, 196); Canvas.SetTop(win, 54); desk.Children.Add(win); var dock = Stage.Glass(268, 54, 17); Canvas.SetLeft(dock, (Stage.W - 268) / 2); Canvas.SetTop(dock, Stage.H - 64); desk.Children.Add(dock); for (int i = 0; i < 6; i++) { var a = Tile(36, apps[i]); Canvas.SetLeft(a, (Stage.W - 268) / 2 + 11 + i * 42); Canvas.SetTop(a, Stage.H - 55); desk.Children.Add(a); }
        var all = looks.Select(l =>
        {
            var c = new Canvas { Width = Stage.W, Height = Stage.H, Opacity = 0, ClipToBounds = true }; void Add(UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); } var r = new Rectangle { Width = Stage.W, Height = Stage.H }; Stage.Paper(l.Item1, r); Add(r, 0, 0);
            Add(new Rectangle { Width = Stage.W, Height = Stage.H, Fill = new LinearGradientBrush(Color.FromArgb((byte)(l.Item5 ? 15 : 80), 0, 0, 0), Color.FromArgb((byte)(l.Item5 ? 110 : 66), 0, 0, 0), 90) }, 0, 0);
            var g = new FormattedText(time, cu, FlowDirection.LeftToRight, new Typeface(new FontFamily(l.Item2), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 104, Brushes.White, 1).BuildGeometry(new Point(0, 0)); var b = g.Bounds; double x = l.Item5 ? 34 : (Stage.W - b.Width) / 2, y = l.Item5 ? Stage.H - 38 - b.Height : 84; g = Geometry.Combine(g, Geometry.Empty, GeometryCombineMode.Union, new TranslateTransform(x - b.X, y - b.Y)); g.Freeze();
            Brush ink = Stage.B(l.Item4, .96); if (l.Item3 == "Glass") { var soft = new Rectangle { Width = Stage.W * 1.1, Height = Stage.H * 1.1, Effect = new BlurEffect { Radius = 14 } }; Stage.Paper(l.Item1, soft); var cut = new Canvas { Width = Stage.W, Height = Stage.H, Clip = g }; Canvas.SetLeft(soft, -Stage.W * .05); Canvas.SetTop(soft, -Stage.H * .05); cut.Children.Add(soft); cut.Children.Add(new Rectangle { Width = Stage.W, Height = Stage.H, Fill = Stage.B(0xFFFFFF, .34) }); Add(cut, 0, 0); ink = new LinearGradientBrush(Color.FromArgb(242, 255, 255, 255), Color.FromArgb(110, 255, 255, 255), 80); }
            Add(l.Item3 == "Solid" ? new Path { Data = g, Fill = ink } : new Path { Data = g, Stroke = ink, StrokeThickness = l.Item3 == "Glass" ? 1.1 : 1.8 }, 0, 0); L.Raw = true; var d = Stage.Say(day, 14, .95, true); L.Raw = false; d.Width = 400; d.TextAlignment = l.Item5 ? TextAlignment.Left : TextAlignment.Center; Add(d, l.Item5 ? 36 : (Stage.W - 400) / 2, y - 32); return s.Put(c, 0, 0);
        }).ToArray();
        s.Step = t =>
        {
            double end = before + each * all.Length, up = Stage.In(t, before - .1, .5); desk.RenderTransformOrigin = new Point(.5, .5); double z = 1 - .04 * up + .04 * Stage.In(t, end, .4); desk.RenderTransform = new ScaleTransform(z, z);
            for (int i = 0; i < all.Length; i++) { double a = before + i * each; all[i].Opacity = Math.Clamp(Stage.In(t, a - .1, .5) - (i == all.Length - 1 ? Stage.In(t, end, .4) : t > a + each + .5 ? 1 : 0), 0, 1); }
        }; return s;
    }

    /// <summary>Right-click, Change icon, and a photo takes the place of the old one.</summary>
    static Stage NewIcon()
    {
        const double U = 48, G = 12; var s = new Stage("dunes") { Long = 8 }; double len = 5 * U + 4 * G + 28, x0 = (Stage.W - len) / 2, y0 = Stage.H - U - 28 - 12; s.Put(Stage.Glass(len, U + 28, 22), x0, y0); string[] syms = { "\uE8B7", "\uE8BD", "\uE8D6", "\uE787", "\uE713" }; const int pick = 2; double px = x0 + 14 + pick * (U + G); Border old = null;
        for (int i = 0; i < 5; i++) { var b = Tile(U, apps[i]); b.Child = Stage.Sym(syms[i], 22); s.Put(b, x0 + 14 + i * (U + G), y0 + 14); if (i == pick) old = b; }
        Rectangle Photo(string id, double u, double r) { var q = new Rectangle { Width = u, Height = u, RadiusX = r, RadiusY = r }; Stage.Paper(id, q); return q; } var mine = s.Put(Photo("petals", U, U * .3), px, y0 + 14); mine.RenderTransformOrigin = old.RenderTransformOrigin = new Point(.5, .5);
        var rows = new StackPanel { Margin = new Thickness(5) }; var items = new[] { "Open", "Remove from Dock", "Put in a folder…", "Change icon…" }.Select(w => { var t = Stage.Say(w, 12.5); t.Margin = new Thickness(11, 0, 8, 1); var b = new Border { Height = 25, CornerRadius = new CornerRadius(7), Child = t }; rows.Children.Add(b); return b; }).ToArray(); double mx = px + U / 2 - 92, my = y0 - 118; var menu = s.Put(Stage.Glass(184, 112, 13, rows), mx, my); menu.Background = Stage.B(0x14161C, .9);
        var pics = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 34, 0, 0) }; foreach (var id in new[] { "eclipse", "petals", "marble", "retro" }) { var p = Photo(id, 78, 10); p.Margin = new Thickness(0, 0, 12, 0); pics.Children.Add(p); } var head = Stage.Say("Choose an icon", 13, 1, true); head.VerticalAlignment = VerticalAlignment.Top; head.Margin = new Thickness(17, 9, 0, 0); var both = new Grid(); both.Children.Add(head); both.Children.Add(pics); double bx = (Stage.W - 382) / 2, by = 36; var box = s.Put(Stage.Glass(382, 130, 16, both), bx, by); box.Background = Stage.B(0x1E2026, .96); var ring = s.Put(new Border { Width = 86, Height = 86, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(3), BorderBrush = SettingsWindow.Blue }, bx + 16 + 90 - 3, by + 34 - 3); var mouse = s.Put(Stage.Mouse(), 0, 0);
        s.Step = t =>
        {
            double go = Stage.In(t, .3, .8), up = Stage.In(t, 1.7, .6), over = Stage.In(t, 3.1, .8), off = Stage.In(t, 4.6, .8); double x = Stage.Mix(Stage.Mix(Stage.Mix(Stage.Mix(500, px + 26, go), mx + 70, up), bx + 146, over), 560, off), y = Stage.Mix(Stage.Mix(Stage.Mix(Stage.Mix(120, y0 + 38, go), my + 93, up), by + 76, over), 190, off); Stage.At(mouse, x, y);
            double m = Stage.In(t, 1.2, .25) - Stage.In(t, 2.6, .2), f = Stage.In(t, 2.75, .3) - Stage.In(t, 4.3, .25); menu.Opacity = Math.Clamp(m, 0, 1); box.Opacity = Math.Clamp(f, 0, 1); box.RenderTransformOrigin = new Point(.5, .5); double z = .94 + .06 * f; box.RenderTransform = new ScaleTransform(z, z); ring.Opacity = t is > 3.95 and < 4.5 ? Math.Clamp(f, 0, 1) : 0;
            for (int i = 0; i < items.Length; i++) items[i].Background = t > 1.75 && (int)Math.Floor((y - my - 5) / 25) == i ? SettingsWindow.Blue : Brushes.Transparent;
            double on = Stage.In(t, 4.5, .3) - Stage.In(t, 7.6, .3), pop = 1 + .22 * Math.Sin(Math.PI * Math.Clamp((t - 4.5) / .5, 0, 1)); mine.Opacity = Math.Clamp(on, 0, 1); old.Opacity = 1 - mine.Opacity; mine.RenderTransform = new ScaleTransform(pop, pop);
        }; return s;
    }

    /// <summary>The list of apps, where every click puts one in the dock.</summary>
    static Stage Picking()
    {
        const double U = 40, G = 10; var s = new Stage("tide") { Long = 7.4 }; var names = new[] { ("Photos", "\uE8B9", 0x4AA8FF), ("Music", "\uE8D6", 0xE0607A), ("Mail", "\uE715", 0x2BB3C0), ("Calendar", "\uE787", 0xFFB340), ("Maps", "\uE707", 0x3DB35F), ("Camera", "\uE722", 0xA98BFF) }; int[] picks = { 1, 4 };
        Border Icon(int i, double u) { var b = Tile(u, names[i].Item3); b.Child = Stage.Sym(names[i].Item2, u * .46); return b; } const double pw = 520, cw = pw / 6; double bx = (Stage.W - pw) / 2, by = 30; var head = Stage.Say("Click the apps you want in the dock", 15, .6); head.VerticalAlignment = VerticalAlignment.Top; head.Margin = new Thickness(18, 12, 0, 0); s.Put(Stage.Glass(pw, 150, 20, head), bx, by); s.Put(new Rectangle { Width = pw - 28, Height = 1, Fill = Stage.B(0xFFFFFF, .15) }, bx + 14, by + 44);
        var ticks = new Border[names.Length]; for (int i = 0; i < names.Length; i++) { double cx = bx + i * cw + cw / 2; s.Put(Icon(i, 46), cx - 23, by + 58); var t = Stage.Say(names[i].Item1, 12); t.Width = cw; t.TextAlignment = TextAlignment.Center; s.Put(t, cx - cw / 2, by + 112); var k = ticks[i] = s.Put(new Border { Width = 19, Height = 19, CornerRadius = new CornerRadius(9.5), Background = SettingsWindow.Blue, Child = Stage.Sym("\uE73E", 10), RenderTransformOrigin = new Point(.5, .5) }, cx + 12, by + 52); k.Opacity = 0; }
        var dock = s.Put(Stage.Glass(100, U + 24, 20), 0, Stage.H - U - 24 - 12); var kept = new[] { (0, -1), (3, -1), (2, -1), (picks[0], 0), (picks[1], 1) }.Select(p => (e: s.Put(Icon(p.Item1, U), 0, Stage.H - U - 24), p.Item2)).ToArray(); foreach (var k in kept) k.e.RenderTransformOrigin = new Point(.5, 1); foreach (var i in new[] { 0, 2, 3 }) ticks[i].Opacity = 1; var mouse = s.Put(Stage.Mouse(), 0, 0); double[] hit = { 1.6, 3.1 };
        s.Step = t =>
        {
            double X(int i) => bx + i * cw + cw / 2 + 4; double go = Stage.In(t, .5, .9), next = Stage.In(t, 2.2, .75), off = Stage.In(t, 3.9, .8); Stage.At(mouse, Stage.Mix(Stage.Mix(Stage.Mix(60, X(picks[0]), go), X(picks[1]), next), 640, off), Stage.Mix(Stage.Mix(230, by + 84, go), 214, off)); double back = Stage.In(t, 7, .35); double In(int i) => Math.Clamp(Stage.In(t, hit[i], .4) - back, 0, 1);
            for (int i = 0; i < 2; i++) { double p = In(i), z = .5 + .5 * p; ticks[picks[i]].Opacity = p; ticks[picks[i]].RenderTransform = new ScaleTransform(z, z); } double n = kept.Sum(k => k.Item2 < 0 ? 1 : In(k.Item2)), w = n * (U + G) - G + 24, x = (Stage.W - w) / 2; dock.Width = w; Canvas.SetLeft(dock, x); x += 12;
            foreach (var (e, i) in kept) { double p = i < 0 ? 1 : In(i); e.RenderTransform = new ScaleTransform(Math.Max(.01, p), Math.Max(.01, p)); e.Opacity = p; Canvas.SetLeft(e, x - U * (1 - p) / 2); x += (U + G) * p; }
        }; return s;
    }

    /// <summary>A window takes the whole screen, and the bar only comes back when the mouse asks for it.</summary>
    static Stage HideBar()
    {
        var s = new Stage("graphite") { Long = 7.6 }; var win = s.Put(Stage.Glass(320, 170, 12), 0, 0); win.Background = Stage.B(0xF3F3F5, .98); var lines = Lines(0x1B1B1E, 130, 262, 236, 276, 248, 210); lines.Margin = new Thickness(20, 40, 0, 0); var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(13, 13, 0, 0) }; foreach (var c in new[] { 0xFF5F57, 0xFFBD2E, 0x28C840 }) dots.Children.Add(new Ellipse { Width = 11, Height = 11, Fill = Stage.B(c), Margin = new Thickness(0, 0, 7, 0) }); var both = new Grid { ClipToBounds = true }; both.Children.Add(lines); both.Children.Add(dots); win.Child = both;
        var (bar, icons) = s.Bar(); bar.Background = Stage.B(0x14161C, .86); foreach (var i in new[] { "\uE995", "\uE701", "\uE721", "\uE9E9" }) { var e = Stage.Sym(i, 13); e.Margin = new Thickness(8, 0, 8, 0); icons.Children.Add(e); } L.Raw = true; var clock = Stage.Say(DateTime.Now.ToString(Config.I.Clock24 ? "HH:mm" : "h:mm", L.Culture), 11.5, 1, true); L.Raw = false; clock.Margin = new Thickness(8, 0, 0, 1); icons.Children.Add(clock); var mouse = s.Put(Stage.Mouse(), 0, 0);
        s.Step = t =>
        {
            double go = Stage.In(t, .3, .8), big = Stage.In(t, 1.3, .5) - Stage.In(t, 7, .45), top = Stage.In(t, 2.7, .9), down = Stage.In(t, 5, .8); double wx = Stage.Mix(186, 0, big), wy = Stage.Mix(66, 0, big); win.Width = Stage.Mix(320, Stage.W, big); win.Height = Stage.Mix(170, Stage.H, big); win.CornerRadius = new CornerRadius(12 * (1 - big)); Stage.At(win, wx, wy);
            Stage.At(mouse, Stage.Mix(Stage.Mix(Stage.Mix(430, 239, go), 380, top), 420, down), Stage.Mix(Stage.Mix(Stage.Mix(250, 86, go), 2, top), 190, down)); Canvas.SetTop(bar, -26 * Math.Clamp(Stage.In(t, 1.4, .35) - Stage.In(t, 3.65, .3) + Stage.In(t, 5.7, .35) - Stage.In(t, 7, .35), 0, 1));
        }; return s;
    }
}
