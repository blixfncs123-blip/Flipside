using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Flipside;

/// <summary>The settings window. It runs on its own thread so the dock never stutters while it's open.</summary>
public partial class SettingsWindow : Window
{
    static SettingsWindow win; static Dispatcher disp;
    public static void Open(string page)
    {
        Run(() => { if (win == null) Create(page); else { win.Go(page); win.WindowState = WindowState.Normal; win.Activate(); } });
    }
    /// <summary>Runs something on the thread all ordinary windows live on.</summary>
    internal static void Run(Action a)
    {
        if (disp != null) { disp.BeginInvoke(a); return; }
        var t = new Thread(() => { disp = Dispatcher.CurrentDispatcher; disp.UnhandledException += (_, e) => { Log.Write("window: " + e.Exception); e.Handled = true; }; disp.BeginInvoke(a); Dispatcher.Run(); }) { IsBackground = true, Name = "settings" }; t.SetApartmentState(ApartmentState.STA); t.Start();
    }
    /// <summary>Draws one page into a file without opening anything, for testing.</summary>
    internal static void Photo(string p, string file)
    {
        var t = new Thread(() =>
        {
            try
            {
                if (p.StartsWith("mine:")) { makingId = p; p = "Widgets"; } var w = new SettingsWindow(p); var c = (UIElement)w.Content; w.Content = null; var host = new Border { Child = c, Width = 860, Height = 640, Background = Bg, UseLayoutRounding = true }; System.Windows.Documents.TextElement.SetFontFamily(host, w.FontFamily); System.Windows.Documents.TextElement.SetFontSize(host, 13.5); System.Windows.Documents.TextElement.SetForeground(host, Txt);
                void Lay(double h) { host.Height = h; host.Measure(new Size(860, h)); host.Arrange(new Rect(0, 0, 860, h)); host.UpdateLayout(); } void Pump(int ms) { var f = new DispatcherFrame(); w.After(ms, () => f.Continue = false); Dispatcher.PushFrame(f); }
                Lay(640); Pump(3000); Lay(Math.Max(640, w.body.ActualHeight + 90)); Pump(100); Lay(host.Height); var b = new System.Windows.Media.Imaging.RenderTargetBitmap(1720, (int)host.Height * 2, 192, 192, PixelFormats.Pbgra32); b.Render(host); var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b)); using var o = System.IO.File.Create(file); e.Save(o);
            }
            catch (Exception e) { Log.Write("page " + p + ": " + e); } Dispatcher.CurrentDispatcher.InvokeShutdown();
        }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); while (t.IsAlive) { Film.Idle(); Thread.Sleep(5); }
    }
    public static bool IsOpen => win != null;
    public static void Shut() => disp?.BeginInvoke(() => win?.Close());
    static void Create(string page) { try { win = new SettingsWindow(page); win.Closed += (_, _) => { win = null; Lean.Soon(4000); }; win.Show(); win.Activate(); } catch (Exception e) { Log.Write("settings: " + e); } }

    internal static bool ForceDark; static bool Light => !ForceDark && LightNow;
    static bool LightNow => Config.I.Appearance == "Light" || Config.I.Appearance == "Auto" && Theme.WindowsLight;
    static SolidColorBrush C(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }
    static Brush Bg => C(Light ? "#FFFFFF" : "#1E1E20"); static Brush Side => C(Light ? "#E6EBF0" : "#29292C"); static Brush CardB => C(Light ? "#F1F1F3" : "#2A2A2D"); static Brush Txt => C(Light ? "#1B1B1E" : "#F2F2F4"); static Brush Sub => C(Light ? "#77777C" : "#9A9AA0"); static Brush LineB => C(Light ? "#E0E0E4" : "#38383C"); static Brush Field => C(Light ? "#D5DBE1" : "#38383C");
    internal static readonly Brush Blue = C("#0A6CFF");
    static readonly (string n, string g, string c, bool gap)[] Pages = { ("General", "\uE713", "#8E8E93", false), ("Appearance", "\uE793", "#111113", false), ("Styles", "\uE790", "#8B5CF6", false), ("Wallpaper", "\uE91B", "#0A84FF", false), ("Desktop & Dock", "\uE90E", "#111113", false), ("Menu Bar", "\uE700", "#8E8E93", false), ("Setups", "\uE771", "#EC4F93", false), ("Island", "\uE95A", "#FF9F0A", false), ("Widgets", "\uE809", "#34C759", false), ("Control Centre", "\uE9E9", "#8E8E93", false), ("Spotlight", "\uE721", "#8E8E93", false), ("AI", "\uE8BD", "#8B5CF6", false), ("Tips", "\uEA80", "#FF9F0A", false), ("About", "\uE946", "#8E8E93", true) };
    readonly StackPanel side = new() { Margin = new Thickness(12, 0, 12, 12) }; readonly StackPanel body = new() { Margin = new Thickness(26, 4, 26, 26) }; readonly TextBlock title = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }; string page; readonly List<string> hist = new(); int hi = -1; readonly ScrollViewer sv;
    readonly TextBox find = new();

    SettingsWindow(string p)
    {
        Title = "Flipside Settings"; Width = 860; Height = 640; MinWidth = 720; MinHeight = 460; WindowStartupLocation = WindowStartupLocation.CenterScreen; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13.5; UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        WindowStyle = WindowStyle.None; WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 48, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
        SourceInitialized += (_, _) => { int r = 2; N.DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref r, 4); }; sv = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
        find.TextChanged += (_, _) => BuildSide(); Build(); Go(p);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Closing += FadeOut;
    }
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetStyle(IntPtr h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetStyle(IntPtr h, int i, IntPtr v);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    bool fading, faded;
    /// <summary>Fades and shrinks the window a little before it really closes.</summary>
    void FadeOut(object s, System.ComponentModel.CancelEventArgs e)
    {
        if (faded || WindowState == WindowState.Minimized) return; e.Cancel = true; if (fading) return; fading = true; Vanish(this, 150, () => faded = true);
    }
    internal static void Vanish(Window w, double ms, Action before = null)
    {
        w.IsHitTestVisible = false; var h = new WindowInteropHelper(w).Handle; int no = 1; N.DwmSetWindowAttribute(h, 3, ref no, 4); SetStyle(h, -20, (IntPtr)((long)GetStyle(h, -20) | 0x80000)); SetLayeredWindowAttributes(h, 0, 255, 2);
        var z = new ScaleTransform(1, 1); if (w.Content is FrameworkElement f) { f.RenderTransformOrigin = new Point(.5, .5); f.RenderTransform = z; }
        var clock = System.Diagnostics.Stopwatch.StartNew(); EventHandler tick = null;
        tick = (_, _) =>
        {
            double t = Math.Min(1, clock.ElapsedMilliseconds / ms), o = t * t; SetLayeredWindowAttributes(h, 0, (byte)(255 * (1 - o)), 2); z.ScaleX = z.ScaleY = 1 - .04 * o;
            if (t >= 1) { CompositionTarget.Rendering -= tick; before?.Invoke(); w.Dispatcher.BeginInvoke(w.Close); }
        };
        CompositionTarget.Rendering += tick;
    }
    void Build()
    {
        Background = Bg; Foreground = Txt; find.Background = Brushes.Transparent; find.BorderThickness = new Thickness(0); find.Foreground = Txt; find.CaretBrush = Txt; find.VerticalContentAlignment = VerticalAlignment.Center; title.Foreground = Txt;
        Unhook(side); Unhook(sv); Unhook(title); Unhook(find); var g = new Grid { FlowDirection = L.Flow }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(238) }); g.ColumnDefinitions.Add(new ColumnDefinition());
        var lights = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 19, 0, 15) }; lights.Children.Add(Light_("#FF5F57", "\uE8BB", Close)); lights.Children.Add(Light_("#FEBC2E", "\uE738", () => WindowState = WindowState.Minimized)); lights.Children.Add(Light_("#28C840", "\uE740", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized));
        var sb = new DockPanel { Background = Side }; DockPanel.SetDock(lights, System.Windows.Controls.Dock.Top); sb.Children.Add(lights); var fbox = new Grid { Height = 32, Margin = new Thickness(12, 0, 12, 12) }; fbox.Children.Add(new Border { Background = Field, CornerRadius = new CornerRadius(16) }); fbox.Children.Add(new TextBlock { Text = "\uE721", FontFamily = Sym, FontSize = 13, Foreground = Sub, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var hint = new TextBlock { Text = "Search", Foreground = Sub, Margin = new Thickness(34, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false }; find.Margin = new Thickness(31, 0, 10, 0); find.TextChanged += (_, _) => hint.Visibility = find.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; if (find.Text.Length > 0) hint.Visibility = Visibility.Collapsed; fbox.Children.Add(hint); fbox.Children.Add(find); DockPanel.SetDock(fbox, System.Windows.Controls.Dock.Top); sb.Children.Add(fbox); sb.Children.Add(side); g.Children.Add(sb);
        var right = new DockPanel(); Grid.SetColumn(right, 1); var head = new StackPanel { Orientation = Orientation.Horizontal, Height = 52, Margin = new Thickness(18, 4, 0, 0) }; var nav = new Border { CornerRadius = new CornerRadius(16), Height = 32, Background = CardB, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) }; var ns = new StackPanel { Orientation = Orientation.Horizontal }; ns.Children.Add(Nav(L.Rtl ? "\uE76C" : "\uE76B", -1)); ns.Children.Add(new Rectangle { Width = 1, Height = 16, Fill = LineB }); ns.Children.Add(Nav(L.Rtl ? "\uE76B" : "\uE76C", 1)); nav.Child = ns; head.Children.Add(nav); head.Children.Add(title); DockPanel.SetDock(head, System.Windows.Controls.Dock.Top); right.Children.Add(head); right.Children.Add(sv); g.Children.Add(right); Content = g; BuildSide();
    }
    static void Unhook(FrameworkElement e) { if (e.Parent is Panel p) p.Children.Remove(e); }
    internal static readonly FontFamily Sym = new(Win.Icons);
    Button Nav(string s, int d) { var b = Flat(new TextBlock { Text = s, FontFamily = Sym, FontSize = 12, Foreground = Sub, HorizontalAlignment = HorizontalAlignment.Center }, () => { if (hi + d >= 0 && hi + d < hist.Count) { hi += d; Show_(hist[hi]); } }); b.Width = 36; b.ToolTip = d < 0 ? "Back" : "Forward"; return b; }
    internal static Button Flat(object content, Action a)
    {
        var f = new FrameworkElementFactory(typeof(Border)); f.SetValue(Border.BackgroundProperty, Brushes.Transparent); var cp = new FrameworkElementFactory(typeof(ContentPresenter)); cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center); f.AppendChild(cp);
        var b = new Button { Content = content, Template = new ControlTemplate(typeof(Button)) { VisualTree = f }, Cursor = Cursors.Hand, FocusVisualStyle = null }; WindowChrome.SetIsHitTestVisibleInChrome(b, true); b.Click += (_, _) => a(); return b;
    }
    static Button Light_(string col, string sym, Action a)
    {
        var g = new Grid { Width = 13, Height = 13 }; g.Children.Add(new Ellipse { Fill = C(col) }); var t = new TextBlock { Text = sym, FontFamily = Sym, FontSize = 7, Foreground = C("#99000000"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden }; g.Children.Add(t);
        var b = Flat(g, a); b.Margin = new Thickness(0, 0, 8, 0); b.MouseEnter += (_, _) => t.Visibility = Visibility.Visible; b.MouseLeave += (_, _) => t.Visibility = Visibility.Hidden; return b;
    }
    /// <summary>Only for the test script: a picture of this window alone.</summary>
    public static void Shot(string file) => Run(() => { if (win?.Content is not FrameworkElement e) return; var b = new RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(e); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(file); p.Save(f); });
    void BuildSide()
    {
        side.Children.Clear();
        foreach (var p in Pages)
        {
            if (find.Text.Length > 0 && !p.n.Contains(find.Text, StringComparison.OrdinalIgnoreCase) && !L.T(p.n).Contains(find.Text, StringComparison.CurrentCultureIgnoreCase) && !Words(p.n).Contains(find.Text, StringComparison.OrdinalIgnoreCase)) continue; bool on = p.n == page; var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
            var ic = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Background = C(p.c), Child = new TextBlock { Text = p.g, FontFamily = Sym, FontSize = 12, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }; row.Children.Add(ic);
            row.Children.Add(new Viewbox { MaxWidth = 168, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(9, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = p.n, Foreground = on ? Brushes.White : Txt, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal } }); var name = p.n; // a long name is made smaller instead of cut off
            var bd = new Border { Background = on ? Blue : Brushes.Transparent, CornerRadius = new CornerRadius(8), Height = 34, Child = row, Margin = new Thickness(0, p.gap ? 14 : 1, 0, 0) }; var b = Flat(bd, () => Go(name)); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; side.Children.Add(b);
        }
    }
    static string Words(string p) => p switch { "Tips" => "hints help things to try features new learn", "General" => "language languages sprache idioma langue lingua język login startup taskbar screenshots recording", "Wallpaper" => "live moving motion still animated background video steam engine picture space black hole galaxy eclipse paper ink print handmade", "Appearance" => "light dark auto glass opacity frosted clear", "Styles" => "icons icon style shape colour color dotted dots tinted outline neon pastel bold mono black white pixel hexagon circle square flower dock bar island widgets menus clock face font letters corners round mark open apps random surprise customise customize theme stretch full width", "Desktop & Dock" => "size position left right bottom side edge magnification hot corners mouse hide previews dots running window buttons close minimise maximise traffic folder folders group spacing compact normal spacious icons gap file explorer downloads recycle bin dividers sections shortcuts right apps button launcher finder windows logo colour color", "Menu Bar" => "clock seconds tray icons hide always covered auto file edit view go window menus text icon flipside windows macos apple custom logo black white colour color adapts", "Island" => "music volume timer countdown pill notch lyrics words song visualizer bars bluetooth device connected connect airpods iphone ipad apple headphones battery", "Setups" => "one click theme look preset layout save", "Widgets" => "clock stats calendar photo world focus music lyrics make own maker colour desktop", "Control Centre" => "bluetooth sound display tiles preview drag drop reorder rearrange remove add controls library battery lock clipboard timer emoji minutes adjustments", "AI" => "chat claude chatgpt gemini muse meta ollama key model ask assistant", "Spotlight" => "search shortcut windows key start files clipboard web", _ => "version update new check" };
    void Go(string p) { if (!Pages.Any(x => x.n == p)) p = "Appearance"; if (hi < 0 || hist[hi] != p) { hist.RemoveRange(hi + 1, hist.Count - hi - 1); hist.Add(p); hi++; } Show_(p); }
    void Show_(string p)
    {
        if (page != null && page != p) { body.Opacity = 0; Dispatcher.BeginInvoke(() => { body.Opacity = 1; var ease = new System.Windows.Media.Animation.CubicEase(); body.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop }); var up = new TranslateTransform(); body.RenderTransform = up; up.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease }); }, DispatcherPriority.Loaded); } // once the new page is ready, or a big one would miss half of it
        page = p; title.Text = p; body.Children.Clear(); BuildSide(); sv.ScrollToTop(); var c = Config.I;
        switch (p)
        {
            case "General":
                var same = "Same as Windows"; Section(null, Row("Language", "Flipside's own words. Apps and Windows keep theirs.", Choice(L.All.Select(l => l.name).Prepend(same).ToArray(), c.Language == "" ? same : L.All.FirstOrDefault(l => l.id == c.Language).name ?? same, v => { c.LanguageAsked = true; c.Language = v == same ? "" : L.All.First(l => l.name == v).id; L.Pick(); Config.Changed(); Dispatcher.BeginInvoke(() => { Build(); Show_("General"); }, DispatcherPriority.Background); })));
                Section(null, Row("Open Flipside when you sign in", "Starts with Windows.", Toggle(App.AtLogin, v => App.AtLogin = v)), Row("Hide the Windows taskbar", "It comes straight back when you quit Flipside.", Toggle(c.HideTaskbar, v => { c.HideTaskbar = v; Config.Changed(); })), Row("Show Flipside on every screen", "The dock and the bar at the top appear on all your monitors.", Toggle(c.AllScreens, v => { c.AllScreens = v; Config.Changed(); Show_("General"); })));
                if (!c.AllScreens) Section(null, Row("Hide the Windows taskbar on my other screens too", null, Toggle(c.HideAllTaskbars, v => { c.HideAllTaskbars = v; Config.Changed(); })));
                Section("Screenshots", Row("Show Flipside in screenshots and recordings", "The glass holds a still picture of what's behind it while this is on, and refreshes when you switch windows.", Toggle(c.ShowInScreenshots, v => { c.ShowInScreenshots = v; Config.Changed(); }))); Section(null, Row("Quit Flipside", "Puts your normal taskbar back.", Push("Quit", () => { App.Quit(); Close(); }))); break;
            case "Appearance":
                var look = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var m in new[] { "Light", "Dark", "Auto" }) look.Children.Add(Pick(Mini(m), m, c.Appearance == m, () => { c.Appearance = m; if (m != "Auto") Theme.SetWindows(m == "Light"); Config.Changed(); Build(); Show_("Appearance"); }));
                var prev = GlassPreview(out var upd); Section(null, Row("Appearance", null, look, true), Row("Glass", "Clear to frosted.", Stack(prev, SliderRow("\uE91B", "\uF5ED", 0, 1, c.GlassTint, v => { c.GlassTint = (float)v; upd(); Soft(); })), true), Row("Glass opacity", null, Percent(c.GlassOpacity, v => { c.GlassOpacity = (float)v; upd(); Soft(); })));
                Section("Everything else", Row("Icons, dock, top bar, Island, widgets, clock and font", "Each one has its own styles, shapes and colours.", Push("Styles", () => Go("Styles")))); break;
            case "Styles": Styles_(); break;
            case "Wallpaper": Wallpapers(); break;
            case "Desktop & Dock":
                void Again() { var y = sv.VerticalOffset; Show_("Desktop & Dock"); sv.ScrollToVerticalOffset(y); }
                UIElement LauncherColours()
                {
                    var sw = new WrapPanel { Width = 332, HorizontalAlignment = HorizontalAlignment.Right }; int[] cols = { 0x2F7CF6, 0x12A5E8, 0x7C5CFF, 0xE85D9A, 0xFF6B5E, 0xF5A524, 0x22B573, 0x8E8E93, 0x1C1C1E };
                    foreach (var k in cols) { int kk = k; sw.Children.Add(Swatch(k, c.LauncherColour == k, () => { c.LauncherColour = kk; Config.Changed(); Again(); })); }
                    var own = (FrameworkElement)Hex("Hex", c.LauncherColour, v => { c.LauncherColour = v; Config.Changed(); }); own.HorizontalAlignment = HorizontalAlignment.Right; own.Margin = new Thickness(0, 6, 6, 0); return Stack(sw, own);
                }
                string launcherName = c.LauncherIcon switch { "Windows" => "Windows logo", "Finder" => "macOS Finder", _ => "Default apps icon" };
                Section("Dock", Row("Show the dock", null, Toggle(c.DockOn, v => { c.DockOn = v; Config.Changed(); })), Row("Size", null, SliderRow(null, null, 34, 72, c.DockSize, v => { c.DockSize = (float)v; Soft(); })), Row("Spacing between icons", "How far apart the icons sit when the dock is at rest.", Choice(new[] { "Compact", "Normal", "Spacious" }, c.DockSpacing is "Compact" or "Spacious" ? c.DockSpacing : "Normal", v => { c.DockSpacing = v; Config.Changed(); })), Row("Where it sits", null, Choice(new[] { "Bottom", "Left", "Right" }, c.DockSide is "Left" or "Right" ? c.DockSide : "Bottom", v => { c.DockSide = v; Config.Changed(); })), Row("Magnification", null, SliderRow(null, null, 0, .9, c.Magnify, v => { c.Magnify = (float)v; Soft(); })), Row("Hide the dock", null, Choice(new[] { "Never", "When a window covers it", "Always" }, c.DockHide switch { "Never" => "Never", "Always" => "Always", _ => "When a window covers it" }, v => { c.DockHide = v.StartsWith("When") ? "Covered" : v; Config.Changed(); })));
                Section("Sections and shortcuts", Row("Right-hand shortcuts", "What sits at the right end of the dock, where the Recycle Bin usually is.", Choice(new[] { "Recycle Bin", "Downloads", "Downloads & Recycle Bin", "None" }, c.DockRight == "Recycle & Downloads" ? "Downloads & Recycle Bin" : c.DockRight is "Downloads" or "Downloads & Recycle Bin" or "None" ? c.DockRight : "Recycle Bin", v => { c.DockRight = v; Config.Changed(); })), Row("Show File Explorer", "The button at the left end of the dock. Open File Explorer windows still count as File Explorer.", Toggle(c.ShowFiles, v => { c.ShowFiles = v; Config.Changed(); })), Row("Dividers between sections", "Lines between pinned apps, apps that are only open, and the Downloads and Recycle Bin shortcuts.", Toggle(c.DockDividers, v => { c.DockDividers = v; Config.Changed(); })));
                Section("Apps button", Row("Icon", "The button at the left end of the dock that opens your list of apps.", Choice(new[] { "Default apps icon", "Windows logo", "macOS Finder" }, launcherName, v => { c.LauncherIcon = v == "Windows logo" ? "Windows" : v == "macOS Finder" ? "Finder" : "Default"; Config.Changed(); Again(); })), Row("Colour", "Used by the apps button.", LauncherColours(), true));
                Section("Window buttons", Row("Coloured window buttons", "Red closes, yellow minimises, green maximises. Apps that hide their buttons from other programs keep their own.", Toggle(c.WindowButtons, v => { c.WindowButtons = v; Config.Changed(); })), Row("Open and close animations", "Windows grow out of the dock and pour back into it. On your main screen.", Toggle(c.WindowAnimations, v => { c.WindowAnimations = v; Config.Changed(); }))); Section("Hot corners", Corners.Names.Select((n, i) => Row(n, null, Choice(Corners.Choices, Corners.Of(i), v => Corners.Set(i, v)))).Append(Row("Never used them?", "Try one out, it takes ten seconds.", Push("Show me", () => { Close(); CornerTour.Open(); }))).ToArray()); Note("Push the mouse into a corner of the screen and hold it there for a moment. They rest while a game or video fills the screen."); Section("Apps", Row("Show window previews", "Rest the mouse on an app that's open.", Toggle(c.Previews, v => { c.Previews = v; Config.Changed(); })), Row("Mark the apps that are open", "Dots, lines, a glow or a frame. Pick which under Styles.", Toggle(c.RunningDots, v => { c.RunningDots = v; Config.Changed(); })), Row("Show open apps that aren't kept in the dock", null, Toggle(c.ShowRunning, v => { c.ShowRunning = v; Config.Changed(); }))); Note("Drag icons to reorder them. Hold one on top of another to make a folder. Drag one well away from the dock to remove it, or right-click it to keep it."); break;
            case "Menu Bar":
                void Again_() { var y = sv.VerticalOffset; Show_("Menu Bar"); sv.ScrollToVerticalOffset(y); }
                void PickIcon()
                {
                    var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose a menu icon", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.ico;*.bmp;*.webp" }; if (d.ShowDialog(this) != true) { Again_(); return; } c.MenuIcon = "Custom"; c.MenuIconPath = d.FileName; Config.Changed(); Again_();
                }
                Section(null, Row("Show the menu bar", null, Toggle(c.MenuBar, v => { c.MenuBar = v; Config.Changed(); })), Row("Hide the menu bar", "When covered it steps aside, then returns when the top of the screen is free. Always hides it until the mouse reaches the top edge.", Choice(new[] { "Never", "When a window covers it", "Always" }, c.MenuBarHide switch { "Always" => "Always", "Covered" => "When a window covers it", _ => "Never" }, v => { c.MenuBarHide = v.StartsWith("When") ? "Covered" : v; Config.Changed(); })), Row("24-hour clock", null, Toggle(c.Clock24, v => { c.Clock24 = v; Config.Changed(); })), Row("Show seconds", null, Toggle(c.Seconds, v => { c.Seconds = v; Config.Changed(); })), Row("Other apps' tray icons", "Click the « in the bar to show or hide them. Turning this off takes effect next time Flipside starts.", Toggle(c.TrayIcons, v => { c.TrayIcons = v; Config.Changed(); })));
                Section("Classic menus", Row("Show File, Edit, View, Go and Window", "Show the classic text menus after the app name. Flipside, app and tool menus stay either way.", Toggle(c.MenuClassicMenus, v => { c.MenuClassicMenus = v; Config.Changed(); })));
                var iconRows = new List<UIElement> { Row("Icon", "The mark at the far left of the bar.", Choice(new[] { "Flipside", "Windows", "macOS", "Custom" }, c.MenuIcon is "Windows" or "macOS" or "Custom" ? c.MenuIcon : "Flipside", v => { if (v == "Custom" && !File.Exists(c.MenuIconPath)) { PickIcon(); return; } c.MenuIcon = v; Config.Changed(); Again_(); })), Row("Appearance", "Colour keeps the icon's own colours. Black & white picks whichever reads best behind the bar.", Choice(new[] { "Colour", "Black & white (adapts)" }, c.MenuIconColour ? "Colour" : "Black & white (adapts)", v => { c.MenuIconColour = v == "Colour"; Config.Changed(); })) };
                if (c.MenuIcon == "Custom") { bool has = File.Exists(c.MenuIconPath); iconRows.Add(Row("Picture", has ? Path.GetFileName(c.MenuIconPath) : "PNG, JPG, ICO or BMP", Push(has ? "Change…" : "Choose…", PickIcon))); }
                Section("Menu icon", iconRows.ToArray()); break;
            case "Setups": Setups_(); break;
            case "Widgets": Widgets_(); break;
            case "Island":
                Section("The Island", Row("Show the Island", "A small pill at the top of your main screen. It comes out for music and volume. Rest the mouse on it to open it.", Toggle(c.Island, v => { c.Island = v; Config.Changed(); })), Row("Lyrics", "Shows the words in time with the song. For that it sends the song's name, artist and length to lrclib.net, a free lyrics library. Off by default.", Toggle(c.Lyrics, v => Ui.Post(() => Lyrics.Switch(v)))), Row("When a device connects", "AirPods, an iPhone or iPad, or anything else that's paired with this PC. Shows its name, and its battery if it says.", Choice(new[] { "Any device", "Apple only", "Off" }, c.Gadgets, v => { c.Gadgets = v; Config.Changed(); })), Row("Timer", "Or open search and type \u201Ctimer 10\u201D.", Choice(new[] { "Start a timer", "1 minute", "5 minutes", "10 minutes", "25 minutes", "1 hour" }, "Start a timer", v => { if (Countdown.Read("timer " + v) is { } t) Ui.Post(() => Countdown.Start(t)); })));
                Section("Music", Row("Music wallpapers", "Eight that move to whatever your PC is playing.", Push("Browse", () => { Close(); Ui.Post(() => App.Picker.Open("Music")); })), Row("Bars and wallpapers in", "The colour of everything that moves to music.", Choice(Tones.Select(q => q.n).ToArray(), Tones.FirstOrDefault(q => q.c == c.MusicColour).n ?? Tones[0].n, v => { c.MusicColour = Tones.First(q => q.n == v).c; Config.Changed(); }))); Note("They listen to the sound your PC is playing, never to your microphone. Nothing is recorded, saved or sent."); break;
            case "Control Centre":
                ControlCenter_(); break;
            case "Spotlight":
                Section(null, Row("Shortcut", App.KeyOk ? "Opens search from anywhere." : "Another program is using this shortcut. Try a different one.", Choice(new[] { "Alt+Space", "Ctrl+Space", "Ctrl+Shift+Space", "Win+Shift+Space", "Off" }, c.SearchKey, v => { c.SearchKey = v; Config.Changed(); })), Row("Windows key opens search", "Tap it on its own. Shortcuts like Win+E still work.", Toggle(c.WinKeySearch, v => { c.WinKeySearch = v; Config.Changed(); })), Row("Search files", "Uses Windows' own index of your user folder.", Toggle(c.SearchFiles, v => { c.SearchFiles = v; Config.Changed(); })), Row("Search clipboard history", "Only if clipboard history is on in Windows (Win+V).", Toggle(c.SearchClipboard, v => { c.SearchClipboard = v; Config.Changed(); })));
                Section("Web", Row("Search with", null, Choice(new[] { "Google", "DuckDuckGo", "Bing", "YouTube" }, c.WebSearch.Contains("duck") ? "DuckDuckGo" : c.WebSearch.Contains("bing") ? "Bing" : c.WebSearch.Contains("youtube") ? "YouTube" : "Google", v => { c.WebSearch = v switch { "DuckDuckGo" => "https://duckduckgo.com/?q=", "Bing" => "https://www.bing.com/search?q=", "YouTube" => "https://www.youtube.com/results?search_query=", _ => "https://www.google.com/search?q=" }; Config.Changed(); }))); break;
            case "AI": AiPage(); break;
            case "Tips": TipsPage(); break;
            default:
                var face = new Image { Source = Logo.Picture, Width = 84, Height = 84, Margin = new Thickness(0, 6, 0, 16), HorizontalAlignment = HorizontalAlignment.Center }; RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality); body.Children.Add(face);
                Section(null, Row("Flipside", "A glass dock, menu bar, control centre and search for Windows 10 and 11.", new TextBlock { Text = "Version " + App.Version, Foreground = Sub }), Row("Welcome screen", "Set everything up again, and see how it all works.", Push("Open", () => { Close(); Welcome.Open(); })), Row("What's new", "The newest things in Flipside, in moving pictures.", Push("Show", () => { Close(); Welcome.Open(true); })), Row("Discord", "Get help, hear about new versions and show off your desktop.", Push("Join", () => N.Open("https://discord.gg/2x5TB3NrA6"))), Row("Its files", "Your settings and a log. They stay on this PC.", Push("Show", () => N.Open("explorer.exe", $"\"{Config.Dir}\""))));
                Counting(); Complaints();
                var words = new TextBlock { Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, -8, 14, 12) }; var press = new Border(); string shown = "-"; UIElement updates = null;
                void Fresh() { if (page != "About" || !body.Children.Contains(updates)) return; if (words.Text != Update.Words) words.Text = Update.Words; if (shown != Update.Button) { shown = Update.Button; press.Child = shown == null ? null : Push(shown, Update.Press); } After(200, Fresh); }
                Section("Updates", Stack(Row("Newer versions", null, press), words), Row("Look for new versions", "Asks GitHub once a day which version is newest. Nothing is installed until you press Update.", Toggle(c.LookForUpdates, v => { c.LookForUpdates = v; Config.Save(); }))); updates = body.Children[^1]; Fresh(); break;
        }
    }
    DispatcherTimer soft; void Soft() { Ui.Post(App.RedrawAll); if (soft == null) { soft = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) }; soft.Tick += (_, _) => { soft.Stop(); Config.Save(); }; } soft.Stop(); soft.Start(); }

    // ---------- tips ----------

    void TipsPage()
    {
        var c = Config.I; int n = Tips.Count, all = Tips.All.Length; var bar = new Grid { Width = 190, Height = 6 }; bar.Children.Add(new Border { Background = C(Light ? "#CFCFD4" : "#4A4A4E"), CornerRadius = new CornerRadius(3) }); bar.Children.Add(new Border { Background = Blue, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(n > 0 ? 6 : 0, 190.0 * n / all) });
        Section(null, Row($"You've tried {n} of {all}", "Everything Flipside can do that's easy to miss.", bar), Row("Point things out", "A small note about something you haven't used yet. One a day at most.", Toggle(c.Tips, v => { c.Tips = v; Config.Save(); if (!v) Ui.Post(() => App.Hint?.Done()); })));
        UIElement Go_(Tip t) => t.Do == null ? new TextBlock() : Push(t.Do, () => { if (t.Page == null) Close(); Ui.Post(t.Go); });
        var left = Tips.All.Where(t => !t.Tried).ToArray(); if (left.Length > 0) Section("Not tried yet", left.Select(t => Row(t.Head, t.Say, Go_(t))).ToArray());
        var done = Tips.All.Where(t => t.Tried).ToArray(); if (done.Length > 0) Section("You've used these", done.Select(t => Row(t.Head, t.Say, new TextBlock { Text = "\uE73E", FontFamily = Sym, FontSize = 13, Foreground = Blue })).ToArray());
    }

    // ---------- AI ----------

    void AiPage()
    {
        var c = Config.I; var now = Ai.Now; const string none = "Not chosen yet"; void Again() { if (page == "AI") Show_("AI"); }
        Section(null, Row("Show the AI button", "In the bar at the top of the screen.", Toggle(c.AiButton, v => { c.AiButton = v; Config.Changed(); })), Row("Your AI", now?.Sub ?? "Pick who answers your questions.", Choice(Ai.All.Select(k => k.Name).ToArray(), now?.Name ?? none, v => { var id = Ai.All.First(k => k.Name == v).Id; Ui.Post(() => App.Chat.Choose(id)); Dispatcher.BeginInvoke(Again, DispatcherPriority.Background); After(150, Again); })));
        if (now is { Models.Length: > 0 }) Section(null, Row("Model", "Bigger models answer better and use up more.", Choice(now.Models.Select(m => m.name).ToArray(), now.Models.First(m => m.id == Ai.Model(now)).name, v => { c.AiModels[now.Id] = now.Models.First(m => m.name == v).id; Config.Save(); Ui.Post(App.RedrawAll); })));
        if (now?.Id == "ollama")
        {
            var state = new TextBlock { Text = "Checking…", Foreground = Sub }; Section(null, Row("Ollama", "A separate free app. Pick its model by clicking the name in the chat.", state), Row("Don't have it?", null, Push("Get Ollama", () => N.Open(now.Link))));
            Task.Run(async () => { var l = await Ai.OllamaModels(); await Dispatcher.BeginInvoke(() => state.Text = l == null ? "Not running" : l.Length == 0 ? "Running, no models yet" : l.Length == 1 ? "Ready, 1 model" : $"Ready, {l.Length} models"); });
        }
        foreach (var k in Ai.All.Where(x => x.Key)) KeyRow(k, Again);
        Note("Keys are locked with Windows' own encryption, so only your Windows account on this PC can open them. A key is only ever sent to the company it belongs to.");
        Note("Flipside sends nothing until you ask something, and then only to the AI you picked. It doesn't save your chats, but that company may keep what you send. A Claude or ChatGPT subscription doesn't include a key, so use the Claude app or ChatGPT website choice for those.");
    }
    void KeyRow(AiKind k, Action again)
    {
        if (Keys.Has(k.Id)) { Section(k.Name + " key", Row("Saved", "Flipside never shows it again.", Push("Remove", () => { Keys.Set(k.Id, null); Ui.Post(App.RedrawAll); again(); }))); return; }
        var box = new PasswordBox { Width = 210, Height = 26, Background = Brushes.Transparent, Foreground = Txt, CaretBrush = Txt, BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 0, 6, 0), MaxLength = 500 }; System.Windows.Automation.AutomationProperties.SetName(box, k.Name + " key");
        var bad = new TextBlock { Text = "That doesn't look like a key. Copy it again and paste the whole thing.", Foreground = C("#E5484D"), FontSize = 12, Margin = new Thickness(14, 0, 14, 10), Visibility = Visibility.Collapsed };
        void Save_() { var s = box.Password.Trim(); if (s.Length < 16 || s.Any(ch => ch <= ' ' || ch > '~')) { bad.Visibility = Visibility.Visible; return; } try { Keys.Set(k.Id, s); } catch (Exception e) { Log.Write("saving a key: " + e.GetType().Name); bad.Text = "Windows couldn't save that key."; bad.Visibility = Visibility.Visible; return; } box.Clear(); Ui.Post(App.RedrawAll); again(); }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Save_(); e.Handled = true; } }; var line = new StackPanel { Orientation = Orientation.Horizontal }; line.Children.Add(new Border { Background = Field, CornerRadius = new CornerRadius(7), Child = box, Margin = new Thickness(0, 0, 8, 0) }); line.Children.Add(Push("Save", Save_));
        Section(k.Name + " key", Stack(Row("Paste your key", null, line), bad), Row(k.Id == "gemini" ? "Google gives you a key for free" : "Make a key", k.Id == "gemini" ? "Free use has a daily limit." : "Making one is free. You pay for each question, usually a tiny amount.", Push(k.LinkText, () => N.Open(k.Link))));
    }
    void After(int ms, Action a) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); a(); }; t.Start(); }

    // ---------- wallpapers ----------

    static readonly Dictionary<string, BitmapSource> pics = new();
    const int TW = 172, TH = 97;
    void Wallpapers()
    {
        var c = Config.I; var mine = new WrapPanel { Margin = new Thickness(9, 10, 0, 2) }; var space = new WrapPanel { Margin = new Thickness(9, 10, 0, 2) }; var music = new WrapPanel { Margin = new Thickness(9, 10, 0, 2) }; var made = new WrapPanel { Margin = new Thickness(9, 10, 0, 2) }; Tips.Did("wallpapers");
        Section(null, Row("See them big", Live.HasSteam ? "Browse everything on the whole screen, your Wallpaper Engine ones too." : "Browse everything on the whole screen.", Push("Open", () => { Close(); Ui.Post(() => App.Picker.Open()); })), Row("How a new one arrives", "Between Flipside's own wallpapers.", Choice(new[] { "Circle", "Wipe", "Slide", "Fade", "None" }, c.Transition, v => { c.Transition = v; Config.Save(); })), Row("Motion", "Turn it off to keep the picture still. That also saves power.", Toggle(c.WallpaperMotion, v => { c.WallpaperMotion = v; Config.Save(); Live.Apply(); })), Row("Rest when you're away", "After five minutes without the mouse or keyboard, moving things stop until you're back. Not while music or a video is playing.", Toggle(c.RestWhenAway, v => { c.RestWhenAway = v; Config.Save(); })));
        void Pick_(string w) { Live.Choose(w); var y = sv.VerticalOffset; Show_("Wallpaper"); sv.ScrollToVerticalOffset(y); Look(); }
        mine.Children.Add(Card("None", c.Wallpaper == "", () => Pick_(""), null, new TextBlock { Text = "\uE711", FontFamily = Sym, FontSize = 20, Foreground = Sub, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }));
        foreach (var o in Live.Own) { var w = "own:" + o.id; (Live.Music.Contains(o.id) ? music : Live.Space.Contains(o.id) ? space : Live.Handmade.Contains(o.id) ? made : mine).Children.Add(Card(o.name, c.Wallpaper == w, () => Pick_(w), (w, () => Live.Still(o.id, TW * 2, TH * 2)))); }
        Section("Flowing colours", mine); Section("Handmade", made); Section("Space", space); Section("Moves to your music", music);
        Section(null, Row("Colour of the music ones", "It can follow the cover of the song that's playing.", Choice(Tones.Select(t => t.n).ToArray(), Tones.FirstOrDefault(t => t.c == c.MusicColour).n ?? Tones[0].n, v => { c.MusicColour = Tones.First(t => t.n == v).c; Config.Save(); }))); Note("These listen to the sound your PC is playing, never to your microphone. Nothing is recorded, saved or sent.");
        var vids = new WrapPanel { Margin = new Thickness(9, 10, 0, 2) };
        foreach (var v in c.Videos.ToArray()) { var w = "video:" + v; vids.Children.Add(Card(Path.GetFileNameWithoutExtension(v), c.Wallpaper == w, () => Pick_(w), (w, () => Thumb(v)), null, () => { c.Videos.Remove(v); if (c.Wallpaper == w) Live.Choose(""); Config.Save(); Show_("Wallpaper"); })); }
        vids.Children.Add(Card("Add a video", false, () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose a video", Filter = "Videos|*.mp4;*.m4v;*.mov;*.wmv;*.webm;*.mkv;*.avi" }; if (d.ShowDialog(this) != true) return; if (!c.Videos.Contains(d.FileName)) c.Videos.Add(d.FileName); Pick_("video:" + d.FileName);
        }, null, new TextBlock { Text = "\uE710", FontFamily = Sym, FontSize = 20, Foreground = Sub, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }));
        Section("Your videos", vids); if (Live.Problem != null) Note(Live.Problem);
        Note("Wallpapers play without sound and pause when a window or game covers the screen.");
        if (Live.HasSteam) { Section("From your Wallpaper Engine", Row("Your Steam wallpapers", "Shown big, with their names. Wallpaper Engine plays them, so the Motion switch doesn't change them. Anything marked as adult is left out.", Push("Browse", () => { Close(); Ui.Post(() => App.Picker.Open("Wallpaper Engine")); }))); }
    }
    static readonly (string n, int c)[] Tones = { ("From the cover", -1), ("White", 0xE8E6E1), ("Blue", 0x6FB4FF), ("Green", 0x86E0A6), ("Amber", 0xFFC46B), ("Coral", 0xFF7D6B), ("Pink", 0xFF8FC1), ("Violet", 0xB59CFF) };
    /// <summary>A video that can't be played is only known about a moment later.</summary>
    async void Look() { for (int i = 0; i < 12; i++) { await Task.Delay(250); if (Live.Problem != null) { if (page == "Wallpaper") Show_("Wallpaper"); return; } } }
    static BitmapSource Photo(string f) { var b = new BitmapImage(); b.BeginInit(); b.UriSource = new Uri(f); b.DecodePixelWidth = TW * 2; b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze(); return b; }
    static BitmapSource Thumb(string f)
    {
        var id = typeof(IShellItemImageFactory).GUID; N.SHCreateItemFromParsingName(f, 0, ref id, out var x); if (x.GetImage(new SIZE { W = TW * 2, H = TH * 2 }, 0, out var hb) != 0) return null;
        try { var b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(hb, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; } finally { N.DeleteObject(hb); }
    }
    static UIElement Card(string name, bool on, Action pick, (string key, Func<BitmapSource> get)? pic, UIElement inside = null, Action remove = null)
    {
        var face = new Border { Width = TW, Height = TH, CornerRadius = new CornerRadius(8), Background = C(Light ? "#DDDDE2" : "#3A3A3E"), Child = inside, FlowDirection = FlowDirection.LeftToRight }; // pictures are never turned around
        if (pic is var (key, get))
        {
            void Put(BitmapSource b) { if (b != null) face.Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill }; }
            BitmapSource have; lock (pics) pics.TryGetValue(key, out have);
            if (have != null) Put(have); else { var d = Dispatcher.CurrentDispatcher; var t = new Thread(() => { try { Thread.Sleep(300); /* after the page has slid in, as drawing them all holds everything up */ var b = get(); lock (pics) pics[key] = b; d.BeginInvoke(() => Put(b)); } catch (Exception e) { Log.Write("picture " + key + ": " + e.Message); } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
        }
        var ring = new Border { BorderBrush = on ? Blue : Brushes.Transparent, BorderThickness = new Thickness(2.5), CornerRadius = new CornerRadius(11), Padding = new Thickness(1.5), Child = face };
        var s = new StackPanel { Width = TW + 8 }; s.Children.Add(ring); s.Children.Add(new TextBlock { Text = name, Foreground = on ? Txt : Sub, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(4, 4, 4, 0) });
        var b0 = Flat(s, pick); b0.Margin = new Thickness(0, 0, 5, 10); b0.ToolTip = name; System.Windows.Automation.AutomationProperties.SetName(b0, name);
        if (remove != null) { var m = new System.Windows.Controls.MenuItem { Header = "Remove from this list" }; m.Click += (_, _) => remove(); b0.ContextMenu = new ContextMenu { Items = { m } }; }
        return b0;
    }

    // ---------- building blocks ----------

    void Note(string s) => body.Children.Add(new TextBlock { Text = s, Foreground = Sub, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 10, 14, 0) });
    void Section(string head, params UIElement[] rows)
    {
        if (head != null) body.Children.Add(new TextBlock { Text = head, FontWeight = FontWeights.SemiBold, Foreground = Txt, Margin = new Thickness(14, 20, 0, 8) }); var s = new StackPanel(); for (int i = 0; i < rows.Length; i++) { if (i > 0) s.Children.Add(new Rectangle { Height = 1, Fill = LineB, Margin = new Thickness(14, 0, 14, 0) }); s.Children.Add(rows[i]); }
        body.Children.Add(new Border { Background = CardB, CornerRadius = new CornerRadius(12), Child = s, Margin = new Thickness(0, head == null && body.Children.Count > 0 ? 14 : 0, 0, 0) });
    }
    internal static UIElement Row(string name, string sub, UIElement right, bool top = false)
    {
        var g = new Grid { Margin = new Thickness(14, 11, 14, 11), MinHeight = 24 }; g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); var l = new StackPanel { VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Center, Margin = new Thickness(0, top ? 2 : 0, 18, 0) }; l.Children.Add(new TextBlock { Text = name, Foreground = Txt, TextWrapping = TextWrapping.Wrap }); if (sub != null) l.Children.Add(new TextBlock { Text = sub, Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) }); g.Children.Add(l);
        if (right is FrameworkElement f) { f.VerticalAlignment = VerticalAlignment.Center; System.Windows.Automation.AutomationProperties.SetName(f, name); } Grid.SetColumn(right, 1); g.Children.Add(right); return g;
    }
    static StackPanel Stack(params UIElement[] e) { var s = new StackPanel(); foreach (var x in e) s.Children.Add(x); return s; }
    internal static UIElement Toggle(bool on, Action<bool> set)
    {
        Color Tone() => ((SolidColorBrush)(on ? Blue : C(Light ? "#C9C9CE" : "#545458"))).Color; var go = new TranslateTransform(on ? 16 : 0, 0); var tone = new SolidColorBrush(Tone()); var knob = new Border { RenderTransform = go, Width = 24, Height = 18, CornerRadius = new CornerRadius(9), Background = Brushes.White, Margin = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, Effect = new DropShadowEffect { BlurRadius = 3, ShadowDepth = 1, Opacity = .25 } }; var bar = new Border { Width = 44, Height = 22, CornerRadius = new CornerRadius(11), Background = tone, Child = knob };
        return Flat(bar, () => { on = !on; var ease = new System.Windows.Media.Animation.CubicEase(); go.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(on ? 16 : 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease }); tone.BeginAnimation(SolidColorBrush.ColorProperty, new System.Windows.Media.Animation.ColorAnimation(Tone(), TimeSpan.FromMilliseconds(200)) { EasingFunction = ease }); try { set(on); } catch (Exception e) { Log.Write("setting: " + e.Message); } });
    }
    internal static (Brush bg, Brush ink, Brush field) Paint => (Bg, Txt, Field);
    internal static UIElement Push(string s, Action a) => Flat(new Border { Background = C(Light ? "#FFFFFF" : "#48484C"), CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 4, 14, 5), Child = new TextBlock { Text = s, Foreground = Txt } }, a);
    internal static UIElement Choice(string[] opts, string cur, Action<string> set)
    {
        var tb = new TextBlock { Text = cur, Foreground = Txt, VerticalAlignment = VerticalAlignment.Center }; var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(tb); row.Children.Add(new TextBlock { Text = "\uE70D", FontFamily = Sym, FontSize = 9, Foreground = Sub, Margin = new Thickness(9, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center }); var bd = new Border { Background = C(Light ? "#FFFFFF" : "#48484C"), CornerRadius = new CornerRadius(7), Padding = new Thickness(11, 4, 10, 5), Child = row };
        var pop = new System.Windows.Controls.Primitives.Popup { PlacementTarget = bd, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = System.Windows.Controls.Primitives.PopupAnimation.Fade, VerticalOffset = 4, FlowDirection = L.Flow }; var list = new StackPanel { Margin = new Thickness(5) };
        foreach (var o in opts) { var oo = o; var t = new TextBlock { Text = o, Foreground = Txt }; var it = new Border { Padding = new Thickness(11, 5, 22, 6), CornerRadius = new CornerRadius(6), Child = t, Background = Brushes.Transparent }; it.MouseEnter += (_, _) => { it.Background = Blue; t.Foreground = Brushes.White; }; it.MouseLeave += (_, _) => { it.Background = Brushes.Transparent; t.Foreground = Txt; }; list.Children.Add(Flat(it, () => { pop.IsOpen = false; tb.Text = oo; set(oo); })); }
        pop.Child = new Border { Background = C(Light ? "#FAFAFB" : "#333337"), BorderBrush = LineB, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Child = opts.Length > 12 ? new ScrollViewer { Content = list, MaxHeight = 340, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden } : list, Margin = new Thickness(8, 0, 8, 12), Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = .3 } }; return Flat(bd, () => { pop.IsOpen = true; int n = Array.IndexOf(opts, cur); if (opts.Length > 12 && n >= 0) list.Dispatcher.BeginInvoke(() => ((FrameworkElement)list.Children[n]).BringIntoView(), DispatcherPriority.Loaded); });
    }
    internal static UIElement Percent(double v, Action<double> set) { var t = new TextBlock { Text = $"{v * 100:0} %", Foreground = Sub, Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; var s = Bar(0, 1, v, x => { t.Text = $"{x * 100:0} %"; set(x); }, 200); var r = new StackPanel { Orientation = Orientation.Horizontal }; r.Children.Add(s); r.Children.Add(t); return r; }
    internal static UIElement SliderRow(string lo, string hi, double a, double b, double v, Action<double> set)
    {
        var r = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, lo == null ? 0 : 10, 0, 0) }; TextBlock I(string s) => new() { Text = s, FontFamily = Sym, FontSize = 14, Foreground = Sub, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
        if (lo != null) r.Children.Add(I(lo)); r.Children.Add(Bar(a, b, v, set, 236)); if (hi != null) r.Children.Add(I(hi)); return r;
    }
    static UIElement Bar(double lo, double hi, double v, Action<double> set, double w)
    {
        var c = new Canvas { Width = w, Height = 24, Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = true, FocusVisualStyle = null }; var back = new Border { Width = w, Height = 5, CornerRadius = new CornerRadius(2.5), Background = C(Light ? "#CFCFD4" : "#4A4A4E") }; var fill = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = Blue }; var knob = new Border { Width = 24, Height = 17, CornerRadius = new CornerRadius(8.5), Background = Brushes.White, Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 1, Opacity = .3 } };
        Canvas.SetTop(back, 9.5); Canvas.SetTop(fill, 9.5); Canvas.SetTop(knob, 3.5); c.Children.Add(back); c.Children.Add(fill); c.Children.Add(knob); void Put() { double t = (v - lo) / (hi - lo), x = t * (w - 24); Canvas.SetLeft(knob, x); fill.Width = x + 12; }
        Put(); void Move(double x) { v = lo + Math.Clamp((x - 12) / (w - 24), 0, 1) * (hi - lo); Put(); set(v); }
        c.MouseLeftButtonDown += (_, e) => { c.CaptureMouse(); c.Focus(); Move(e.GetPosition(c).X); }; c.MouseMove += (_, e) => { if (c.IsMouseCaptured) Move(e.GetPosition(c).X); }; c.MouseLeftButtonUp += (_, _) => c.ReleaseMouseCapture(); c.KeyDown += (_, e) => { double st = (hi - lo) / 20 * (c.FlowDirection == FlowDirection.RightToLeft ? -1 : 1); if (e.Key == Key.Left) v -= st; else if (e.Key == Key.Right) v += st; else return; v = Math.Clamp(v, lo, hi); Put(); set(v); e.Handled = true; }; return c;
    }
    internal static UIElement Pick(FrameworkElement pic, string name, bool on, Action a, double rad = 9)
    {
        pic.FlowDirection = FlowDirection.LeftToRight; var s = new StackPanel { Margin = new Thickness(14, 0, 0, 0) }; s.Children.Add(new Border { BorderBrush = on ? Blue : Brushes.Transparent, BorderThickness = new Thickness(2.5), CornerRadius = new CornerRadius(rad + 1), Child = pic, HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(1) }); s.Children.Add(new TextBlock { Text = name, Foreground = on ? Txt : Sub, FontSize = 12, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) }); return Flat(s, a);
    }
    internal static UIElement Swatch(int k, bool on, Action a) { var g = new Grid { Width = 26, Height = 26, Margin = new Thickness(6, 0, 0, 0) }; if (on) g.Children.Add(new Ellipse { Stroke = Blue, StrokeThickness = 2 }); g.Children.Add(new Ellipse { Fill = C($"#{k:X6}"), Width = 19, Height = 19, Stroke = LineB, StrokeThickness = 1 }); return Flat(g, a); }

    static BitmapSource wall; static string wallFor;
    internal static Brush Wall()
    {
        if (Gpu.Wallpaper != null) return new ImageBrush(Gpu.Wallpaper) { Stretch = Stretch.UniformToFill };
        try
        {
            var p = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "Wallpaper", null) as string;
            if (!string.IsNullOrEmpty(p) && File.Exists(p) && wallFor != p) { var b = new BitmapImage(); b.BeginInit(); b.UriSource = new Uri(p); b.DecodePixelWidth = 560; b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze(); wall = b; wallFor = p; }
        }
        catch (Exception e) { Log.Write("wallpaper preview: " + e.Message); }
        if (wall != null) return new ImageBrush(wall) { Stretch = Stretch.UniformToFill };
        return new LinearGradientBrush(Color.FromRgb(120, 170, 200), Color.FromRgb(10, 25, 40), 50);
    }
    internal static FrameworkElement Mini(string mode)
    {
        var g = new Grid { Width = 78, Height = 50 }; g.Children.Add(new Border { Background = Wall(), CornerRadius = new CornerRadius(7) }); var w = new Grid { Margin = new Thickness(24, 21, 0, 0), ClipToBounds = true };
        void Half(int col, bool light) { var b = new Border { Background = C(light ? "#F7F7F8" : "#141416"), CornerRadius = new CornerRadius(col == 0 ? 7 : 0, 0, 7, 0) }; Grid.SetColumn(b, col); w.Children.Add(b); var d = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 6, 0, 0), VerticalAlignment = VerticalAlignment.Top }; foreach (var k in new[] { "#FF5F57", "#FEBC2E", "#28C840" }) d.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = C(k), Margin = new Thickness(0, 0, 2.5, 0) }); Grid.SetColumn(d, col); w.Children.Add(d); }
        w.ColumnDefinitions.Add(new ColumnDefinition()); if (mode == "Auto") { w.ColumnDefinitions.Add(new ColumnDefinition()); Half(0, true); Half(1, false); } else Half(0, mode == "Light"); g.Children.Add(w); return g;
    }
    static FrameworkElement GlassPreview(out Action update)
    {
        var g = new Grid { Width = 300, Height = 186, HorizontalAlignment = HorizontalAlignment.Right, FlowDirection = FlowDirection.LeftToRight }; g.Children.Add(new Border { Background = Wall(), CornerRadius = new CornerRadius(14) }); var blur = new BlurEffect { Radius = 8 }; const double dw = 232, dh = 34; var img = new Border { Width = 300, Height = 186, Background = Wall(), Effect = blur, Margin = new Thickness(-34, -140, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; var clip = new Grid { Width = dw, Height = dh, Clip = new RectangleGeometry(new Rect(0, 0, dw, dh), 11, 11) }; clip.Children.Add(img); var tint = new Border(); clip.Children.Add(tint);
        var dock = new Grid { Width = dw, Height = dh, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12) }; dock.Children.Add(clip); var ic = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }; for (int i = 0; i < 8; i++) ic.Children.Add(new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(6), Background = C("#66FFFFFF"), Margin = new Thickness(3.5, 0, 3.5, 0) }); dock.Children.Add(ic); dock.Children.Add(new Border { CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), BorderBrush = C("#88FFFFFF") }); g.Children.Add(dock);
        update = () => { var c = Config.I; blur.Radius = 3 + c.GlassTint * 26; double a = Math.Clamp((Light ? .30 + c.GlassTint * .55 : .10 + c.GlassTint * .62) + c.GlassOpacity, 0, 1); tint.Background = new SolidColorBrush(Light ? Color.FromArgb((byte)(a * 255), 247, 247, 250) : Color.FromArgb((byte)(a * 255), 23, 24, 28)); }; update(); return g;
    }
}
