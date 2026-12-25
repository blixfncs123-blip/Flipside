using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Flipside;

/// <summary>Sends a complaint to whoever makes Flipside. Only when the person presses Send, and only the words, Flipside's version and the Windows version.</summary>
public static class Complain
{
    public const string Home = "https://flipside-complaints.blixfncs123.workers.dev"; // the complaints server. While this is empty the box isn't shown
    public const int Most = 2000;
    public static string Ours = App.Version, Draft = "";
    public static string Windows => $"Windows {(Environment.OSVersion.Version.Build >= 22000 ? 11 : 10)} build {Environment.OSVersion.Version.Build}";

    public static async Task<(bool ok, string words)> Send(string words, string home = null)
    {
        try
        {
            using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Flipside");
            using var body = new StringContent(JsonSerializer.Serialize(new { version = Ours, windows = Windows, words }), Encoding.UTF8, "application/json"); await body.LoadIntoBufferAsync();
            using var r = await h.PostAsync((home ?? Home) + "/complaint", body); using var j = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            return (r.IsSuccessStatusCode, j.RootElement.GetProperty("message").GetString());
        }
        catch (Exception e) { Log.Write("complaint: " + e.GetType().Name); return (false, "It didn't send. Check your internet and try again."); }
    }
}

public partial class SettingsWindow
{
    void Complaints()
    {
        if (Complain.Home.Length == 0) return;
        var box = new TextBox { Text = Complain.Draft, MaxLength = Complain.Most, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 96, Background = Bg, Foreground = Txt, CaretBrush = Txt, BorderBrush = LineB, BorderThickness = new Thickness(1), Padding = new Thickness(9, 7, 9, 7), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(14, 0, 14, 10) }; AutomationProperties.SetName(box, "Your complaint");
        var note = new TextBlock { Text = "Sends what you write, your Flipside version and your Windows version. Please leave out names, passwords and anything private.", Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        bool going = false; UIElement send = null; send = Push("Send", async () =>
        {
            if (going) return; var words = box.Text.Trim(); if (words.Length < 3) { note.Text = "Write a few words first."; return; }
            going = true; send.Opacity = .5; note.Text = "Sending…"; var (ok, said) = await Complain.Send(words); going = false; send.Opacity = 1; note.Text = said; if (ok) box.Text = "";
        });
        box.TextChanged += (_, _) => Complain.Draft = box.Text;
        var foot = new DockPanel { Margin = new Thickness(14, 0, 14, 12) }; DockPanel.SetDock(send, System.Windows.Controls.Dock.Right); foot.Children.Add(send); foot.Children.Add(note);
        var all = new StackPanel(); all.Children.Add(Row("Something wrong?", "Tell the person who makes Flipside. They read every one, but can't write back from here.", new Border())); all.Children.Add(box); all.Children.Add(foot); Section("Complaints", all);
    }
}
