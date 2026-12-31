using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Flipside;

/// <summary>The Lock Screen page.</summary>
public partial class SettingsWindow
{
    static readonly (string n, int c)[] LockTones = { ("White", -1), ("Coral", 0xFF7A6B), ("Gold", 0xFFC94D), ("Mint", 0x7FE3B0), ("Sky", 0x7CC4FF), ("Violet", 0xB99BFF) };
    static readonly (string n, int m)[] Waits = { ("Only when I lock it", 0), ("1 minute", 1), ("2 minutes", 2), ("5 minutes", 5), ("10 minutes", 10), ("15 minutes", 15), ("30 minutes", 30) };
    int peekLock;
    void LockPage()
    {
        var c = Config.I; if (!Lock.Can) { Note("The version from the MSIX installer can't change the lock screen, because Windows keeps its settings separate. The normal download can."); return; }
        var pic = new Image { Height = 270, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); body.Children.Add(new Border { Child = pic, Height = 270, Margin = new Thickness(0, 2, 0, 16), HorizontalAlignment = HorizontalAlignment.Center });
        void Draw_() { int mine = ++peekLock; Task.Run(async () => { await Task.Delay(320); if (mine != peekLock) return; try { var b = Lock.Still(960, 540, 9, 0, DateTime.Now); await Dispatcher.BeginInvoke(() => { if (mine == peekLock) { pic.Source = b; pic.Clip = new RectangleGeometry(new Rect(0, 0, 480, 270), 14, 14); } }); } catch (Exception e) { Log.Write("lock screen preview: " + e.Message); } }); }
        void Set(Action a) { a(); Config.Changed(); Draw_(); } Draw_();
        Section("Flipside's lock screen", Row("Show it in front of the normal one", "A big clock over your moving wallpaper. Press any key and Windows asks for your password as always. Flipside never sees it.", Toggle(c.LockOn, v => Set(() => c.LockOn = v))),
            Row("Comes up after", "When nobody has touched the PC.", Choice(Waits.Select(w => w.n).ToArray(), Waits.FirstOrDefault(w => w.m == c.LockAfter).n ?? "10 minutes", v => Set(() => c.LockAfter = Waits.First(w => w.n == v).m))), Row("See it now", "Only a look, nothing gets locked.", Push("Show", () => Ui.Post(Lock.Try))));
        Section("How it looks", Row("Clock", null, Choice(new[] { "Glass", "Solid", "Outline" }, c.LockClock, v => Set(() => c.LockClock = v))), Row("Font", null, Choice(Styles.Fonts.Select(f => f.name).ToArray(), c.LockFont, v => Set(() => c.LockFont = v))),
            Row("Colour", null, Choice(LockTones.Select(q => q.n).ToArray(), LockTones.FirstOrDefault(q => q.c == c.LockColour).n ?? "White", v => Set(() => c.LockColour = LockTones.First(q => q.n == v).c))), Row("Where the clock is", null, Choice(new[] { "Top", "Middle", "Corner" }, c.LockSpot, v => Set(() => c.LockSpot = v))),
            Row("What's playing and the battery", "Anyone walking past can see the song.", Toggle(c.LockMore, v => Set(() => c.LockMore = v))));
        Section("The normal lock screen", Row("Match my wallpaper", "Puts a still of your wallpaper there too. Videos can't be matched." + (Lock.Spotlight && !c.LockPicture ? " You have Windows Spotlight on. To get that back later, pick it again in Windows Settings." : ""), Toggle(c.LockPicture, v => Set(() => c.LockPicture = v))));
        Note("Win+L always goes straight to the normal lock screen. Flipside's comes up when you've been away, or when you lock the PC from Flipside: the menu at the top left, search or a hot corner.");
    }
}
