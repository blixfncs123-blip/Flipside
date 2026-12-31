using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using K = Flipside.SettingsWindow;
using Path = System.Windows.Shapes.Path;

namespace Flipside;

/// <summary>
/// What people see the first time Flipside opens: it starts up, asks how everything should be laid out, then shows how to use it.
/// After an update it starts up the same way, then only shows what's new (News.cs).
/// The real dock and bar sit on top of this window, so every choice can be seen straight away.
/// </summary>
public sealed class Welcome : Window
{
    static Welcome win;
    public static void Open(bool news = false) => K.Run(() => { if (win != null) { win.Activate(); return; } try { App.Welcoming = 1; Ui.Post(App.Refresh); win = new Welcome(news); win.Show(); win.Activate(); } catch (Exception e) { Log.Write("welcome: " + e); win = null; App.Welcoming = 0; Ui.Post(App.Refresh); } });
    public static void Shut() => K.Run(() => win?.Finish());
    /// <summary>Only for the test script: a picture of this window alone.</summary>
    public static void Shot(string file) => K.Run(() => { if (win == null) { Log.Write("welcome isn't open"); return; } var b = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(win); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(file); e.Save(f); });
    public static void Turn(int to) => K.Run(() => { if (win != null) { win.at = to; win.Page(1); } });

    static SolidColorBrush W(double a) { var b = new SolidColorBrush(Color.FromArgb((byte)(a * 255), 255, 255, 255)); b.Freeze(); return b; }
    readonly Grid root = new(), page = new(); readonly StackPanel dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; readonly Border card; UIElement back; TextBlock nextText, backText, skipText; bool tongue = !Config.I.LanguageAsked; string picked; /* tongue: the language question is still on the screen */ UIElement skip, next; int at; bool ending;
    const double Wide = 760; static readonly CubicEase Out = new() { EasingMode = EasingMode.EaseOut };

