using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Flipside;

/// <summary>The Control Centre page in Settings: a live preview whose tiles can be dragged into a new order or removed, and a library of controls to add.</summary>
public partial class SettingsWindow
{
    const string ControlDrag = "FlipsideControl";

    void ControlCenter_()
    {
        var c = Config.I; var order = ControlCenter.VisibleOrder();
        void Again() { var y = sv.VerticalOffset; Show_("Control Centre"); sv.ScrollToVerticalOffset(y); }
        void Apply(List<string> next) { ControlCenter.ApplyOrder(next); Dispatcher.BeginInvoke(Again, DispatcherPriority.Background); }
        void DropOn(string payload, int insertAt)
        {
            if (string.IsNullOrEmpty(payload)) return; var z = payload.Split(new[] { ':' }, 2); if (z.Length < 2) return; string from = z[0], id = z[1]; var next = order.ToList();
            if (from == "preview")
            {
                int at = next.IndexOf(id); if (at < 0) return; next.RemoveAt(at); if (at < insertAt) insertAt--;
            }
            else if (next.Contains(id)) next.Remove(id);
            insertAt = Math.Clamp(insertAt, 0, next.Count); next.Insert(insertAt, id); Apply(next);
        }
        string Dragged(DragEventArgs e) => e.Data.GetDataPresent(ControlDrag) ? e.Data.GetData(ControlDrag) as string : null;
        void Arm(FrameworkElement source, string payload, Action<Point> down = null)
        {
            Point start = default; bool armed = false;
            source.PreviewMouseLeftButtonDown += (_, e) => { if (e.LeftButton != MouseButtonState.Pressed || InButton(e.OriginalSource as DependencyObject)) return; start = e.GetPosition(null); down?.Invoke(start); armed = true; };
            source.PreviewMouseMove += (_, e) =>
            {
                if (!armed) return; if (e.LeftButton != MouseButtonState.Pressed) { armed = false; return; } var p = e.GetPosition(null); if (Math.Abs(p.X - start.X) < 6 && Math.Abs(p.Y - start.Y) < 6) return;
                armed = false; DragDrop.DoDragDrop(source, new DataObject(ControlDrag, payload), DragDropEffects.Move);
            };
            source.PreviewMouseLeftButtonUp += (_, _) => armed = false; source.MouseLeave += (_, _) => { if (Mouse.LeftButton != MouseButtonState.Pressed) armed = false; };
        }

        // ---------- the live preview ----------
        var grid = new Grid { Width = 4 * 68 + 3 * 12, HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, AllowDrop = true };
        for (int i = 0; i < 4; i++) { grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) }); if (i < 3) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) }); }
        var packed = ControlCenter.Pack(order); int rows = packed.Count == 0 ? 1 : packed.Max(p => p.Row) + 1;
        for (int r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(r == rows - 1 ? 68 : 80) });

        if (order.Count == 0)
        {
            var empty = new Border { Width = 308, Height = 68, CornerRadius = new CornerRadius(17), Background = C(Light ? "#F7F7FA" : "#2E2E33"), Child = new TextBlock { Text = "Drop controls here", Foreground = Sub, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            Grid.SetColumnSpan(empty, 7); empty.AllowDrop = true; empty.DragOver += (_, e) => { if (Dragged(e) != null) { e.Effects = DragDropEffects.Move; empty.BorderBrush = Blue; } e.Handled = true; }; empty.Drop += (_, e) => { var p = Dragged(e); if (p != null) DropOn(p, 0); e.Handled = true; };
            grid.Children.Add(empty);
        }
        foreach (var (info, col, row) in packed)
        {
            var cell = new Grid { AllowDrop = false, Cursor = Cursors.Hand, ToolTip = info.Name + " — " + info.Desc, Background = Brushes.Transparent };
            Grid.SetColumn(cell, col * 2); Grid.SetColumnSpan(cell, info.Span * 2 - 1); Grid.SetRow(cell, row);
            var face = new Border { CornerRadius = new CornerRadius(17), Background = C(Light ? "#F7F7FA" : "#313136"), BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(2), AllowDrop = true };
            cell.Children.Add(face);

            // what it looks like: a round icon tile, a wide pill, or a little slider
            if (info.Span == 1)
            {
                face.Child = new TextBlock { Text = info.Sym, FontFamily = Sym, FontSize = 22, Foreground = Txt, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            else if (info.Id is "bright" or "sound")
            {
                var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
                var head = new StackPanel { Orientation = Orientation.Horizontal }; head.Children.Add(new TextBlock { Text = info.Sym, FontFamily = Sym, FontSize = 13, Foreground = Txt, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }); head.Children.Add(new TextBlock { Text = info.Name, Foreground = Txt, FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                s.Children.Add(head); var track = new Grid { Height = 5, Margin = new Thickness(0, 8, 0, 0) }; track.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = C(Light ? "#D4D4DA" : "#55555B") }); track.Children.Add(new Border { CornerRadius = new CornerRadius(2.5), Background = Blue, HorizontalAlignment = HorizontalAlignment.Left, Width = info.Id == "sound" ? 116 : 132 }); s.Children.Add(track); face.Child = s;
            }
            else
            {
                var s = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) };
                s.Children.Add(new TextBlock { Text = info.Sym, FontFamily = Sym, FontSize = 17, Foreground = Txt, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) });
                s.Children.Add(new TextBlock { Text = info.Name, Foreground = Txt, FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }); face.Child = s;
            }

            // the little remove button, top right
            var remove = Flat(new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = C(Light ? "#E4E4E9" : "#4E4E56"), Child = new TextBlock { Text = "\uE711", FontFamily = Sym, FontSize = 8.5, Foreground = Sub, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }, () => { var next = order.ToList(); next.Remove(info.Id); Apply(next); });
            remove.HorizontalAlignment = HorizontalAlignment.Right; remove.VerticalAlignment = VerticalAlignment.Top; remove.Margin = new Thickness(0, 3, 3, 0); remove.ToolTip = "Remove " + info.Name; System.Windows.Automation.AutomationProperties.SetName(remove, "Remove " + info.Name); cell.Children.Add(remove);

            // drag to reorder, or drop another control before or after this one
            string id = info.Id; Arm(cell, "preview:" + id);
            face.DragOver += (_, e) => { if (Dragged(e) != null) { e.Effects = DragDropEffects.Move; face.BorderBrush = Blue; e.Handled = true; } };
            face.DragLeave += (_, _) => face.BorderBrush = Brushes.Transparent;
            face.Drop += (_, e) => { face.BorderBrush = Brushes.Transparent; var p = Dragged(e); if (p == null) return; e.Handled = true; bool after = e.GetPosition(face).X > face.ActualWidth / 2; DropOn(p, order.IndexOf(id) + (after ? 1 : 0)); };
            grid.Children.Add(cell);
        }

        var stage = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(16), AllowDrop = true, Child = grid };
        stage.DragOver += (_, e) => { if (Dragged(e) != null) { e.Effects = DragDropEffects.Move; e.Handled = true; } };
        stage.Drop += (_, e) => { var p = Dragged(e); if (p == null) return; e.Handled = true; DropOn(p, order.Count); };

        var backdrop = new Grid { Margin = new Thickness(14, 0, 14, 14) };
        backdrop.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = Wall() });
        backdrop.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = C(Light ? "#CCFFFFFF" : "#B8141418") });
        backdrop.Children.Add(stage);
        var preview = new StackPanel();
        preview.Children.Add(new TextBlock { Text = "Drag a tile onto another to put it before or after it, or onto empty space to move it to the end. Click × to remove a tile.", Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 11, 14, 10) });
        preview.Children.Add(backdrop);
        Section("Preview", preview);

        // ---------- controls that are not in the preview yet ----------
        var left = ControlCenter.Catalog.Where(k => !order.Any(id => id == k.Id)).ToList();
        if (left.Count == 0) Section("Add controls", new TextBlock { Text = "Every control is already in the preview. Remove one to send it back here.", Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 11, 14, 11) });
        else
        {
            var shelf = new WrapPanel { Margin = new Thickness(14, 10, 14, 4) };
            foreach (var info in left)
            {
                var card = new Border { Width = 256, Background = C(Light ? "#F7F7FA" : "#313136"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 10, 10), Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand, ToolTip = info.Desc };
                var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var ic = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(9), Background = C(Light ? "#E7E9EF" : "#424249"), Child = new TextBlock { Text = info.Sym, FontFamily = Sym, FontSize = 15, Foreground = Txt, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }; row.Children.Add(ic);
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 8, 0) }; words.Children.Add(new TextBlock { Text = info.Name, Foreground = Txt, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }); words.Children.Add(new TextBlock { Text = info.Desc, Foreground = Sub, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, LineHeight = 15, Margin = new Thickness(0, 1, 0, 0) }); Grid.SetColumn(words, 1); row.Children.Add(words);
                string id = info.Id; var add = Flat(new Border { Width = 30, Height = 28, CornerRadius = new CornerRadius(8), Background = C(Light ? "#FFFFFF" : "#4B4B52"), Child = new TextBlock { Text = "\uE710", FontFamily = Sym, FontSize = 11, Foreground = Txt, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }, () => { var next = order.ToList(); next.Add(id); Apply(next); });
                add.ToolTip = "Add " + info.Name; System.Windows.Automation.AutomationProperties.SetName(add, "Add " + info.Name); add.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(add, 2); row.Children.Add(add); card.Child = row;
                Arm(card, "library:" + id); shelf.Children.Add(card);
            }
            var addBody = new StackPanel();
            addBody.Children.Add(new TextBlock { Text = "Click + to add a control to the end of the preview, or drag its card into the preview to choose where it goes.", Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 11, 14, 0) });
            addBody.Children.Add(shelf);
            Section("Add controls", addBody);
        }

        // ---------- adjustments ----------
        var minutes = new[] { "5", "10", "15", "25", "30", "45", "60" }; if (!minutes.Contains(c.ControlTimerMinutes.ToString())) minutes = minutes.Append(c.ControlTimerMinutes.ToString()).OrderBy(int.Parse).ToArray();
        Section("Adjustments", Row("Start timer length", "How long the Start Timer tile counts down for.", Choice(minutes, c.ControlTimerMinutes.ToString(), v => { c.ControlTimerMinutes = int.Parse(v); Config.Changed(); })), Row("Original layout", "Puts the original controls back, and returns the newer ones to the add list.", Push("Reset", () => Apply(ControlCenter.DefaultOrder.ToList()))));
        Note("Display and Sound are sliders: drag them or scroll over them. Changes show up in the Control Centre straight away.");
    }

    static bool InButton(DependencyObject d)
    {
        while (d != null) { if (d is ButtonBase) return true; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
        return false;
    }
}
