using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using K = Flipside.SettingsWindow;
using Path = System.Windows.Shapes.Path;

namespace Flipside;

/// <summary>A small pretend screen that plays one feature over and over. Everything on it is worked out from the time, so it can be drawn at any moment.</summary>
public class Stage : Canvas
{
    public const double W = 692, H = 300;
    public static readonly DependencyProperty TProperty = DependencyProperty.Register("T", typeof(double), typeof(Stage), new PropertyMetadata(0d, (o, e) => ((Stage)o).Step?.Invoke((double)e.NewValue)));
    public Action<double> Step; public double Long = 6; readonly Rectangle wall = new() { Width = W, Height = H };
    public Stage(string paper)
    {
        Width = W; Height = H; Clip = new RectangleGeometry(new Rect(0, 0, W, H), 18, 18); Background = B(0x20242C); Children.Add(wall); if (paper != null) Paper(paper, wall);
        AnimationClock clock = null; bool held = false; var look = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        look.Tick += (_, _) => { bool hold = Lean.Away || Window.GetWindow(this) is { WindowState: WindowState.Minimized }; if (hold == held || clock == null) return; held = hold; if (hold) clock.Controller.Pause(); else clock.Controller.Resume(); }; // no point in moving with nobody there
        Loaded += (_, _) => { var a = new DoubleAnimation(0, Long, TimeSpan.FromSeconds(Long)) { RepeatBehavior = RepeatBehavior.Forever }; Timeline.SetDesiredFrameRate(a, 30); held = false; ApplyAnimationClock(TProperty, clock = a.CreateClock()); look.Start(); }; Unloaded += (_, _) => { look.Stop(); clock = null; ApplyAnimationClock(TProperty, null); };
    }
    public static bool Now; // draw wallpapers straight away, for the picture files
    static readonly Dictionary<string, BitmapSource> papers = new();
    /// <summary>Lets go of the pictures once the window has closed.</summary>
    public static void Forget() { lock (papers) papers.Clear(); }
    /// <summary>One of Flipside's own wallpapers, drawn on another thread so the page opens at once.</summary>
    public static void Paper(string id, Rectangle on)
    {
        void Put(BitmapSource b) => on.Fill = new ImageBrush(b) { Stretch = Stretch.UniformToFill }; BitmapSource have; lock (papers) papers.TryGetValue(id, out have); if (have != null) { Put(have); return; }
        BitmapSource Make() { var b = Live.Still(id, (int)W * 2, (int)H * 2); lock (papers) papers[id] = b; return b; }
        if (Now) Put(Make()); else { var d = on.Dispatcher; Task.Run(() => { try { var b = Make(); d.BeginInvoke(() => Put(b)); } catch (Exception e) { Log.Write("what's new picture: " + e.Message); } }); }
    }
    public static SolidColorBrush B(int rgb, double a = 1) { var b = new SolidColorBrush(Color.FromArgb((byte)(a * 255), (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)); b.Freeze(); return b; }
    /// <summary>0 before, 1 after, and a soft move in between.</summary>
    public static double In(double t, double from, double len = .45) { double p = Math.Clamp((t - from) / len, 0, 1); return p < .5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2; }
    public static double Mix(double a, double b, double p) => a + (b - a) * p;
    public T Put<T>(T e, double x, double y) where T : UIElement { SetLeft(e, x); SetTop(e, y); Children.Add(e); return e; }
    public static Border Glass(double w, double h, double r, UIElement child = null) => new() { Width = w, Height = h, CornerRadius = new CornerRadius(r), Background = B(0x14161C, .74), BorderThickness = new Thickness(1), BorderBrush = new LinearGradientBrush(Color.FromArgb(130, 255, 255, 255), Color.FromArgb(36, 255, 255, 255), 90), Child = child };
    public static TextBlock Say(string s, double size, double a = 1, bool bold = false) => new() { Text = s, FontSize = size, Foreground = B(0xFFFFFF, a), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
    public static TextBlock Sym(string s, double size, int rgb = 0xFFFFFF, double a = 1) => new() { Text = s, FontFamily = K.Sym, FontSize = size, Foreground = B(rgb, a), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    public static Path Mouse() => new() { Data = Geometry.Parse("M0,0 L0,20 L4.7,15.7 L7.7,22.7 L11,21.3 L8,14.5 L14.3,14.3 Z"), Fill = Brushes.White, Stroke = B(0, .8), StrokeThickness = 1.1 };
    public static void At(UIElement e, double x, double y) { SetLeft(e, x); SetTop(e, y); }
    /// <summary>A top bar like the real one, with icons on the right.</summary>
    public (Border bar, StackPanel icons) Bar()
    {
        var g = new Grid(); var l = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0) }; var im = new Image { Source = Logo.Picture, Width = 15, Height = 15, Margin = new Thickness(0, 0, 12, 0) }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); l.Children.Add(im); foreach (var s in new[] { "Desktop", "File", "Edit", "View" }) { var t = Say(s, 11.5, .95, s == "Desktop"); t.Margin = new Thickness(0, 0, 14, 1); l.Children.Add(t); }
        var r = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 14, 0) }; g.Children.Add(l); g.Children.Add(r); var b = new Border { Width = W, Height = 25, Background = B(0, .34), Child = g }; Put(b, 0, 0); return (b, r);
    }
}

