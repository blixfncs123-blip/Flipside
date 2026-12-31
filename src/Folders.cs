using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace Flipside;

/// <summary>What's inside a folder on the dock, in a glass panel next to it.</summary>
public class FolderView : Surface
{
    AppItem of; Dock from; readonly Spring open = new(0, 460, 34); float ww, hh; int cols, lift; long closed; AppItem last; const float Pad = 24, Cw = 92, Ch = 96, Top = 42; string near;
    readonly Dictionary<AppItem, Spring> grow = new();
    public Dock From => from; public FolderView() : base("Flipside Folder", 0, 0, 200, 200) { }
    public void Toggle(AppItem f, Dock d) { if (Visible && of == f || !Visible && last == f && Clock.Now - closed < 350) { Hide(); closed = 0; last = null; return; } Open(f, d); }
    public void Open(AppItem f, Dock d)
    {
        App.ClosePopovers(); App.Preview.Hide(); if (OnScreen) HideNow(); of = last = f; from = d; D = d.D; int n = f.Inside.Count; cols = Math.Clamp(n <= 4 ? n : (int)MathF.Ceiling(MathF.Sqrt(n * 1.6f)), 2, 6); int rows = (n + cols - 1) / cols; ww = cols * Cw + 24; hh = Top + rows * Ch + 14; int w = (int)((ww + Pad * 2) * S), h = (int)((hh + Pad * 2) * S), c = d.CenterOf(f), gap = (int)((Pad - 10) * S);
        var m = D.Mon; int x = d.Side == 0 ? c - w / 2 : d.Side == 1 ? d.Bounds.R - gap : d.Bounds.L - w + gap, y = d.Side == 0 ? d.Bounds.T - h + gap : c - h / 2; int slack = (int)((Pad - 8) * S); Place(Math.Clamp(x, m.L - slack, Math.Max(m.L - slack, m.R - w + slack)), Math.Clamp(y, m.T + (int)(MenuBar.BarH * S) - slack, Math.Max(m.T, m.B - h + slack)), w, h); lift = d.Side; grow.Clear(); (open.K, open.D) = (460, 34); open.Snap(0); open.To = 1; Show(); App.OpenedAt = Environment.TickCount64;
    }
    protected override bool ClosesSoftly => true; protected override bool Closed => open.V < .03f; protected override void BeginClose() { closed = Clock.Now; (open.K, open.D) = (900, 60); open.To = 0; }
    protected override void Draw(float dt)
    {
        if (of?.Inside == null) return; Ease(open, dt); float p = open.V, off = (1 - p) * 18, x0 = Pad + (lift == 1 ? -off : lift == 2 ? off : 0), y0 = Pad + (lift == 0 ? off : 0); A = Math.Clamp(p * 1.3f, 0, 1);
        var g = MakeGlass(x0, y0, ww, hh, 26); g.Blur = 18; g.ShadowS = 22; g.ShadowA = .2f; g.Tint = Theme.Light ? new(.97f, .97f, .98f, .55f) : new(.11f, .115f, .13f, .46f); Add(g, "menus"); NextLayer(); Text(of.Name, x0 + 16, y0 + 11, ww - 32, 26, 15, Fg, 650, 1); if (!Closing) Area("name", x0 + 40, y0 + 8, ww - 80, 30, () => Rename(of));
        for (int i = 0; i < of.Inside.Count; i++)
        {
            var it = of.Inside[i]; string id = "f" + i; int row = i / cols, inRow = Math.Min(cols, of.Inside.Count - row * cols); float cx = x0 + ww / 2 + (i % cols - (inRow - 1) / 2f) * Cw, cy = y0 + Top + row * Ch + 34, come = Math.Clamp(p * 1.5f - i * .05f, 0, 1.06f); if (!grow.TryGetValue(it, out var gr)) grow[it] = gr = new Spring(0, 380, 26); gr.To = Hot == id ? 1 : 0; Ease(gr, dt); float s = 56 * (.6f + .4f * come) * (1 + .12f * gr.V);
            from.Icon(this, it, cx - s / 2, cy - s / 2, s, gr.V); if (it.Wins.Count > 0) Dot(cx, cy + 35, 2.2f, Fg); Text(it.Name, cx - Cw / 2 + 3, cy + 37, Cw - 6, 20, 12, Fg, 500, 1); if (Closing) continue;
            var a = Area(id, cx - Cw / 2, cy - 36, Cw, Ch - 4, () => { Hide(); Apps.Click(it); }); a.Right = () => { N.GetCursorPos(out var q); var m = new List<MenuItem> { new(it.Wins.Count > 0 ? "New Window" : "Open", () => { Hide(); Apps.Start(it); }) }; if (Apps.AsAdmin(it) != null) m.Add(new("Run as administrator", () => { Hide(); Apps.StartAsAdmin(it); })); m.Add(MenuItem.Line); m.Add(new("Change icon…", () => { Hide(); OwnIcon.Pick(it); })); if (OwnIcon.Of(it) != null) m.Add(new("Use its normal icon", () => OwnIcon.Set(it, null))); m.Add(new("Take out of the folder", () => { Hide(); Apps.TakeOut(of, it); })); App.Popup.Open(this, m, q.X, q.Y, false); };
        }
    }
    public static void Rename(AppItem f) { App.ClosePopovers(); Say.Ask("Name this folder", f.Name, s => { f.Name = s; Apps.SavePins(); App.RedrawAll(); }); }
}

/// <summary>A small box that asks for a few words.</summary>
static class Say
{
    public static void Ask(string what, string now, Action<string> then) => SettingsWindow.Run(() =>
    {
        var w = new Window { Title = what, Width = 330, Height = 142, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false, Topmost = true, FontFamily = new("Segoe UI Variable Text, Segoe UI"), FontSize = 13.5 }; var (bg, ink, field) = SettingsWindow.Paint; w.Background = bg;
        var box = new TextBox { Text = now, Height = 32, Background = field, Foreground = ink, CaretBrush = ink, BorderThickness = new Thickness(0), Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 30, Margin = new Thickness(0, 10, 0, 12) }; bool done = false;
        void End(bool ok) { if (done) return; done = true; var s = box.Text.Trim(); w.Close(); if (ok && s.Length > 0) Ui.Post(() => then(s)); }
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; row.Children.Add(SettingsWindow.Push("Cancel", () => End(false))); var ok = SettingsWindow.Push("Save", () => End(true)); ((FrameworkElement)ok).Margin = new Thickness(8, 0, 0, 0); row.Children.Add(ok); var s0 = new StackPanel { Margin = new Thickness(18, 15, 18, 0) }; s0.Children.Add(new TextBlock { Text = what, Foreground = ink, FontWeight = FontWeights.SemiBold }); s0.Children.Add(box); s0.Children.Add(row); w.Content = s0;
        w.SourceInitialized += (_, _) => { int round = 2; N.DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 33, ref round, 4); }; w.KeyDown += (_, e) => { if (e.Key == Key.Enter) End(true); else if (e.Key == Key.Escape) End(false); }; w.Loaded += (_, _) => { w.Activate(); box.Focus(); box.SelectAll(); }; w.Closing += (_, _) => done = true; w.Deactivated += (_, _) => End(false); w.Show();
    });
}
