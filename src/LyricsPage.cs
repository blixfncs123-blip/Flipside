using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Flipside;

/// <summary>The Lyrics page: the words in the Island, and the big ones on the desktop.</summary>
public partial class SettingsWindow
{
    static readonly (string id, string name, string wall)[] BigWords = { ("Mix", "A bit of everything", "marble"), ("Blocks", "Blocks", "silk"), ("Rush", "Rush", "graphite"), ("Tower", "Tower", "galaxy"), ("Poster", "Poster", "retro"), ("Sketch", "Sketch", "fern") };
    /// <summary>One moment of a style over one of Flipside's own wallpapers. The mix shows four of them.</summary>
    static BitmapSource LyricPicture(string id, string wall)
    {
        const int w = TW * 2, h = TH * 2; var v = new DrawingVisual(); using (var d = v.RenderOpen())
        {
            if (id != "Mix") { d.DrawImage(Live.Still(wall, w, h), new Rect(0, 0, w, h)); d.DrawImage(Verse.Still(id, w, h, 0xB48CFF), new Rect(0, 0, w, h)); }
            else for (int i = 0; i < 4; i++) { var (k, _, bg) = BigWords[new[] { 1, 4, 5, 3 }[i]]; var r = new Rect(i % 2 * w / 2, i / 2 * h / 2, w / 2, h / 2); d.DrawImage(Live.Still(bg, w / 2, h / 2), r); d.DrawImage(Verse.Still(k, w / 2, h / 2, 0xB48CFF), r); }
        }
        var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b;
    }
    void LyricsPage()
    {
        var c = Config.I; bool some = c.LyricLook != "Off"; Section(null, Row("Lyrics", "Shows the words in time with the song. For that it sends the song's name, artist and length to lrclib.net, a free lyrics library. Off by default.", Toggle(c.Lyrics, v => { c.Lyrics = v; Ui.Post(() => Lyrics.Switch(v)); Show_("Lyrics"); })));
        void Set(string id) { c.LyricLook = id; if (id != "Off") { Tips.Did("bigwords"); if (!c.Lyrics) { c.Lyrics = true; Ui.Post(() => Lyrics.Switch(true)); } } Config.Save(); var y = sv.VerticalOffset; Show_("Lyrics"); sv.ScrollToVerticalOffset(y); }
        var all = new WrapPanel { Margin = new Thickness(9, 10, 0, 2) }; all.Children.Add(Card("Off", !some, () => Set("Off"), null, new TextBlock { Text = "\uE711", FontFamily = Sym, FontSize = 20, Foreground = Sub, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }));
        foreach (var (id, name, wall) in BigWords) all.Children.Add(Card(name, c.LyricLook == id, () => Set(id), ("words:" + id, () => LyricPicture(id, wall))));
        Section("Big words on your desktop", all); if (some) Section(null, Row("On every screen", c.LyricLook == "Mix" ? "Each screen gets a different style." : null, Toggle(c.LyricScreens, v => { c.LyricScreens = v; Config.Save(); })), Row("Colour", "It can follow the cover of the song that's playing.", Choice(Tones.Select(t => t.n).ToArray(), Tones.FirstOrDefault(t => t.c == c.MusicColour).n ?? Tones[0].n, v => { c.MusicColour = Tones.First(t => t.n == v).c; Config.Save(); })));
        if (some && !c.Lyrics) Note("Turn on lyrics at the top of this page to see them."); Note("They lie on your wallpaper, behind your windows, and rest while something covers the whole screen. Works with Spotify and most other players and browsers. Songs only come with the time of each line, so the words in between are Flipside's best guess.");
    }
}
