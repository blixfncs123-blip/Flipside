using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using K = Flipside.SettingsWindow;
using Path = System.Windows.Shapes.Path;

namespace Flipside;

/// <summary>Teaches hot corners by doing it: one corner glows, you push the mouse into it, then you choose what it does.</summary>
public sealed class CornerTour : Window
{
    static CornerTour win; readonly int corner; readonly Grid root = new(); readonly StackPanel card = new(); readonly Border glow; readonly Path arrow; bool found;
    static readonly Color Blue = Color.FromRgb(47, 124, 246), Green = Color.FromRgb(61, 179, 95);

    public static void Open() => K.Run(() =>
    {
        if (win != null) { win.Activate(); return; } int c = Corners.Free(Gpu.Main); if (c < 0) { App.OpenSettings("Desktop & Dock"); return; }
        try { win = new CornerTour(c); win.Show(); win.Activate(); Corners.Learn(i => K.Run(() => { if (win != null && i == win.corner) win.Found(); })); } catch (Exception e) { Log.Write("corner tour: " + e); Corners.Learn(null); win?.Close(); win = null; }
    });

    static SolidColorBrush W(double a) => new(Color.FromArgb((byte)(a * 255), 255, 255, 255));
    static RadialGradientBrush Light(Color c) => new(new GradientStopCollection { new(Color.FromArgb(235, c.R, c.G, c.B), 0), new(Color.FromArgb(110, c.R, c.G, c.B), .4), new(Color.FromArgb(0, c.R, c.G, c.B), 1) });
    bool Right => corner % 2 == 1; bool Low => corner >= 2;

    CornerTour(int c)
    {
        corner = c; Title = "Flipside hot corners"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = new SolidColorBrush(Color.FromArgb(150, 6, 7, 10)); Topmost = true; ShowInTaskbar = false; Foreground = Brushes.White; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 14; UseLayoutRounding = true;
        SourceInitialized += (_, _) => { var m = Gpu.Main.Mon; N.SetWindowPos(new WindowInteropHelper(this).Handle, 0, m.L, m.T, m.W, m.H, N.SWP_NOZORDER | N.SWP_NOACTIVATE); };
        var h = Right ? HorizontalAlignment.Right : HorizontalAlignment.Left; var v = Low ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        glow = new Border { Width = 520, Height = 520, CornerRadius = new CornerRadius(260), Background = Light(Blue), HorizontalAlignment = h, VerticalAlignment = v, Margin = new Thickness(Right ? 0 : -260, Low ? 0 : -260, Right ? -260 : 0, Low ? -260 : 0), RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform(1, 1), IsHitTestVisible = false }; root.Children.Add(glow);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) glow.RenderTransform.BeginAnimation(p, new DoubleAnimation(.72, 1.08, TimeSpan.FromMilliseconds(850)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        // a pretend mouse that keeps showing the way
        var go = new TranslateTransform(); arrow = new Path { Data = Geometry.Parse("M0,0 L0,30 L7,23.5 L11.5,34 L16.5,32 L12,21.8 L21.5,21.5 Z"), Fill = Brushes.White, Stroke = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)), StrokeThickness = 1.4, HorizontalAlignment = h, VerticalAlignment = v, Margin = new Thickness(Right ? 0 : 2, Low ? 0 : 2, Right ? 2 : 0, Low ? 2 : 0), RenderTransform = go, IsHitTestVisible = false }; root.Children.Add(arrow);
        void Fly(DependencyProperty p, double from) { var k = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever }; k.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero))); k.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(350)))); k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1450)), new CubicEase { EasingMode = EasingMode.EaseInOut })); k.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2600)))); go.BeginAnimation(p, k); }
        Fly(TranslateTransform.XProperty, Right ? -430 : 430); Fly(TranslateTransform.YProperty, Low ? -270 : 270);
        root.Children.Add(new Border { Width = 520, Padding = new Thickness(34, 28, 34, 26), CornerRadius = new CornerRadius(26), Background = new SolidColorBrush(Color.FromArgb(238, 26, 27, 33)), BorderThickness = new Thickness(1), BorderBrush = new LinearGradientBrush(Color.FromArgb(120, 255, 255, 255), Color.FromArgb(24, 255, 255, 255), 90), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = card, Effect = new DropShadowEffect { BlurRadius = 50, ShadowDepth = 10, Opacity = .5 } });
        Content = root; KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); }; Closed += (_, _) => { win = null; Corners.Learn(null); }; First();
    }

    string Where => Corners.Names[corner].ToLowerInvariant();
    void Words(string head, string text)
    {
        card.Children.Clear(); card.Children.Add(new TextBlock { Text = head, FontSize = 25, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
        card.Children.Add(new TextBlock { Text = text, Foreground = W(.72), FontSize = 15, LineHeight = 21, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 9, 0, 18) }); card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
    }
    static FrameworkElement Push(string s, bool main, Action a)
    {
        var t = new TextBlock { Text = s, FontSize = 14, FontWeight = main ? FontWeights.SemiBold : FontWeights.Normal, Foreground = main ? Brushes.Black : Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var b = new Border { Child = t, Height = 40, MinWidth = 120, Padding = new Thickness(18, 0, 18, 1), Margin = new Thickness(5), CornerRadius = new CornerRadius(20), Background = main ? Brushes.White : W(.13) }; b.MouseEnter += (_, _) => b.Opacity = .82; b.MouseLeave += (_, _) => b.Opacity = 1; var f = K.Flat(b, a); System.Windows.Automation.AutomationProperties.SetName(f, s); return f;
    }
    static WrapPanel Line(params FrameworkElement[] e) { var p = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; foreach (var x in e) p.Children.Add(x); return p; }

    void First()
    {
        Words("Push your mouse into the glowing corner", $"Go all the way to the {Where} edge of the screen and hold it there for a moment."); card.Children.Add(Line(Push("Skip", false, Close)));
    }
    void Found()
    {
        if (found) return; found = true; arrow.Visibility = Visibility.Collapsed; glow.Background = Light(Green); Words("That's a hot corner!", $"What should the {Where} corner do?");
        card.Children.Add(Line(Corners.Choices.Skip(1).Select(c => Push(c, c == Corners.Of(corner), () => Chosen(c))).ToArray()));
    }
    void Chosen(string what)
    {
        Corners.Set(corner, what); Words("You're all set", $"Push into the {Where} corner any time for \u201C{what}\u201D. To change it, go to Settings, then Desktop & Dock."); card.Children.Add(Line(Push("Set more corners", false, () => { Close(); App.OpenSettings("Desktop & Dock"); }), Push("Done", true, Close)));
    }

    /// <summary>Only for the test script: "pick Search", "close" or "shot file", which draws this window alone.</summary>
    public static void Test(string s) => K.Run(() =>
    {
        if (win == null) { Log.Write("tour isn't open"); return; } int i = s.IndexOf(' '); string c = i < 0 ? s : s[..i], a = i < 0 ? "" : s[(i + 1)..];
        if (c == "pick") win.Chosen(a); else if (c == "close") win.Close();
        else if (c == "shot") { var v = new DrawingVisual(); double w = win.ActualWidth, h = win.ActualHeight; using (var d = v.RenderOpen()) { d.DrawRectangle(new SolidColorBrush(Color.FromRgb(70, 90, 120)), null, new Rect(0, 0, w, h)); d.DrawRectangle(win.Background, null, new Rect(0, 0, w, h)); d.DrawRectangle(new VisualBrush(win.root) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h) }, null, new Rect(0, 0, w, h)); } var r = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32); r.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(r)); using var f = File.Create(a); e.Save(f); }
    });
}