    readonly News.Item[] news; readonly bool ask; bool leaving; // ask: they get the counting question. leaving: they pressed Skip, so it is the last thing they see
    Welcome(bool update)
    {
        ask = !update || Config.I.CountMe && !Config.I.CountAsked; if (update) news = News.Since(Config.I.WelcomedFor == App.Version ? "" : Config.I.WelcomedFor); Title = update ? "What's new in Flipside" : "Welcome to Flipside"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = true; Background = new SolidColorBrush(Color.FromRgb(10, 11, 14)); Foreground = Brushes.White; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13.5; UseLayoutRounding = true;
        SourceInitialized += (_, _) => { var m = Gpu.Main.Mon; N.SetWindowPos(new WindowInteropHelper(this).Handle, 0, m.L, m.T, m.W, m.H, N.SWP_NOZORDER | N.SWP_NOACTIVATE); int sq = 1; N.DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref sq, 4); };
        root.FlowDirection = L.Flow; root.Children.Add(Backdrop()); card = new Border { Width = Wide, CornerRadius = new CornerRadius(26), Background = new SolidColorBrush(Color.FromArgb(150, 20, 21, 26)), BorderThickness = new Thickness(1), BorderBrush = new LinearGradientBrush(Color.FromArgb(120, 255, 255, 255), Color.FromArgb(24, 255, 255, 255), 90), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 40, 0, 110), Visibility = Visibility.Collapsed };
        var inside = new Grid { Margin = new Thickness(34, 28, 34, 24) }; inside.RowDefinitions.Add(new RowDefinition()); inside.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); inside.Children.Add(page); page.Height = 440;
        var foot = new Grid { Margin = new Thickness(0, 18, 0, 0), Height = 38 }; Grid.SetRow(foot, 1); foot.Children.Add(dots); back = Button("Back", false, () => Go(-1), out backText); ((FrameworkElement)back).HorizontalAlignment = HorizontalAlignment.Left; foot.Children.Add(back); skip = K.Flat(skipText = new TextBlock { Text = "Skip", Foreground = W(.6), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 12, 0) }, Skip); ((FrameworkElement)skip).HorizontalAlignment = HorizontalAlignment.Left; foot.Children.Add(skip);
        next = Button("Continue", true, () => Go(1), out nextText); ((FrameworkElement)next).HorizontalAlignment = HorizontalAlignment.Right; foot.Children.Add(next); inside.Children.Add(foot); card.Child = inside; root.Children.Add(card); Content = root;
        KeyDown += (_, e) => { if (e.Key == Key.Enter && card.Visibility == Visibility.Visible) { Go(1); e.Handled = true; } };
        Closing += (_, e) => { if (!ending) { e.Cancel = true; Finish(true); } }; Closed += (_, _) => { win = null; page.Children.Clear(); Stage.Forget(); Lean.Soon(3000); }; Loaded += (_, _) => Boot();
    }

    // ---------- starting up ----------

    /// <summary>Your own wallpaper, very soft and dark, so it feels like the glass is already there.</summary>
    static UIElement Backdrop()
    {
        var g = new Grid(); BitmapSource b = null;
        try
        {
            if (Gpu.Wallpaper != null) b = new TransformedBitmap(Gpu.Wallpaper, new ScaleTransform(72.0 / Gpu.Wallpaper.PixelWidth, 72.0 / Gpu.Wallpaper.PixelWidth));
            else { var p = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "Wallpaper", null) as string; if (!string.IsNullOrEmpty(p) && File.Exists(p)) { var i = new BitmapImage(); i.BeginInit(); i.UriSource = new Uri(p); i.DecodePixelWidth = 72; i.CacheOption = BitmapCacheOption.OnLoad; i.EndInit(); b = i; } }
        }
        catch (Exception e) { Log.Write("welcome picture: " + e.Message); }
        if (b != null) { b.Freeze(); var im = new Image { Source = b, Stretch = Stretch.UniformToFill, Opacity = .55, Effect = new BlurEffect { Radius = 60, RenderingBias = RenderingBias.Performance }, Margin = new Thickness(-80), CacheMode = new BitmapCache(.25) }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); g.Children.Add(im); }
        else g.Background = new LinearGradientBrush(Color.FromRgb(32, 48, 72), Color.FromRgb(12, 13, 18), 60);
        g.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(60, 8, 9, 12), Color.FromArgb(150, 8, 9, 12), 90) }); return g;
    }
    static DoubleAnimation To(double a, double b, int ms, int wait = 0, IEasingFunction e = null) => new(a, b, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(wait), EasingFunction = e ?? Out, FillBehavior = FillBehavior.HoldEnd };
    void Boot()
    {
        // the two halves of Flipside's ring connect, then the name and a thin line fill in underneath
        var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; var logo = new Grid { Width = 120, Height = 120 };
        var meet = new Connect { Width = 120, Height = 120 }; logo.Children.Add(meet); box.Children.Add(logo); var name = new TextBlock { Text = "Flipside", FontSize = 30, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 26, 0, 0), Opacity = 0 }; box.Children.Add(name);
        var ver = new TextBlock { Text = (news != null ? "Updated to version " : "Version ") + App.Version, FontSize = 14, Foreground = W(.6), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0), Opacity = 0 }; box.Children.Add(ver); ver.BeginAnimation(OpacityProperty, To(0, 1, 500, 1550));
        var fill = new Border { Width = 0, Height = 4, CornerRadius = new CornerRadius(2), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left }; var line = new Border { Width = 180, Height = 4, CornerRadius = new CornerRadius(2), Background = W(.18), Margin = new Thickness(0, 24, 0, 0), Child = fill, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center }; box.Children.Add(line); root.Children.Add(box);
        meet.BeginAnimation(Connect.TProperty, new DoubleAnimation(0, Connect.Long, TimeSpan.FromSeconds(Connect.Long)) { FillBehavior = FillBehavior.HoldEnd });
        name.BeginAnimation(OpacityProperty, To(0, 1, 500, 1350)); line.BeginAnimation(OpacityProperty, To(0, 1, 300, 1450)); fill.BeginAnimation(WidthProperty, To(0, 180, 1200, 1550, new CubicEase { EasingMode = EasingMode.EaseInOut }));
        After(2950, () => { if (ending) return; var gone = To(1, 0, 260); gone.Completed += (_, _) => { root.Children.Remove(box); card.Visibility = Visibility.Visible; card.BeginAnimation(OpacityProperty, To(0, 1, 380)); Rise(card, 26); if (tongue) Tongue(); else Page(1); App.Welcoming = 2; Ui.Post(App.Refresh); }; box.BeginAnimation(OpacityProperty, gone); });
    }
    void After(int ms, Action a) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); a(); }; t.Start(); }
    static void Rise(UIElement e, double from, bool side = false) { var t = new TranslateTransform(); e.RenderTransform = t; t.BeginAnimation(side ? TranslateTransform.XProperty : TranslateTransform.YProperty, To(from, 0, 420)); }

    // ---------- moving between pages ----------

    /// <summary>The AI chat lives in the top bar, so its page only shows when there is one.</summary>
    Func<UIElement>[] Pages => news != null ? news.Select(i => (Func<UIElement>)(() => New(i))).Concat(ask ? new Func<UIElement>[] { Count_ } : Array.Empty<Func<UIElement>>()).ToArray() : Config.I.MenuBar && Config.I.AiButton ? new Func<UIElement>[] { Layout_, Dock_, Extras, Look_, Basics, HowTo, AiChat, Count_, Ready } : new Func<UIElement>[] { Layout_, Dock_, Extras, Look_, Basics, HowTo, Count_, Ready };
    int CountAt => !ask ? -1 : news != null ? Pages.Length - 1 : Pages.Length - 2;
    bool Unanswered => ask && !Config.I.CountAsked;
    internal static UIElement New(News.Item i)
    {
        var s = new StackPanel(); var film = i.Draw(); film.Step?.Invoke(0); if (film is FrameworkElement f) f.FlowDirection = FlowDirection.LeftToRight; s.Children.Add(film); var top = Snug(new TextBlock { Text = i.Head, FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI") }); top.Margin = new Thickness(2, 24, 0, 0); s.Children.Add(top);
        s.Children.Add(new TextBlock { Text = i.Text, Foreground = W(.7), FontSize = 14.5, LineHeight = 22, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 7, 0, 0) }); return s;
    }
    /// <summary>Comes before everything else, once. There is no way past it without choosing.</summary>
    void Tongue(bool again = false)
    {
        root.FlowDirection = L.Flow; backText.Text = "Back"; skipText.Text = "Skip"; nextText.Text = "Continue"; Title = news != null ? L.T("What's new in Flipside") : L.T("Welcome to Flipside");
        var s = Sheet("Choose your language", "You can change it later in Settings, under General."); var list = new StackPanel(); double was = roll?.VerticalOffset ?? 0; roll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Height = L.All.Length > 6 ? 308 : double.NaN, Focusable = false };
        void Fill()
        {
            list.Children.Clear(); var rows = new List<UIElement>(); var q = find.Trim();
            // Windows' own language comes first, so most people don't have to look for theirs
            foreach (var l in L.All.OrderBy(l => l.id == L.Windows ? 0 : 1)) if (q == "" || Has(l.name, q) || Has(English(l.culture), q)) rows.Add(Tongue(l.id, l.name, l.hello));
            if (rows.Count > 0) Rows(list, rows.ToArray()); else list.Children.Add(new TextBlock { Text = "No language with that name.", Foreground = W(.6), FontSize = 14, Margin = new Thickness(4, 10, 0, 0) });
        }
        if (L.All.Length > 6)
        {
            var box = new TextBox { Text = find, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, CaretBrush = Brushes.White, FontSize = 14.5, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(38, 0, 12, 0) }; var hint = new TextBlock { Text = "Search languages", Foreground = W(.45), FontSize = 14.5, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(41, 0, 0, 0), Visibility = find == "" ? Visibility.Visible : Visibility.Collapsed }; System.Windows.Automation.AutomationProperties.SetName(box, L.T("Search languages"));
            box.TextChanged += (_, _) => { find = box.Text; hint.Visibility = find == "" ? Visibility.Visible : Visibility.Collapsed; K.ForceDark = true; try { Fill(); } finally { K.ForceDark = false; } roll.ScrollToTop(); };
            var g = new Grid(); g.Children.Add(new TextBlock { Text = "\uE721", FontFamily = K.Sym, FontSize = 14, Foreground = W(.6), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) }); g.Children.Add(hint); g.Children.Add(box); s.Children.Add(new Border { Height = 40, CornerRadius = new CornerRadius(12), Background = W(.1), Child = g, Margin = new Thickness(0, 0, 0, 12) });
        }
        if (L.All.Length > 6) roll.OpacityMask = new LinearGradientBrush(new GradientStopCollection { new(Colors.White, 0), new(Colors.White, .88), new(Colors.Transparent, 1) }, 90); list.Margin = new Thickness(0, 0, 0, L.All.Length > 6 ? 24 : 0); Fill(); s.Children.Add(roll); page.Children.Clear(); page.Children.Add(s); if (again) { roll.UpdateLayout(); roll.ScrollToVerticalOffset(was); } else { s.BeginAnimation(OpacityProperty, To(0, 1, 300)); Rise(s, 34, true); }
        dots.Children.Clear(); back.Visibility = skip.Visibility = Visibility.Collapsed; next.Visibility = picked == null ? Visibility.Collapsed : Visibility.Visible;
    }
    ScrollViewer roll; string find = "";
    static string English(string culture) { try { return System.Globalization.CultureInfo.GetCultureInfo(culture).EnglishName; } catch { return ""; } }
    /// <summary>Accents don't matter, so "espanol" finds Español.</summary>
    static bool Has(string name, string part) => System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(name, part, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
    UIElement Tongue(string id, string name, string hello)
    {
        bool on = id == picked; L.Raw = true; var g = new Grid { Height = 52, Margin = new Thickness(16, 0, 16, 0) }; g.Children.Add(new TextBlock { Text = name, FontSize = 15.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        g.Children.Add(new TextBlock { Text = hello, FontSize = 14, Foreground = W(on ? .9 : .5), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 36, 0) }); L.Raw = false;
        g.Children.Add(new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(on ? 0 : 1.5), BorderBrush = W(.35), Background = on ? Brushes.White : Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Child = on ? new TextBlock { Text = "\uE73E", FontFamily = K.Sym, FontSize = 11, Foreground = K.Blue, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null });
        var box = new Border { Background = on ? K.Blue : Brushes.Transparent, CornerRadius = new CornerRadius(12), Child = g }; if (!on) { box.MouseEnter += (_, _) => box.Background = W(.08); box.MouseLeave += (_, _) => box.Background = Brushes.Transparent; }
        var b = K.Flat(box, () => Choose(id)); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; System.Windows.Automation.AutomationProperties.SetName(b, name); return b;
    }
    void Choose(string id) { if (!tongue || L.All.All(l => l.id != id)) return; picked = id; Config.I.Language = id; L.Pick(); Config.Changed(); Tongue(true); }
    /// <summary>Goes through the language question without showing a window, and draws it into files: Flipside.exe --tongue folder</summary>
    public static void Try(string folder)
    {
        var c = Config.I; var (asked, lang, was) = (c.LanguageAsked, c.Language, c.WelcomedFor); var say = new List<string>(); Directory.CreateDirectory(folder);
        var th = new Thread(() =>
        {
            foreach (var update in new[] { true, false }) try
            {
                c.LanguageAsked = false; c.Language = ""; c.WelcomedFor = "1.1.1"; L.Pick(); var w = new Welcome(update); w.card.Visibility = Visibility.Visible; string kind = update ? "update" : "first"; w.Content = null; System.Windows.Documents.TextElement.SetForeground(w.root, Brushes.White);
                void Pic(string n) { w.root.Measure(new Size(900, 700)); w.root.Arrange(new Rect(0, 0, 900, 700)); w.root.UpdateLayout(); w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); Thread.Sleep(450); w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); var b = new RenderTargetBitmap(900, 700, 96, 96, PixelFormats.Pbgra32); b.Render(w.root); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(System.IO.Path.Combine(folder, $"{kind}-{n}.png")); e.Save(f); }
                w.Tongue(); w.Go(1); w.Go(-1); w.Skip(); w.Finish(true); say.Add($"{kind}: before choosing: still asking {w.tongue}, closed {w.ending}, Continue {w.next.Visibility}, Skip {w.skip.Visibility}"); Pic("0");
                var clock = System.Diagnostics.Stopwatch.StartNew(); double worst = 0; foreach (var l in L.All) { clock.Restart(); w.Choose(l.id); worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds); if (l.id != "de" && l.id != "ja" && l.id != "ar" && l.id != L.All[^1].id) { if (L.Id != l.id) say.Add($"{kind}: {l.id} was not taken"); continue; } if (update) Pic(l.id); say.Add($"{kind}: {l.id} -> language {L.Id}, asked {c.LanguageAsked}, Continue {w.next.Visibility} '{w.nextText.Text}'"); }
                say.Add($"{kind}: {L.All.Length} languages, slowest to pick {worst:0} ms"); clock.Restart(); for (int i = 0; i < 20; i++) { L.Id = "en"; Config.I.Language = "de"; L.Pick(); } say.Add($"{kind}: unpacking one takes {clock.Elapsed.TotalMilliseconds / 20:0.0} ms"); w.find = "esp"; w.Tongue(); Pic("find"); w.find = ""; w.Choose("de"); w.Go(1); Pic("then"); say.Add($"{kind}: after Continue: still asking {w.tongue}, asked {c.LanguageAsked}, page {w.at + 1} of {w.Pages.Length}, '{w.nextText.Text}' '{w.backText.Text}' '{w.skipText.Text}' '{w.Title}'"); say.Add($"{kind}: opened again, asks: {new Welcome(update).tongue}");
            }
            catch (Exception e) { say.Add("failed: " + e); }
        }); th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join(); (c.LanguageAsked, c.Language, c.WelcomedFor) = (asked, lang, was); Config.Save(); File.WriteAllLines(System.IO.Path.Combine(folder, "said.txt"), say);
    }
    /// <summary>Draws every page in one language into files, without showing a window: Flipside.exe --tongue folder ar</summary>
    public static void Draw(string folder, string id)
    {
        Directory.CreateDirectory(folder); var th = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher)); // so the example chat plays
            foreach (var update in new[] { false, true }) try
            {
                Config.I.Language = id; Config.I.LanguageAsked = true; Config.I.WelcomedFor = "1.1.1"; Config.I.CountAsked = false; Config.I.MenuBar = Config.I.AiButton = Config.I.DockOn = true; L.Pick(); var w = new Welcome(update); w.card.Visibility = Visibility.Visible; w.Content = null; System.Windows.Documents.TextElement.SetForeground(w.root, Brushes.White); System.Windows.Documents.TextElement.SetFontFamily(w.root, w.FontFamily); System.Windows.Documents.TextElement.SetFontSize(w.root, w.FontSize);
                for (int i = 0; i < w.Pages.Length; i++)
                {
                    w.at = i; w.Page(1); var clock = System.Diagnostics.Stopwatch.StartNew(); while (clock.ElapsedMilliseconds < (!update && i == 6 ? 14000 : 700)) { w.root.Measure(new Size(900, 700)); w.root.Arrange(new Rect(0, 0, 900, 700)); w.root.UpdateLayout(); w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); Thread.Sleep(15); }
                    var b = new RenderTargetBitmap(900, 700, 96, 96, PixelFormats.Pbgra32); b.Render(w.root); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(System.IO.Path.Combine(folder, $"{(update ? "news" : "page")}-{i + 1}.png")); e.Save(f);
                }
                w.playing++;
            }
            catch (Exception e) { Log.Write("welcome pictures: " + e); }
        }); th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join();
    }
    /// <summary>Only for the test script.</summary>
    public static void Speak(string id) => K.Run(() => { if (id == "next") win?.Go(1); else if (id == "close") win?.Close(); else win?.Choose(id); });
    int playing; // goes up with every page, so the example chat stops when you move on
    static bool Many => Gpu.Displays.Count > 1;
    /// <summary>Skipping still gets the one question that is theirs to answer.</summary>
    void Skip() { if (ending || tongue) return; if (Unanswered && at != CountAt) { leaving = true; at = CountAt; Page(1); } else Finish(); }
    void Go(int d) { if (tongue) { if (picked == null || d < 0) return; tongue = false; Config.I.LanguageAsked = true; Config.Changed(); Page(1); return; } if (ending || d > 0 && at == CountAt && Unanswered) return; if (leaving && d > 0) { Finish(); return; } if (at + d >= Pages.Length) { Finish(); return; } if (at + d < 0) return; at += d; Page(d); }
    /// <summary>wish: somebody wants to close it, which has to wait until a language is picked.</summary>
    void Finish(bool wish = false)
    {
        if (ending || wish && tongue) return; ending = true; playing++; Config.I.Welcomed = true; Config.I.WelcomedFor = App.Version; App.Welcoming = 0; Config.Changed(); K.Vanish(this, 260);
    }
    void Page(int way)
    {
        K.ForceDark = true; UIElement p; playing++; at = Math.Clamp(at, 0, Pages.Length - 1); try { p = Pages[at](); } finally { K.ForceDark = false; }
        page.Children.Clear(); page.Children.Add(p); Fit(p); p.BeginAnimation(OpacityProperty, To(0, 1, 300)); Rise(p, 34 * way, true);
        Dots(); bool wait = at == CountAt && Unanswered; next.Visibility = wait ? Visibility.Collapsed : Visibility.Visible; back.Visibility = at > 0 && !leaving ? Visibility.Visible : Visibility.Collapsed; skip.Visibility = at == 0 && at != CountAt ? Visibility.Visible : Visibility.Collapsed; nextText.Text = at == Pages.Length - 1 ? "Start using Flipside" : "Continue"; System.Windows.Automation.AutomationProperties.SetName(next, nextText.Text);
    }
    /// <summary>A page that's a little too tall, which happens in languages with long words, is made a little smaller instead of being cut off.</summary>
    void Fit(UIElement p) { if (p is not FrameworkElement f) return; for (double k = 1; k > .7; k -= .04) { f.LayoutTransform = k == 1 ? Transform.Identity : new ScaleTransform(k, k); f.Measure(new Size(Wide - 70, double.PositiveInfinity)); if (f.DesiredSize.Height <= page.Height) return; } }
    void Dots()
    {
        dots.Children.Clear(); for (int i = 0; i < Pages.Length; i++) dots.Children.Add(new Border { Width = i == at ? 20 : 7, Height = 7, CornerRadius = new CornerRadius(3.5), Background = W(i == at ? 1 : i < at ? .5 : .22), Margin = new Thickness(3.5, 0, 3.5, 0) });
    }
    void Again() { K.ForceDark = true; try { var p = at <= 3 ? Pages[at]() : null; if (p != null) { page.Children.Clear(); page.Children.Add(p); Fit(p); Dots(); } } finally { K.ForceDark = false; } }
    static UIElement Button(string s, bool main, Action a, out TextBlock t)
    {
        t = new TextBlock { Text = s, Foreground = main ? new SolidColorBrush(Color.FromRgb(14, 15, 18)) : Brushes.White, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }; var b = new Border { Background = main ? Brushes.White : W(.14), CornerRadius = new CornerRadius(19), Padding = new Thickness(22, 0, 22, 1), Height = 38, Child = t };
        b.MouseEnter += (_, _) => b.Opacity = .86; b.MouseLeave += (_, _) => b.Opacity = 1; var f = K.Flat(b, a); System.Windows.Automation.AutomationProperties.SetName(f, s); return f;
    }
    static StackPanel Sheet(string head, string sub)
    {
        var s = new StackPanel(); s.Children.Add(Snug(new TextBlock { Text = head, FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI") })); s.Children.Add(new TextBlock { Text = sub, Foreground = W(.66), FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 20) }); return s;
    }
    static void Rows(StackPanel to, params UIElement[] rows)
    {
        var s = new StackPanel(); foreach (var r in rows) { if (r == null) continue; if (s.Children.Count > 0) s.Children.Add(new Rectangle { Height = 1, Fill = W(.09), Margin = new Thickness(14, 0, 14, 0) }); s.Children.Add(r); }
        to.Children.Add(new Border { Background = W(.07), CornerRadius = new CornerRadius(14), Child = s, Margin = new Thickness(0, 0, 0, 14) });
    }
    static void Live_() => Ui.Post(App.RedrawAll);

    // ---------- the pages ----------

    UIElement Layout_()
    {
        var c = Config.I; var s = Sheet("How do you want it laid out?", "Pick one and watch your screen change. You can change your mind later in Settings."); var row = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        void One(int col, string name, string sub, bool dock, bool bar)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition()); bool on = c.DockOn == dock && c.MenuBar == bar; var k = new StackPanel(); k.Children.Add(new Border { BorderThickness = new Thickness(2.5), BorderBrush = on ? K.Blue : Brushes.Transparent, CornerRadius = new CornerRadius(15), Padding = new Thickness(2), Child = Picture(dock, bar), HorizontalAlignment = HorizontalAlignment.Center });
            k.Children.Add(new TextBlock { Text = name, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 1) }); k.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = W(.6), HorizontalAlignment = HorizontalAlignment.Center });
            var b = K.Flat(k, () => { c.DockOn = dock; c.MenuBar = bar; c.HideTaskbar = dock; Config.Changed(); Again(); }); System.Windows.Automation.AutomationProperties.SetName(b, name); b.HorizontalAlignment = HorizontalAlignment.Center; Grid.SetColumn(b, col); row.Children.Add(b);
        }
        One(0, "Dock and top bar", "The full Flipside look", true, true); One(1, "Just the dock", "Nothing at the top", true, false); One(2, "Just the top bar", "Keeps the Windows taskbar", false, true); s.Children.Add(row);
        Rows(s, Many ? K.Row("Show it on", $"You have {Gpu.Displays.Count} monitors.", K.Choice(new[] { "Every monitor", "My main monitor only" }, c.AllScreens ? "Every monitor" : "My main monitor only", v => { c.AllScreens = v[0] == 'E'; Config.Changed(); })) : null,
            K.Row("Hide the Windows taskbar", "It comes straight back if you quit Flipside.", K.Toggle(c.HideTaskbar, v => { c.HideTaskbar = v; Config.Changed(); })));
        return s;
    }
    static FrameworkElement Picture(bool dock, bool bar)
    {
        var g = new Grid { Width = 206, Height = 122, ClipToBounds = true, FlowDirection = FlowDirection.LeftToRight }; g.Children.Add(new Border { Background = K.Wall(), CornerRadius = new CornerRadius(11) });
        if (bar) { var t = new Grid { Height = 12, VerticalAlignment = VerticalAlignment.Top }; t.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), CornerRadius = new CornerRadius(11, 11, 0, 0) }); var l = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; foreach (var w in new[] { 5, 20, 11, 11 }) l.Children.Add(new Border { Width = w, Height = 4, CornerRadius = new CornerRadius(2), Background = W(.9), Margin = new Thickness(0, 0, 5, 0) }); t.Children.Add(l); t.Children.Add(new Border { Width = 26, Height = 4, CornerRadius = new CornerRadius(2), Background = W(.9), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 9, 0) }); g.Children.Add(t); }
        if (dock) { var d = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 4, 6, 4) }; for (int i = 0; i < 7; i++) d.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3.6), Background = W(i == 0 ? 1 : .72), Margin = new Thickness(2, 0, 2, 0) }); g.Children.Add(new Border { Child = d, Background = new SolidColorBrush(Color.FromArgb(105, 20, 22, 28)), BorderBrush = W(.55), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 7) }); }
        else { var d = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; for (int i = 0; i < 6; i++) d.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(1.5), Background = W(.85), Margin = new Thickness(2, 0, 2, 0) }); g.Children.Add(new Border { Height = 14, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(215, 28, 30, 36)), CornerRadius = new CornerRadius(0, 0, 11, 11), Child = d }); }
        return g;
    }

    UIElement Dock_()
    {
        var c = Config.I; if (!c.DockOn) { var o = Sheet("Your dock", "You've chosen the layout without a dock, so there's nothing to set here."); Rows(o, K.Row("Show the dock after all", null, K.Toggle(false, v => { c.DockOn = v; c.HideTaskbar = v; Config.Changed(); Again(); }))); return o; }
        var s = Sheet("Your dock", (c.DockSide is "Left" or "Right" ? $"It's on the {c.DockSide.ToLower()} of the screen now." : "It's at the bottom of the screen now.") + " Move these and watch it, then run your mouse over it.");
        Rows(s, K.Row("Size", null, K.SliderRow(null, null, 34, 72, c.DockSize, v => { c.DockSize = (float)v; Live_(); })), K.Row("How much icons grow", "When your mouse is over them.", K.SliderRow(null, null, 0, .9, c.Magnify, v => { c.Magnify = (float)v; Live_(); })));
        const string cov = "When a window covers it"; Rows(s, K.Row("Hide the dock", $"Push your mouse to the {(c.DockSide is "Left" or "Right" ? c.DockSide.ToLower() : "bottom")} edge to bring it back.", K.Choice(new[] { "Never", cov, "Always" }, c.DockHide is "Never" or "Always" ? c.DockHide : cov, v => { c.DockHide = v == cov ? "Covered" : v; Config.Changed(); })),
            K.Row("Show open windows", "Small live pictures when you hover over an app.", K.Toggle(c.Previews, v => { c.Previews = v; Config.Changed(); })));
        return s;
    }

    UIElement Extras()
    {
        var c = Config.I; var s = Sheet("The Island and widgets", "Widgets lie on your wallpaper, behind your windows, so you'll see them once you finish here.");
        Rows(s, K.Row("The Island", "A pill at the top that comes out for music, volume and timers. Rest your mouse on it to open it. For a timer, open search and type \u201Ctimer 10\u201D.", K.Toggle(c.Island, v => { c.Island = v; Config.Changed(); if (v) Ui.After(300, () => App.Island.ShowVolume()); })));
        Rows(s, Widget.Kinds.Take(4).Select(k => K.Row(k.name + " widget", k.sub, K.Toggle(c.Widgets.Contains(k.id), v => { c.Widgets.Remove(k.id); if (v) c.Widgets.Add(k.id); Config.Changed(); }))).ToArray());
        Rows(s, K.Row("Edit widgets", "They stay locked in place. Switch this on to drag them around once you finish here, then click the blue tick to lock them again.", K.Toggle(Widget.Editing, v => Ui.Post(() => Widget.Edit(v)))));
        return s;
    }

    UIElement Look_()
    {
        var c = Config.I; var s = Sheet("Pick your look", "This changes the dock, the menus and every panel."); StackPanel H() => new() { Orientation = Orientation.Horizontal };
        var look = H(); foreach (var m in new[] { "Light", "Dark", "Auto" }) look.Children.Add(K.Pick(K.Mini(m), m, c.Appearance == m, () => { c.Appearance = m; if (m != "Auto") Theme.SetWindows(m == "Light"); Config.Changed(); Again(); }));
        var sty = H(); foreach (var m in new[] { "Default", "Dark", "Transparent", "Tinted", "Dotted" }) sty.Children.Add(K.Pick(K.IconSample(m), m, c.IconStyle == m, () => { c.IconStyle = m; Config.Changed(); Again(); }, 13));
        var cols = H(); foreach (var k in new[] { 0x2F7CF6, 0x8B5CF6, 0xEC4F93, 0xEF4B4B, 0xF58A3C, 0xF2C12E, 0x3DB35F, 0x949497 }) { int kk = k; cols.Children.Add(K.Swatch(kk, c.IconColour == kk, () => { c.IconColour = kk; c.IconStyle = "Tinted"; Config.Changed(); Again(); })); }
        Rows(s, K.Row("Appearance", "Changes Windows and your apps too.", look, true), K.Row("Glass", "Clear to frosted.", K.SliderRow(null, null, 0, 1, c.GlassTint, v => { c.GlassTint = (float)v; Live_(); })), K.Row("Icons", null, sty, true), c.IconStyle == "Tinted" ? K.Row("Icon colour", null, cols) : null); return s;
    }

    UIElement Basics()
    {
        var c = Config.I; var s = Sheet("Sound and everyday things", "The volume changes as you move it.");
        Rows(s, K.Row("Volume", null, K.Percent(Sound.Level, v => { Sound.Set((float)v); Live_(); })), K.Row("24-hour clock", null, K.Toggle(c.Clock24, v => { c.Clock24 = v; Config.Changed(); })));
        Rows(s, K.Row("Open Flipside when you sign in", null, K.Toggle(App.AtLogin, v => App.AtLogin = v)), K.Row("Windows key opens search", "Shortcuts like Win+E still work.", K.Toggle(c.WinKeySearch, v => { c.WinKeySearch = v; Config.Changed(); })),
            K.Row("Coloured window buttons", "Red closes, yellow minimises, green fills the screen.", K.Toggle(c.WindowButtons, v => { c.WindowButtons = v; Config.Changed(); })), K.Row("Windows pour into the dock", "When you open, close or minimise them.", K.Toggle(c.WindowAnimations, v => { c.WindowAnimations = v; Config.Changed(); }))); return s;
    }

    /// <summary>A title that gets a little smaller instead of being cut off, for languages with long words.</summary>
    static Viewbox Snug(TextBlock t) => new() { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Child = t };

    UIElement HowTo()
    {
        var c = Config.I; var s = Sheet("How to use it", "Try them now if you like. Click anywhere else to close what opens."); var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-6, 0, -6, 0) };
        void Tip(string sym, string head, string text, string go = null, Action act = null)
        {
            var d = new DockPanel(); var ic = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = W(.13), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 12, 0), Child = new TextBlock { Text = sym, FontFamily = K.Sym, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }; DockPanel.SetDock(ic, System.Windows.Controls.Dock.Left); d.Children.Add(ic);
            var t = new StackPanel(); var top = new Grid(); top.ColumnDefinitions.Add(new ColumnDefinition()); top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); top.Children.Add(Snug(new TextBlock { Text = head, FontWeight = FontWeights.SemiBold })); if (go != null) { var b = K.Flat(new TextBlock { Text = go, Foreground = new SolidColorBrush(Color.FromRgb(122, 180, 255)), FontWeight = FontWeights.SemiBold, FontSize = 12.5 }, () => Ui.Post(act)); b.HorizontalAlignment = HorizontalAlignment.Right; b.Margin = new Thickness(8, 0, 0, 0); Grid.SetColumn(b, 1); System.Windows.Automation.AutomationProperties.SetName(b, go + ": " + head); top.Children.Add(b); }
            t.Children.Add(top); t.Children.Add(new TextBlock { Text = text, Foreground = W(.68), FontSize = 12.5, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) }); d.Children.Add(t); g.Children.Add(new Border { Background = W(.07), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(6), Child = d });
        }
        string key = c.WinKeySearch ? c.SearchKey == "Off" ? "Tap the Windows key" : $"Tap the Windows key or press {c.SearchKey}" : c.SearchKey == "Off" ? "Click the magnifying glass at the top" : $"Press {c.SearchKey}"; key = L.T(key);
        Tip("\uE721", "Search", key + ", then type an app, a file or a setting.", "Try it", () => App.Search.Toggle(null, Gpu.Main));
        if (c.DockOn) Tip("\uE90E", "Dock", "Click an app to open it, click again to minimise it. Drag to rearrange, right-click for more.");
        if (c.MenuBar) { Tip("\uE700", "Top bar", "The menus on the left belong to the app you're using. Music, volume and the clock are on the right."); Tip("\uE9E9", "Control centre", "The two little switches near the clock. Sound, brightness, dark mode and screenshots.", "Show me", () => App.Control.Open("main", "cc", Gpu.Mon.R - 160)); }
        if (c.WindowButtons) Tip("\uE737", "Window buttons", "On the right of each window. Red closes it, yellow minimises it, green fills the screen.");
        if (c.MenuBar && c.AiButton) Tip("\uE8BD", "Ask an AI", "Pick Claude, ChatGPT, Gemini, Muse or one that runs on your PC. Nothing is sent until you ask.", "Show me", () => App.Bar.OpenChat());
        if (!c.MenuBar) Tip("\uE713", "Settings and quitting", "Search for \"Flipside\" to find Settings, or \"Quit Flipside\" to get normal Windows back.");
        s.Children.Add(g); return s;
    }

    /// <summary>A short made-up chat that plays by itself, so people can see what it's like before they choose an AI.</summary>
    UIElement AiChat()
    {
        var s = Sheet("Ask an AI from the top bar", "This is what it looks like once you've picked one."); var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(262) }); g.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel { Margin = new Thickness(0, 0, 22, 0) };
        void Way(string head, string text) { var w = new StackPanel(); w.Children.Add(Snug(new TextBlock { Text = head, FontWeight = FontWeights.SemiBold })); w.Children.Add(new TextBlock { Text = text, Foreground = W(.68), FontSize = 12.5, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) }); left.Children.Add(new Border { Background = W(.07), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 11, 14, 12), Margin = new Thickness(0, 0, 0, 10), Child = w }); }
        Way("Easiest", "The Claude app or ChatGPT's website. Your question opens there, ready to send."); Way("Free, right in the bar", "Gemini with a free key from Google, or Ollama, which runs on your own PC."); Way("With your own API key", "Claude, ChatGPT or Muse in the bar. You pay them for what you use.");
        left.Children.Add(new TextBlock { Text = "Click Add AI in the top bar to pick one. It's fine to skip this.", Foreground = W(.6), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 2, 0, 0) }); g.Children.Add(left);

        var chat = new Grid { Height = 344 }; chat.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); chat.RowDefinitions.Add(new RowDefinition()); chat.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var head = new Grid { Margin = new Thickness(16, 11, 12, 10) }; head.Children.Add(new TextBlock { Text = "Your AI", FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center }); head.Children.Add(new Border { Background = W(.14), CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 3), HorizontalAlignment = HorizontalAlignment.Right, Child = new TextBlock { Text = "Example, not a real answer", FontSize = 11, Foreground = W(.8) } }); chat.Children.Add(head);
        var talk = new StackPanel { Margin = new Thickness(16, 2, 16, 6) }; var roll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = talk, Focusable = false, IsHitTestVisible = false }; Grid.SetRow(roll, 1); chat.Children.Add(roll);
        var ask = new TextBlock { FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(14, 0, 44, 1) }; var send = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 7, 0), Child = new TextBlock { Text = "\uE74A", FontFamily = K.Sym, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        var box = new Grid(); box.Children.Add(ask); box.Children.Add(send); var foot = new Border { Height = 38, Margin = new Thickness(10, 4, 10, 10), CornerRadius = new CornerRadius(14), Background = W(.12), Child = box }; Grid.SetRow(foot, 2); chat.Children.Add(foot);
        var frame = new Border { Background = new SolidColorBrush(Color.FromArgb(120, 10, 11, 15)), BorderBrush = new LinearGradientBrush(Color.FromArgb(130, 255, 255, 255), Color.FromArgb(40, 255, 255, 255), 90), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Child = chat, VerticalAlignment = VerticalAlignment.Top }; Grid.SetColumn(frame, 1); g.Children.Add(frame); s.Children.Add(g);
        Play(playing, talk, roll, ask, send); return s;
    }
    async void Play(int me, StackPanel talk, ScrollViewer roll, TextBlock ask, Border send)
    {
        async Task<bool> Wait(int ms) { await Task.Delay(ms); return me == playing && !ending; }
        void Idle() { ask.Text = "Ask your AI"; ask.Foreground = W(.5); send.Background = W(.16); }
        async Task<bool> Ask(string q)
        {
            for (int i = 1; i <= q.Length; i++) { ask.Text = q[..i]; ask.Foreground = Brushes.White; send.Background = K.Blue; if (!await Wait(42)) return false; }
            if (!await Wait(420)) return false; Idle(); var b = new Border { Background = K.Blue, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 7, 12, 8), HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 300, Margin = new Thickness(0, talk.Children.Count > 0 ? 14 : 0, 0, 12), Child = new TextBlock { Text = q, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap } };
            talk.Children.Add(b); Rise(b, 12); roll.ScrollToEnd(); return true;
        }
        async Task<bool> Say(string t, bool code = false)
        {
            var x = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = code ? 12 : 13.5, LineHeight = code ? 17 : 20, Foreground = W(.95) }; if (code) { x.FontFamily = new FontFamily("Cascadia Mono, Consolas"); x.FlowDirection = FlowDirection.LeftToRight; }
            talk.Children.Add(code ? new Border { Background = new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 8, 0, 8), Child = x } : x);
            for (int i = 0; i < t.Length; i += 3)
            {
                x.Inlines.Clear(); bool bold = false; foreach (var part in t[..Math.Min(t.Length, i + 3)].Split('*')) { if (part.Length > 0) x.Inlines.Add(new System.Windows.Documents.Run(part) { FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal }); bold = !bold; }
                roll.ScrollToEnd(); if (!await Wait(24)) return false;
            }
            return true;
        }
        async Task<bool> Think() { var d = new TextBlock { Foreground = W(.7), FontSize = 16 }; talk.Children.Add(d); roll.ScrollToEnd(); for (int i = 0; i < 6; i++) { d.Text = new string('\u2022', i % 3 + 1); if (!await Wait(150)) return false; } talk.Children.Remove(d); return true; }
        try
        {
            while (true)
            {
                Idle(); talk.Children.Clear(); talk.BeginAnimation(OpacityProperty, null); if (!await Wait(700)) return;
                if (!await Ask(L.T("Got an idea for dinner tonight?")) || !await Think() || !await Say(L.T("How about *garlic butter pasta*? It takes about 15 minutes, and you probably have most of it already.")) || !await Wait(1500)) return;
                if (!await Ask(L.T("Write a script that says hello")) || !await Think() || !await Say(L.T("Here's one in Python:")) || !await Say("name = input(\"Who are you? \")\nprint(f\"Hello, {name}!\")", true) || !await Say(L.T("Save it as *hello.py*, then run it.")) || !await Wait(5000)) return;
                talk.BeginAnimation(OpacityProperty, To(1, 0, 350)); if (!await Wait(400)) return;
            }
        }
        catch (Exception e) { Log.Write("welcome example: " + e.Message); }
    }

    /// <summary>Yes or no, with nothing chosen for them. Flipside sends nothing until they press one.</summary>
    UIElement Count_()
    {
        var c = Config.I; var s = Sheet("Allow user tracking?", "It shows the person who makes Flipside how many people are using it.");
        Rows(s, K.Row("What it sends", "That Flipside is on, once every ten minutes, with its version and a random code that changes each time it starts.", new Border()), K.Row("What it never sends", "Your name, your files or anything you do on your PC. Your internet address isn't saved.", new Border()));
        var two = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-6, 6, -6, 0) };
        void One(string text, bool yes) { bool on = c.CountAsked && c.CountMe == yes; var b = Button(text, on, () => { c.CountMe = yes; c.CountAsked = true; Config.Save(); Online.Answered(); Go(1); }, out var t); t.HorizontalAlignment = HorizontalAlignment.Center; var f = (FrameworkElement)b; f.Margin = new Thickness(6, 0, 6, 0); f.HorizontalAlignment = HorizontalAlignment.Stretch; two.Children.Add(b); }
        One("Yes, allow", true); One("No thanks", false); s.Children.Add(two);
        s.Children.Add(new TextBlock { Text = "You can change this any time in Settings, under About.", Foreground = W(.6), FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) }); return s;
    }

    UIElement Ready()
    {
        var c = Config.I; var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; var l = new Connect { Width = 120, Height = 120, Margin = new Thickness(0, 0, 0, 20) }; l.BeginAnimation(Connect.TProperty, new DoubleAnimation(0, Connect.Long, TimeSpan.FromSeconds(Connect.Long)) { FillBehavior = FillBehavior.HoldEnd }); s.Children.Add(l);
        s.Children.Add(new TextBlock { Text = "You're all set", FontSize = 30, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center }); s.Children.Add(new TextBlock { Text = (c.MenuBar ? "Click the Flipside icon in the top left corner for Settings, or to quit and get normal Windows back." : "Search for \"Flipside\" to open Settings, or \"Quit Flipside\" to get normal Windows back.") + "\nYou can see this again from Settings, under About.", Foreground = W(.68), FontSize = 14, LineHeight = 22, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 620, Margin = new Thickness(0, 10, 0, 0) }); return s;
    }
}