/// <summary>What's new in each version. After an update people only see the parts that are new to them.</summary>
public static partial class News
{
    public sealed record Item(string Version, string Head, string Text, Func<Stage> Draw, Func<bool> Want = null);
    /// <summary>Add a line here for anything worth showing in a new version. A version without any gets the short "small fixes" page.</summary>
    static readonly Item[] All =
    {
        new("1.3", "Big words on your desktop", "The song you're playing, written big across your wallpaper and behind your windows. Five styles to pick from. Turn it on in Settings, under Lyrics.", Sing),
        new("1.3", "A lock screen that matches", "A big clock over your wallpaper when you've been away. Windows still asks for your password. Turn it on in Settings, under Lock Screen.", Locked, () => Lock.Can),
        new("1.3", "Any picture can be an icon", "Right-click an app in the dock, then Change icon. Use a photo, a PNG or the icon of another app. You can always go back.", NewIcon),
        new("1.3", "Fill your dock in a few clicks", "Right-click Apps in the dock, then Add apps to the dock. Click the ones you want, and click again to take one out.", Picking),
        new("1.3", "A top bar that gets out of the way", "It can hide until your mouse touches the top of the screen. Choose when in Settings, under Menu Bar.", HideBar),
        new("1.2", "A whole new look in one click", "Setups change the wallpaper, colours, icons, dock and widgets together. Find them in Settings, under Setups, and go back any time.", OneClick),
        new("1.2", "Make every part your own", "Eleven icon styles, eight shapes, and separate styles for the dock, top bar, Island, widgets, clock and font. Settings, then Styles.", Parts),
        new("1.2", "See your wallpapers big", "Click the Flipside logo, then Wallpapers. The ones from your Wallpaper Engine are there too, if you have it.", Browse),
        new("1.2", "Says hello to your AirPods", "When AirPods, an iPhone or anything else you've paired connects, the Island shows it, with its battery if it says. Settings, then Island.", Hello),
        new("1.2", "Lyrics, and wallpapers that hear music", "Rest the mouse on the Island for a full player. Lyrics are off until you turn them on. Eight new wallpapers move to your music.", Song),
        new("1.2", "Make your own widgets", "Pick what they show and give each one its own colours. There's also now playing, a focus timer, world clocks and a photo.", Yours),
        new("1.2", "Dotted icons and folders", "Dotted icons light up in full colour under your mouse. Drag one app onto another in the dock to make a folder.", Dots),
        new("1.2", "Speaks your language", "Pick it in Settings, under General. And once a day, a small note points at something you haven't tried yet.", Tongues),
        new("1.2", "For people who make things", "Roblox Studio, Unity, Blender and VS Code get their own menu in the top bar. Right-click one in the dock for your latest projects.", Making),
        new("1.0.1", "Wallpapers that move", "Twelve of them, from flowing silk to a black hole. Find them in Settings, under Wallpaper.", Papers, () => !Config.HadBeta),
        new("1.1", "Meet the Island", "A small pill at the top that comes out for music, volume and timers. For a timer, open search and type \u201Ctimer 10\u201D.", Island),
        new("1.1", "Widgets for your desktop", "A clock, your PC's stats and a calendar. Switch them on in Settings, under Widgets.", Widgets),
        new("1.1", "Hot corners", "Push your mouse into a corner to open search, show the desktop and more. Set them up in Settings, under Desktop & Dock.", Corner),
        new("1.1", "Ask an AI from the top bar", "Pick Claude, ChatGPT, Gemini or one that runs on your own PC. It's optional, and nothing is sent until you ask.", Chat),
        new("1.1.1", "Put the dock where you like", "It can sit at the bottom, on the left or on the right. Pick one in Settings, under Desktop & Dock.", Sides),
        new("1.0.3", "Keep Awake", "Click the cup in the control centre and your PC won't sleep or turn the screen off. Click it again when you're done.", Cup),
    };
    static Version Read(string s) => Version.TryParse(System.Text.RegularExpressions.Regex.Replace((s ?? "").Split(' ')[0], @"^(\d+)\.0(\d)$", "$1.0.$2"), out var v) ? new(v.Major, v.Minor, Math.Max(0, v.Build)) : new(1, 0, 0);
    /// <summary>Everything newer than the version they had. "" means a Flipside from before this was written down.</summary>
    public static Item[] Since(string was)
    {
        var from = Read(was); var l = All.Where(i => Read(i.Version) > from && i.Want?.Invoke() != false).ToArray();
        return l.Length > 0 ? l : new Item[] { new(App.Version, "Small fixes and tidying up", "Nothing new to learn this time. Your settings are just how you left them.", Tidy) };
    }

    // ---------- the pictures ----------

    static Stage Papers()
    {
        var pick = new[] { ("silk", "Silk"), ("blackhole", "Black hole"), ("marble", "Marbled ink"), ("galaxy", "Galaxy") }; const double each = 2.2; var s = new Stage(null) { Long = each * pick.Length };
        var all = pick.Select(p => { var r = new Rectangle { Width = Stage.W * 1.08, Height = Stage.H * 1.08 }; Stage.Paper(p.Item1, r); return s.Put(r, 0, 0); }).ToArray(); var name = Stage.Say("", 13, 1, true); name.HorizontalAlignment = HorizontalAlignment.Center; var chip = s.Put(Stage.Glass(130, 32, 16, name), (Stage.W - 130) / 2, Stage.H - 50);
        s.Step = t =>
        {
            int k = Math.Min((int)(t / each), pick.Length - 1); double q = t - k * each; name.Text = pick[k].Item2; chip.Opacity = Stage.In(q, .1, .4) - Stage.In(q, each - .3, .3);
            for (int i = 0; i < all.Length; i++) { int after = (i + 1) % all.Length; Panel.SetZIndex(all[i], i == k ? 1 : i == (k + 1) % all.Length ? 2 : 0); all[i].Opacity = i == k ? 1 : i == (k + 1) % all.Length ? Stage.In(q, each - .6, .6) : 0; double g = i == k ? q + .6 : i == (k + 1) % all.Length ? q - each + .6 : 0; Stage.At(all[i], -8 - 14 * Math.Max(0, g) / each, -8 - 6 * Math.Max(0, g) / each); }
            Panel.SetZIndex(chip, 5);
        }; return s;
    }