/// <summary>Flipside's icon putting itself together: the two halves of the ring swing in and click into each other, then the dot pops in.</summary>
public class Connect : FrameworkElement
{
    public const double Long = 2, Meet = 1.1;
    public static readonly DependencyProperty TProperty = DependencyProperty.Register("T", typeof(double), typeof(Connect), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public double T { get => (double)GetValue(TProperty); set => SetValue(TProperty, value); }
    readonly BitmapSource tile = Logo.Read("LogoTile.png"), cream = Logo.Read("LogoCream.png"), coral = Logo.Read("LogoCoral.png"), dot = Logo.Read("LogoDot.png");
    public Connect() { RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); FlowDirection = FlowDirection.LeftToRight; }
    static double Part(double t, double from, double len) => Math.Clamp((t - from) / len, 0, 1);
    static double Back(double p) { double q = p - 1; return 1 + 2.4 * q * q * q + 1.4 * q * q; } // goes a touch too far and settles
    protected override void OnRender(DrawingContext g)
    {
        double w = ActualWidth, m = w / 2, t = T; var all = new Rect(0, 0, w, w); double p = Part(t, .1, Meet - .1), e = p < .5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2, hit = Math.Max(0, t - Meet) / .08, jolt = 1 + .07 * hit * Math.Exp(1 - hit);
        g.PushTransform(new ScaleTransform(jolt, jolt, m, m));
        double back = Part(t, Meet - .12, .5); if (back > 0) { double s = .55 + .45 * Back(back); g.PushOpacity(Math.Min(1, back * 3)); g.PushTransform(new ScaleTransform(s, s, m, m)); g.DrawImage(tile, all); g.Pop(); g.Pop(); }
        g.PushOpacity(Part(t, .1, .35)); g.PushTransform(new RotateTransform(-210 * (1 - e), m, m)); double off = w * .34 * (1 - e);
        g.PushTransform(new TranslateTransform(off, off)); g.DrawImage(coral, all); g.Pop(); g.PushTransform(new TranslateTransform(-off, -off)); g.DrawImage(cream, all); g.Pop(); g.Pop(); g.Pop();
        double d = Part(t, Meet, .38); if (d > 0) { double s = Math.Max(0, Back(d)); g.PushTransform(new ScaleTransform(s, s, m, m)); g.DrawImage(dot, all); g.Pop(); }
        double real = Part(t, Meet + .42, .35); if (real > 0) { g.PushOpacity(real); g.DrawImage(Logo.Picture, all); g.Pop(); } // the finished icon, with its shadows
        g.Pop();
    }
    /// <summary>Draws it into picture files, to check it without opening anything: Flipside.exe --boot folder</summary>
    public static int Save(string folder)
    {
        for (int i = 0; i <= 40; i++)
        {
            var c = new Connect { Width = 120, Height = 120, Margin = new Thickness(60), T = i * Long / 40 }; var host = new Border { Background = new SolidColorBrush(Color.FromRgb(24, 34, 50)), Child = c }; host.Measure(new Size(240, 240)); host.Arrange(new Rect(0, 0, 240, 240)); host.UpdateLayout();
            var b = new RenderTargetBitmap(480, 480, 192, 192, PixelFormats.Pbgra32); b.Render(host); var f = new PngBitmapEncoder(); f.Frames.Add(BitmapFrame.Create(b)); using var o = File.Create(System.IO.Path.Combine(folder, $"{i:00}.png")); f.Save(o);
        }
        return 0;
    }
}