    static Stage Island()
    {
        var s = new Stage("tide") { Long = 9 }; s.Bar(); var pill = new Border { Background = Stage.B(0x08090C, .93), BorderBrush = Stage.B(0xFFFFFF, .22), BorderThickness = new Thickness(1), ClipToBounds = true }; var g = new Grid(); pill.Child = g; s.Put(pill, 0, 0);
        Border Cover(double q, double r) => new() { Width = q, Height = q, CornerRadius = new CornerRadius(r), Background = Stage.B(0xE0607A), Child = Stage.Sym("\uE8D6", q * .5) };
        StackPanel Bars(out Rectangle[] b) { var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) }; b = Enumerable.Range(0, 4).Select(_ => new Rectangle { Width = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = Stage.B(0x6EE7A8), Margin = new Thickness(1.2, 0, 1.2, 0), VerticalAlignment = VerticalAlignment.Center }).ToArray(); foreach (var x in b) p.Children.Add(x); return p; }
        var small = new Grid(); var sc = Cover(20, 6); sc.HorizontalAlignment = HorizontalAlignment.Left; sc.Margin = new Thickness(7, 0, 0, 0); small.Children.Add(sc); var st = Stage.Say("Your music", 13, 1, true); st.Margin = new Thickness(36, 0, 0, 1); small.Children.Add(st); small.Children.Add(Bars(out var wave)); g.Children.Add(small);
        var card = new Grid { Width = 372, Height = 92 }; var cc = Cover(62, 13); cc.HorizontalAlignment = HorizontalAlignment.Left; cc.Margin = new Thickness(15, 0, 0, 0); card.Children.Add(cc); var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(92, 0, 0, 0) }; words.Children.Add(Stage.Say("Your music", 15.5, 1, true)); words.Children.Add(Stage.Say("Whatever's playing", 12.5, .6)); card.Children.Add(words);
        var keys = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 20, 0) }; foreach (var (k, z) in new[] { ("\uEB9E", 17.0), ("\uF8AE", 22.0), ("\uEB9D", 17.0) }) { var b = Stage.Sym(k, z); b.Margin = new Thickness(9, 0, 9, 0); keys.Children.Add(b); } card.Children.Add(keys); g.Children.Add(card);
        var vol = new Grid(); var vs = Stage.Sym("\uE995", 15); vs.HorizontalAlignment = HorizontalAlignment.Left; vs.Margin = new Thickness(14, 0, 0, 0); vol.Children.Add(vs); vol.Children.Add(new Border { Width = 140, Height = 5, CornerRadius = new CornerRadius(2.5), Background = Stage.B(0xFFFFFF, .24), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(40, 0, 0, 0) }); var fill = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(40, 0, 0, 0) }; vol.Children.Add(fill); var pc = Stage.Say("", 12, .75, true); pc.HorizontalAlignment = HorizontalAlignment.Right; pc.Margin = new Thickness(0, 0, 14, 0); vol.Children.Add(pc); g.Children.Add(vol);
        var clock = new Grid(); var cs = Stage.Sym("\uE916", 15, 0xFFB340); cs.HorizontalAlignment = HorizontalAlignment.Left; cs.Margin = new Thickness(14, 0, 0, 0); clock.Children.Add(cs); var ct = Stage.Say("", 13.5, 1, true); ct.HorizontalAlignment = HorizontalAlignment.Right; ct.Margin = new Thickness(0, 0, 15, 1); clock.Children.Add(ct); g.Children.Add(clock); var note = Stage.Say("", 14, .95, true); var tag = s.Put(Stage.Glass(150, 34, 17, note), (Stage.W - 150) / 2, 214); note.HorizontalAlignment = HorizontalAlignment.Center;
        s.Step = t =>
        {
            double here = Stage.In(t, .2) - Stage.In(t, 8.5, .4), open = Stage.In(t, 1.3, .5) - Stage.In(t, 3.5, .45), toVol = Stage.In(t, 4.1, .4), toClock = Stage.In(t, 6.3, .4);
            double w = Stage.Mix(Stage.Mix(Stage.Mix(172, 234, toVol), 108, toClock), 372, open) * Stage.Mix(.4, 1, here), h = Stage.Mix(30, 92, open); pill.Width = w; pill.Height = h; pill.CornerRadius = new CornerRadius(Stage.Mix(15, 24, open)); pill.Opacity = Math.Clamp(here * 2, 0, 1); Stage.At(pill, (Stage.W - w) / 2, Stage.Mix(-20, Stage.Mix(34, 40, open), here));
            small.Opacity = Math.Clamp(1 - open * 2.4, 0, 1) * Math.Clamp(1 - toVol * 2, 0, 1); card.Opacity = Math.Clamp(open * 2 - 1, 0, 1); vol.Opacity = Math.Clamp(toVol * 2 - 1, 0, 1) * Math.Clamp(1 - toClock * 2, 0, 1); clock.Opacity = Math.Clamp(toClock * 2 - 1, 0, 1);
            for (int i = 0; i < 4; i++) wave[i].Height = 5 + 10 * Math.Abs(Math.Sin(t * (3.1 + i * .8) + i * 1.3)); double v = Stage.Mix(.32, .78, Stage.In(t, 4.6, 1.2)); fill.Width = 140 * v; pc.Text = $"{v * 100:0}%"; int left = 600 - (int)Math.Max(0, (t - 6.4) * 1.0); ct.Text = $"{left / 60}:{left % 60:00}";
            note.Text = t < 4.1 ? "Music" : t < 6.3 ? "Volume" : "Timers"; tag.Opacity = here * (1 - (Stage.In(t, 3.9, .2) - Stage.In(t, 4.1, .2))) * (1 - (Stage.In(t, 6.1, .2) - Stage.In(t, 6.3, .2)));
        }; return s;
    }

    static Stage Widgets()
    {
        var s = new Stage("dunes") { Long = 7 }; const double q = 168; var now = DateTime.Now; var cu = L.Culture; double y0 = (Stage.H - q) / 2; const double gap = 14, wide = 300; double x0 = (Stage.W - q * 2 - wide - gap * 2) / 2;
        var face = new Canvas { Width = q, Height = q }; double c = q / 2 - 1, r = q / 2 - 13;
        for (int i = 0; i < 60; i++) { bool big = i % 5 == 0; var l = new Rectangle { Width = big ? 2.4 : 1, Height = big ? 8 : 4, RadiusX = 1, RadiusY = 1, Fill = Stage.B(0xFFFFFF, big ? .9 : .34), RenderTransform = new RotateTransform(i * 6, big ? 1.2 : .5, r - 4) }; Canvas.SetLeft(l, c - (big ? 1.2 : .5)); Canvas.SetTop(l, c - r + 4); face.Children.Add(l); }
        for (int i = 1; i <= 12; i++) { double a = i * Math.PI / 6, z = r - 21; var t = Stage.Say(i.ToString(), 12.5, 1, true); t.Width = 28; t.TextAlignment = TextAlignment.Center; Canvas.SetLeft(t, c + z * Math.Sin(a) - 14); Canvas.SetTop(t, c - z * Math.Cos(a) - 9); face.Children.Add(t); }
        RotateTransform Hand(double len, double w, double deg) { var tr = new RotateTransform(deg, w / 2, len); var h = new Rectangle { Width = w, Height = len + 9, RadiusX = w / 2, RadiusY = w / 2, Fill = Brushes.White, RenderTransform = tr }; Canvas.SetLeft(h, c - w / 2); Canvas.SetTop(h, c - len); face.Children.Add(h); return tr; }
        double md = now.Minute * 6, hd = (now.Hour % 12 + now.Minute / 60.0) * 30; var hh = Hand(r * .5, 5.4, hd); var mh = Hand(r * .76, 3.8, md); var dot = new Ellipse { Width = 10, Height = 10, Fill = Stage.B(0xFF9F0A) }; Canvas.SetLeft(dot, c - 5); Canvas.SetTop(dot, c - 5); face.Children.Add(dot);
        var stats = new StackPanel { Margin = new Thickness(17, 15, 17, 0) }; var bars = new List<(Border b, TextBlock t, double v)>(); foreach (var (n, v, rgb) in new[] { ("Processor", .34, 0x4AA8FF), ("Memory", .52, 0x7ED957), ("Storage", .61, 0xFFB340) }) { var top = new Grid(); top.Children.Add(Stage.Say(n, 12.5, .7)); var pc = Stage.Say("", 13, 1, true); pc.HorizontalAlignment = HorizontalAlignment.Right; top.Children.Add(pc); stats.Children.Add(top); var f = new Border { Height = 7, CornerRadius = new CornerRadius(3.5), Background = Stage.B(rgb), HorizontalAlignment = HorizontalAlignment.Left }; stats.Children.Add(new Border { Height = 7, CornerRadius = new CornerRadius(3.5), Background = Stage.B(0xFFFFFF, .16), Child = f, Margin = new Thickness(0, 5, 0, 14) }); bars.Add((f, pc, v)); }
        var cal = new Canvas(); void Words(string x, double size, double left, double top, Brush b, bool bold = false, double w = 100, TextAlignment al = TextAlignment.Left) { var t = Stage.Say(x, size, 1, bold); t.Foreground = b; t.Width = w; t.TextAlignment = al; Canvas.SetLeft(t, left); Canvas.SetTop(t, top); cal.Children.Add(t); }
        var red = Stage.B(0xFF5A52); Words(now.ToString("dddd", cu).ToUpper(cu), 11, 18, 20, red, true); Words(now.Day.ToString(), 50, 16, 32, Brushes.White); Words(now.ToString("MMMM", cu), 13.5, 18, 104, Brushes.White, true); Words(now.Year.ToString(), 12, 18, 123, Stage.B(0xFFFFFF, .6)); int first = (int)cu.DateTimeFormat.FirstDayOfWeek, lead = ((int)new DateTime(now.Year, now.Month, 1).DayOfWeek - first + 7) % 7, n_ = DateTime.DaysInMonth(now.Year, now.Month), rows = (lead + n_ + 6) / 7; const double cw = 23.4, gx = 122; double ch = 118.0 / rows;
        for (int i = 0; i < 7; i++) Words(cu.DateTimeFormat.AbbreviatedDayNames[(first + i) % 7][..1].ToUpper(cu), 10.5, gx + i * cw, 15, Stage.B(0xFFFFFF, .6), true, cw, TextAlignment.Center);
        for (int d = 1; d <= n_; d++) { int at = lead + d - 1; double cx = gx + at % 7 * cw, cy = 32 + at / 7 * ch; if (d == now.Day) { double z = Math.Min(ch, cw); var o = new Ellipse { Width = z, Height = z, Fill = red }; Canvas.SetLeft(o, cx + (cw - z) / 2); Canvas.SetTop(o, cy + (ch - z) / 2); cal.Children.Add(o); } Words(d.ToString(), 11.5, cx, cy + ch / 2 - 8, Brushes.White, d == now.Day, cw, TextAlignment.Center); }
        var all = new[] { s.Put(Stage.Glass(q, q, 28, face), x0, y0), s.Put(Stage.Glass(q, q, 28, stats), x0 + q + gap, y0), s.Put(Stage.Glass(wide, q, 28, cal), x0 + (q + gap) * 2, y0) };
        s.Step = t =>
        {
            for (int i = 0; i < 3; i++) { double p = Stage.In(t, .15 + i * .22, .6) - Stage.In(t, 6.55, .4); all[i].Opacity = p; Canvas.SetTop(all[i], y0 + 40 * (1 - Stage.In(t, .15 + i * .22, .6))); }
            double spin = 1 - Stage.In(t, .2, 1.5); mh.Angle = md - 360 * spin; hh.Angle = hd - 60 * spin; foreach (var ((b, x, v), i) in bars.Select((b, i) => (b, i))) { double g = v * Stage.In(t, .8 + i * .15, .9) + (i == 0 ? .07 * Math.Sin(t * 2.1) * Stage.In(t, 1.8, .6) : 0); b.Width = Math.Max(7, (q - 36) * g); x.Text = $"{g * 100:0}%"; }
        }; return s;
    }

    static Stage Corner()
    {
        var s = new Stage("graphite") { Long = 6.4 }; s.Bar(); var glow = s.Put(new Ellipse { Width = 380, Height = 380, Fill = new RadialGradientBrush(new GradientStopCollection { new(Color.FromArgb(255, 70, 145, 255), 0), new(Color.FromArgb(130, 47, 124, 246), .45), new(Color.FromArgb(0, 47, 124, 246), 1) }) }, Stage.W - 190, Stage.H - 190);
        var win = s.Put(Stage.Glass(300, 150, 12), 70, 88); win.Background = Stage.B(0xF3F3F5, .96); var lines = new StackPanel { Margin = new Thickness(18, 20, 18, 0) }; foreach (var w in new[] { 120, 236, 214, 250, 170 }) lines.Children.Add(new Border { Width = w, Height = w == 120 ? 11 : 7, CornerRadius = new CornerRadius(3.5), Background = Stage.B(0x1B1B1E, w == 120 ? .55 : .2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) }); win.Child = lines;
        var box = new StackPanel(); var ask = new DockPanel { Height = 46, Margin = new Thickness(16, 0, 16, 0) }; var gl = Stage.Sym("\uE721", 17); gl.Margin = new Thickness(0, 0, 12, 0); ask.Children.Add(gl); var typed = Stage.Say("", 16.5); ask.Children.Add(typed); box.Children.Add(ask); var found = new StackPanel(); foreach (var (g, n, k, on) in new[] { ("\uE8B7", "Photos of the dog", "Folder", true), ("\uE8A5", "Photo list", "Document", false) }) { var d = new DockPanel { Height = 40, Margin = new Thickness(12, 0, 12, 0) }; var i = Stage.Sym(g, 16); i.Margin = new Thickness(0, 0, 12, 0); d.Children.Add(i); d.Children.Add(Stage.Say(n, 13.5, 1, true)); var kind = Stage.Say(k, 12, .6); kind.HorizontalAlignment = HorizontalAlignment.Right; d.Children.Add(kind); found.Children.Add(new Border { Margin = new Thickness(8, 0, 8, 2), CornerRadius = new CornerRadius(9), Background = on ? Stage.B(0x0A6CFF, .9) : Brushes.Transparent, Child = d }); } box.Children.Add(found);
        var panel = s.Put(Stage.Glass(380, 140, 20, box), (Stage.W - 380) / 2, 74); panel.Background = Stage.B(0x1A1C23, .95); var mouse = s.Put(Stage.Mouse(), 0, 0); const string word = "photo";
        s.Step = t =>
        {
            double go = Stage.In(t, .5, 1.1), away = Stage.In(t, 5.3, .8), hit = Stage.In(t, 1.6, .3), open = Stage.In(t, 1.85, .35) - Stage.In(t, 5.2, .3), p = go - away; Stage.At(mouse, Stage.Mix(330, Stage.W - 13, p), Stage.Mix(200, Stage.H - 19, p));
            glow.Opacity = Math.Max(0, .35 * go + .65 * hit - .8 * Stage.In(t, 2.6, .8) - .2 * away); panel.Opacity = Math.Clamp(open, 0, 1); panel.RenderTransformOrigin = new Point(.5, .3); double z = .92 + .08 * open; panel.RenderTransform = new ScaleTransform(z, z);
            int n = (int)Math.Clamp((t - 2.4) / .16, 0, word.Length); typed.Text = n == 0 ? "Search" : word[..n]; typed.Opacity = n == 0 ? .5 : 1; found.Opacity = Stage.In(t, 2.9, .3); panel.Height = Stage.Mix(46, 140, Stage.In(t, 2.8, .35));
        }; return s;
    }

    static Stage Chat()
    {
        var s = new Stage("fern") { Long = 9 }; var (_, icons) = s.Bar(); foreach (var i in new[] { "\uE995", "*", "\uE721", "\uE9E9" }) { FrameworkElement e = i == "*" ? new Path { Data = Geometry.Parse("M7,0 C7.6,4.6 9.4,6.4 14,7 C9.4,7.6 7.6,9.4 7,14 C6.4,9.4 4.6,7.6 0,7 C4.6,6.4 6.4,4.6 7,0 Z"), Fill = Brushes.White, VerticalAlignment = VerticalAlignment.Center } : Stage.Sym(i, 13); e.Margin = new Thickness(8, 0, 8, 0); icons.Children.Add(e); }
        var talk = new Grid { Margin = new Thickness(16, 12, 16, 12) }; var head = new Grid { VerticalAlignment = VerticalAlignment.Top }; head.Children.Add(Stage.Say("Your AI", 13.5, 1, true)); head.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Right, Background = Stage.B(0xFFFFFF, .14), CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 3), Child = Stage.Say("Example, not a real answer", 10.5, .8) }); talk.Children.Add(head);
        var q = new Border { Background = K.Blue, CornerRadius = new CornerRadius(13), Padding = new Thickness(12, 6, 12, 8), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 34, 0, 0), Child = Stage.Say("Got an idea for dinner tonight?", 13) }; talk.Children.Add(q); var a = Stage.Say("", 13.5, .95); a.TextWrapping = TextWrapping.Wrap; a.LineHeight = 20; a.VerticalAlignment = VerticalAlignment.Top; a.Margin = new Thickness(0, 78, 0, 0); talk.Children.Add(a);
        var ask = new Grid(); var at = Stage.Say("", 13); at.Margin = new Thickness(14, 0, 0, 1); ask.Children.Add(at); var send = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 6, 0), Child = Stage.Sym("\uE74A", 11) }; ask.Children.Add(send); talk.Children.Add(new Border { Height = 36, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(13), Background = Stage.B(0xFFFFFF, .12), Child = ask });
        var card = s.Put(Stage.Glass(400, 232, 20, talk), Stage.W - 400 - 28, 40); string say = L.T("Got an idea for dinner tonight?"), reply = L.T("How about garlic butter pasta? It takes about 15 minutes, and you probably have most of it already.");
        s.Step = t =>
        {
            double open = Stage.In(t, .3, .4) - Stage.In(t, 8.5, .35); card.Opacity = Math.Clamp(open, 0, 1); card.RenderTransformOrigin = new Point(.75, 0); double z = .92 + .08 * open; card.RenderTransform = new ScaleTransform(z, z); int n = (int)Math.Clamp((t - 1) / .045, 0, say.Length); bool sent = t > 2.8;
            at.Text = sent || n == 0 ? "Ask your AI" : say[..n]; at.Opacity = sent || n == 0 ? .5 : 1; send.Background = sent || n == 0 ? Stage.B(0xFFFFFF, .16) : K.Blue; double up = Stage.In(t, 2.8, .3); q.Opacity = up; q.RenderTransform = new TranslateTransform(0, 12 * (1 - up));
            a.Text = t < 3.2 ? "" : t < 4 ? new string('\u2022', (int)((t - 3.2) / .15) % 3 + 1) : reply[..(int)Math.Clamp((t - 4) / .025, 0, reply.Length)];
        }; return s;
    }

    static Stage Sides()
    {
        const double each = 2.6, U = 34, G = 10, P = 12, Thick = U + P * 2; var s = new Stage("tide") { Long = each * 3 }; s.Bar(); var cols = new[] { 0x4AA8FF, 0xFFB340, 0x6EE7A8, 0xE0607A, 0xA98BFF, 0xF3F3F5 }; double len = U * cols.Length + G * (cols.Length - 1) + P * 2;
        var dock = s.Put(Stage.Glass(len, Thick, 17), 0, 0); var tiles = cols.Select(c => s.Put(new Border { Width = U, Height = U, CornerRadius = new CornerRadius(10), Background = new LinearGradientBrush(Stage.B(c).Color, Stage.B(c, .72).Color, 90) }, 0, 0)).ToArray();
        var word = Stage.Say("", 14, .95, true); word.HorizontalAlignment = HorizontalAlignment.Center; var chip = s.Put(Stage.Glass(112, 34, 17, word), (Stage.W - 112) / 2, 128);
        s.Step = t =>
        {
            int k = Math.Min((int)(t / each), 2); double q = t - k * each, here = Stage.In(q, .05, .5) - Stage.In(q, each - .45, .4), off = (1 - here) * (Thick + 14); bool up = k > 0; double mid = up ? 25 + (Stage.H - 25 - len) / 2 : (Stage.W - len) / 2;
            double x = k == 0 ? mid : k == 1 ? 8 - off : Stage.W - Thick - 8 + off, y = up ? mid : Stage.H - Thick - 8 + off; dock.Width = up ? Thick : len; dock.Height = up ? len : Thick; Stage.At(dock, x, y);
            for (int i = 0; i < tiles.Length; i++) { double a = P + i * (U + G); Stage.At(tiles[i], x + (up ? P : a), y + (up ? a : P)); }
            word.Text = k == 0 ? "Bottom" : k == 1 ? "Left" : "Right"; chip.Opacity = here;
        }; return s;
    }

    static Stage Cup()
    {
        var s = new Stage("paper") { Long = 7 }; var (_, icons) = s.Bar(); var small = Stage.Sym("\uEC32", 13); foreach (var e in new[] { small, Stage.Sym("\uE995", 13), Stage.Sym("\uE721", 12), Stage.Sym("\uE9E9", 13) }) { e.Margin = new Thickness(8, 0, 8, 0); icons.Children.Add(e); }
        var load = new StackPanel { Margin = new Thickness(20, 18, 20, 0) }; var top = new Grid(); top.Children.Add(Stage.Say("Big download", 14.5, 1, true)); var pc = Stage.Say("", 13, .8, true); pc.HorizontalAlignment = HorizontalAlignment.Right; top.Children.Add(pc); load.Children.Add(top); var fill = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Stage.B(0x4AA8FF), HorizontalAlignment = HorizontalAlignment.Left }; load.Children.Add(new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Stage.B(0xFFFFFF, .18), Margin = new Thickness(0, 12, 0, 11), Child = fill }); var state = Stage.Say("", 12.5, .7); load.Children.Add(state); s.Put(Stage.Glass(290, 104, 18, load), 44, 108);
        const double U = 68, G = 12; double x0 = Stage.W - 44 - U * 3 - G * 2, y0 = 86; Border cup = null; TextBlock cupInk = null; var syms = new[] { "\uE793", "\uF08C", "\uE7C4", "\uE722", "\uEC32", "\uE708" };
        for (int i = 0; i < 6; i++) { var ink = Stage.Sym(syms[i], 21); var b = s.Put(Stage.Glass(U, U, U / 2, ink), x0 + i % 3 * (U + G), y0 + i / 3 * (U + G)); if (i == 4) (cup, cupInk) = (b, ink); } var lit = Stage.B(0xFFFFFF, .97); var plain = cup.Background; var dark = Stage.B(0x101114); double mx = x0 + U + G + U / 2, my = y0 + U + G + U / 2; var mouse = s.Put(Stage.Mouse(), 0, 0);
        s.Step = t =>
        {
            bool on = t > 1.7 && t < 6.6; double go = Stage.In(t, .5, 1), off = Stage.In(t, 2.3, .8), tap = Math.Max(0, 1 - Math.Abs(t - 1.7) / .14), z = 1 - .07 * tap; Stage.At(mouse, Stage.Mix(400, mx, go) + 46 * off, Stage.Mix(262, my, go) + 40 * off); cup.RenderTransformOrigin = new Point(.5, .5); cup.RenderTransform = new ScaleTransform(z, z); cup.Background = on ? lit : plain; cupInk.Foreground = on ? dark : Brushes.White;
            small.Opacity = Stage.In(t, 1.75, .3) - Stage.In(t, 6.5, .2); double v = Math.Clamp(.18 + t * .15, 0, 1); fill.Width = Math.Max(8, 248 * v); pc.Text = $"{v * 100:0}%"; state.Text = v >= 1 ? "Finished" : on ? "Your PC is staying awake" : "Your PC might go to sleep";
        }; return s;
    }

    static Stage Tidy()
    {
        var s = new Stage("silk") { Long = 5 }; var l = s.Put(new Connect { Width = 130, Height = 130 }, (Stage.W - 130) / 2, (Stage.H - 130) / 2); s.Step = t => { l.T = Math.Min(t, Connect.Long); l.Opacity = 1 - Stage.In(t, 4.6, .4); }; return s;
    }

    /// <summary>Films the pages of one version, words and all, as raw pictures of 760 by 460 at 30 a second: Flipside.exe --news film.raw 1.3</summary>
    public static int Reel(string file, string version)
    {
        Stage.Now = true; L.Pick(); using var o = File.Create(file); var px = new byte[760 * 460 * 4]; foreach (var i in All.Where(i => i.Version == version))
        {
            var page = (StackPanel)Welcome.New(i); var s = (Stage)page.Children[0]; page.Margin = new Thickness(34, 30, 34, 0); var host = new Border { Child = page, Width = 760, Height = 460, Background = Stage.B(0x15171C) }; System.Windows.Documents.TextElement.SetFontFamily(host, new FontFamily("Segoe UI Variable Text, Segoe UI")); System.Windows.Documents.TextElement.SetForeground(host, Brushes.White);
            for (int f = 0; f < s.Long * 30; f++) { s.Step(f / 30.0); host.Measure(new Size(760, 460)); host.Arrange(new Rect(0, 0, 760, 460)); host.UpdateLayout(); var b = new RenderTargetBitmap(760, 460, 96, 96, PixelFormats.Pbgra32); b.Render(host); b.CopyPixels(px, 760 * 4, 0); o.Write(px); }
        }
        return 0;
    }

    /// <summary>Draws every picture into files at a few moments, to check them without opening anything: Flipside.exe --news folder</summary>
    public static int Save(string folder)
    {
        Stage.Now = true; int k = 0; foreach (var i in All.Append(Since("99.0")[0]))
        {
            var s = i.Draw(); var host = new Border { Child = s, Width = Stage.W, Height = Stage.H }; System.Windows.Documents.TextElement.SetFontFamily(host, new FontFamily("Segoe UI Variable Text, Segoe UI"));
            for (int f = 0; f < 6; f++)
            {
                s.Step((f + .5) * s.Long / 6); host.Measure(new Size(Stage.W, Stage.H)); host.Arrange(new Rect(0, 0, Stage.W, Stage.H)); host.UpdateLayout(); var b = new RenderTargetBitmap((int)Stage.W, (int)Stage.H, 96, 96, PixelFormats.Pbgra32); b.Render(host); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var o = File.Create(System.IO.Path.Combine(folder, $"{k}-{f}.png")); e.Save(o);
            }
            k++;
        }
        return 0;
    }
}
