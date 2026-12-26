using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

/// <summary>
/// Flipside's installer. The same code makes two programs: Flipside-Setup.exe has Flipside packed inside it, Uninstall.exe doesn't.
/// Everything goes in your own user folder, so it never needs an administrator. "/silent" does it without a window.
/// It is built with the compiler that comes with Windows (see build.ps1), which is why the C# is an older kind.
/// </summary>
static class Setup
{
    static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string Home = Path.Combine(Local, "Programs", "Flipside"), Exe = Path.Combine(Home, "Flipside.exe"), Remover = Path.Combine(Home, "Uninstall.exe"), Settings = Path.Combine(Local, "Flipside");
    static readonly string StartLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Flipside.lnk"), DeskLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Flipside.lnk");
    const string Entry = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Flipside", RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Page = "https://github.com/blixfncs123-blip/Flipside";
    static readonly Assembly Me = typeof(Setup).Assembly;
    public static readonly bool Installs = Me.GetManifestResourceNames().Contains("flipside.gz");
    public static string Version { get { var v = Me.GetName().Version; string s = v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : ""); return v.Major == 1 && v.Minor == 0 && v.Build > 0 ? "1.0" + v.Build : s; } }

    [STAThread]
    static int Main(string[] a)
    {
        bool silent = a.Contains("/silent"), moved = a.Contains("/moved");
        try
        {
            if (!Installs && !moved) { Move(a); return 0; } // a program can't delete itself, so a copy does it
            if (silent) { if (Installs) Install(a.Contains("/desktop"), null); else Remove(a.Contains("/settings")); if (Installs && a.Contains("/open")) Open(); return 0; }
            new Application().Run(Look.Make()); return 0;
        }
        catch (Exception e) { if (!silent) MessageBox.Show(e.Message, "Flipside", MessageBoxButton.OK, MessageBoxImage.Warning); return 1; }
        finally { if (moved) Forget(); }
    }

    // ---------- putting it on ----------

    public static void Install(bool desktop, Action<double> progress)
    {
        int build; int.TryParse(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "0") as string, out build);
        if (!Environment.Is64BitOperatingSystem || build < 19041) throw new Exception("Flipside needs 64-bit Windows 11, or Windows 10 version 2004 or newer.");
        Directory.CreateDirectory(Home); string fresh = Exe + ".setup";
        try
        {
            string want = Words("flipside.txt").Trim(), got; long size = long.Parse(want.Split(' ')[1]); want = want.Split(' ')[0];
            using (var from = new GZipStream(Me.GetManifestResourceStream("flipside.gz"), CompressionMode.Decompress))
            using (var to = File.Create(fresh))
            using (var sum = SHA256.Create())
            {
                var b = new byte[1 << 17]; int n; long done = 0;
                while ((n = from.Read(b, 0, b.Length)) > 0) { to.Write(b, 0, n); sum.TransformBlock(b, 0, n, null, 0); done += n; if (progress != null) progress(.9 * done / size); }
                sum.TransformFinalBlock(b, 0, 0); got = BitConverter.ToString(sum.Hash).Replace("-", "").ToLowerInvariant();
            }
            if (got != want) throw new Exception("This installer was damaged on the way. Download it again.");
            Close(false); Patiently(delegate { if (File.Exists(Exe)) File.Delete(Exe); File.Move(fresh, Exe); });
        }
        catch (InvalidDataException) { throw new Exception("This installer was damaged on the way. Download it again."); }
        catch (IOException e) { throw new Exception("Flipside couldn't be put on this PC. " + e.Message); }
        finally { try { File.Delete(fresh); } catch { } Tidy(Home); }
        using (var s = Me.GetManifestResourceStream("uninstall.exe")) using (var f = File.Create(Remover)) s.CopyTo(f);
        Link(StartLink); if (desktop) Link(DeskLink);
        using (var k = Registry.CurrentUser.CreateSubKey(Entry))
        {
            k.SetValue("DisplayName", "Flipside"); k.SetValue("DisplayVersion", Version); k.SetValue("Publisher", "Flipside Studios"); k.SetValue("DisplayIcon", Exe); k.SetValue("InstallLocation", Home); k.SetValue("URLInfoAbout", Page);
            k.SetValue("UninstallString", "\"" + Remover + "\""); k.SetValue("QuietUninstallString", "\"" + Remover + "\" /silent"); k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord); k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null && k.GetValue("Flipside") != null) k.SetValue("Flipside", "\"" + Exe + "\""); // it already opened at sign-in from somewhere else: open this one instead
        if (progress != null) progress(1);
    }
    public static void Open() { Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = true, WorkingDirectory = Home }); }

    // ---------- taking it off ----------

    public static void Remove(bool settings)
    {
        Close(true); using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null && Ours(k.GetValue("Flipside") as string)) k.DeleteValue("Flipside", false);
        foreach (var l in new[] { StartLink, DeskLink }) if (File.Exists(l) && Ours(Target(l))) File.Delete(l);
        Patiently(delegate { foreach (var f in new[] { Exe, Exe + ".old", Exe + ".new", Exe + ".setup", Remover }) File.Delete(f); }); Tidy(Home);
        if (settings && Directory.Exists(Settings)) { foreach (var f in new[] { "config.json", "flipside.log", "ai-keys.dat" }) File.Delete(Path.Combine(Settings, f)); Tidy(Settings); }
        Registry.CurrentUser.DeleteSubKeyTree(Entry, false);
    }
    static bool Ours(string path) { return path != null && path.IndexOf(Home + "\\", StringComparison.OrdinalIgnoreCase) >= 0; }
    /// <summary>Only takes a folder away once it's empty, so nothing of yours goes with it.</summary>
    static void Tidy(string folder) { try { if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); } catch { } }
    static void Move(string[] a)
    {
        var to = Path.Combine(Path.GetTempPath(), "Flipside-uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe"); File.Copy(Me.Location, to);
        Process.Start(new ProcessStartInfo(to, string.Join(" ", a) + " /moved") { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() }).Dispose(); // don't wait for it: this one has to close before it can be deleted
    }
    static void Forget() { try { Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del \"" + Me.Location + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() }); } catch { } }

    // ---------- small helpers ----------

    /// <summary>Asks a Flipside that's open to quit, which also puts the normal taskbar back. It is never forced.</summary>
    static void Close(bool onlyOurs)
    {
        for (int i = 0; i < 60; i++)
        {
            string open = null; foreach (var p in Process.GetProcessesByName("Flipside")) using (p) try { var f = p.MainModule.FileName; if (!onlyOurs || Ours(f)) open = f; } catch { }
            if (open == null) return; if (i % 20 == 0) try { using (var q = Process.Start(new ProcessStartInfo(open, "quit") { UseShellExecute = false })) q.WaitForExit(4000); } catch { } Thread.Sleep(250);
        }
        throw new Exception("Flipside is still open. Quit it from the circle at the top left, then try again.");
    }
    static void Patiently(Action a) { for (int i = 0; ; i++) try { a(); return; } catch (Exception e) { if (i >= 40 || !(e is IOException || e is UnauthorizedAccessException)) throw; Thread.Sleep(150); } }
    static string Words(string name) { using (var r = new StreamReader(Me.GetManifestResourceStream(name))) return r.ReadToEnd(); }
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, uint flags); void GetIDList(out IntPtr id); void SetIDList(IntPtr id);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetHotkey(out short k); void SetHotkey(short k); void GetShowCmd(out int c); void SetShowCmd(int c);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max, out int i); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint r); void Resolve(IntPtr w, uint f); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
    }
    static object NewLink() { return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"))); }
    static void Link(string at) { var o = NewLink(); var l = (IShellLinkW)o; l.SetPath(Exe); l.SetWorkingDirectory(Home); l.SetDescription("A glass dock, menu bar, control centre and search"); ((IPersistFile)o).Save(at, true); Marshal.FinalReleaseComObject(o); }
    static string Target(string link) { try { var o = NewLink(); ((IPersistFile)o).Load(link, 0); var s = new StringBuilder(1024); ((IShellLinkW)o).GetPath(s, s.Capacity, IntPtr.Zero, 0); Marshal.FinalReleaseComObject(o); return s.ToString(); } catch { return null; } }
}

/// <summary>The window: what will happen, one choice, one button.</summary>
static class Look
{
    const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Width='500' SizeToContent='Height' WindowStyle='None' AllowsTransparency='True' Background='Transparent' ResizeMode='CanMinimize' WindowStartupLocation='CenterScreen' FontFamily='Segoe UI Variable Text, Segoe UI' FontSize='14' Foreground='White' UseLayoutRounding='True'>
  <Window.Resources>
    <Style TargetType='Button'>
      <Setter Property='Foreground' Value='White'/><Setter Property='Background' Value='#26FFFFFF'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Height' Value='38'/><Setter Property='Padding' Value='22,0,22,1'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' Background='{TemplateBinding Background}' CornerRadius='19' Padding='{TemplateBinding Padding}' BorderThickness='2' BorderBrush='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
        <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='.86'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#2F7CF6'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    </Style>
    <Style TargetType='CheckBox'>
      <Setter Property='Foreground' Value='White'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><StackPanel Orientation='Horizontal' Background='Transparent'><Border x:Name='b' Width='20' Height='20' CornerRadius='6' Background='#1FFFFFFF' BorderBrush='#66FFFFFF' BorderThickness='1.2'><Path x:Name='t' Data='M4,9 L8,13 L15,5' Stroke='White' StrokeThickness='2.2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Visibility='Collapsed'/></Border><ContentPresenter Margin='11,0,0,1' VerticalAlignment='Center'/></StackPanel>
        <ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='t' Property='Visibility' Value='Visible'/><Setter TargetName='b' Property='Background' Value='#2F7CF6'/><Setter TargetName='b' Property='BorderBrush' Value='#2F7CF6'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='White'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    </Style>
  </Window.Resources>
  <Border CornerRadius='24' Background='#16171C' BorderThickness='1' Margin='14'>
    <Border.BorderBrush><LinearGradientBrush StartPoint='0,0' EndPoint='0,1'><GradientStop Color='#78FFFFFF'/><GradientStop Color='#1EFFFFFF' Offset='1'/></LinearGradientBrush></Border.BorderBrush>
    <Border.Effect><DropShadowEffect BlurRadius='14' ShadowDepth='2' Opacity='.45'/></Border.Effect>
    <StackPanel Margin='34,32,34,26'>
      <Image x:Name='Icon' Width='92' Height='92' HorizontalAlignment='Center' RenderOptions.BitmapScalingMode='HighQuality'/>
      <TextBlock x:Name='Head' FontSize='26' FontWeight='SemiBold' FontFamily='Segoe UI Variable Display, Segoe UI' HorizontalAlignment='Center' Margin='0,18,0,0'/>
      <TextBlock x:Name='Sub' Foreground='#B0FFFFFF' TextWrapping='Wrap' TextAlignment='Center' LineHeight='21' Margin='0,8,0,0'/>
      <Border x:Name='Box' Background='#12FFFFFF' CornerRadius='14' Padding='16,13,16,13' Margin='0,22,0,0'><CheckBox x:Name='Tick'/></Border>
      <Border x:Name='Track' Height='4' CornerRadius='2' Background='#2EFFFFFF' Margin='0,30,0,8' Visibility='Collapsed'><Border x:Name='Fill' Height='4' CornerRadius='2' Background='White' HorizontalAlignment='Left' Width='0'/></Border>
      <Grid x:Name='Foot' Margin='0,24,0,0'><Button x:Name='No' HorizontalAlignment='Left' IsCancel='True'/><Button x:Name='Yes' HorizontalAlignment='Right' Background='White' Foreground='#0E0F12' IsDefault='True'/></Grid>
    </StackPanel>
  </Border>
</Window>";
    public static Window Make()
    {
        var w = (Window)XamlReader.Parse(Xaml); Func<string, FrameworkElement> F = n => (FrameworkElement)w.FindName(n); var head = (TextBlock)F("Head"); var sub = (TextBlock)F("Sub"); var tick = (CheckBox)F("Tick"); Button yes = (Button)F("Yes"), no = (Button)F("No"); bool on = Setup.Installs, busy = false, done = false, had = File.Exists(Setup.Exe);
        using (var s = typeof(Setup).Assembly.GetManifestResourceStream("logo.png")) { var b = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); ((Image)F("Icon")).Source = b; w.Icon = b; }
        w.Title = on ? "Install Flipside" : "Uninstall Flipside"; head.Text = on ? (had ? "Update to Flipside " : "Install Flipside ") + Setup.Version : "Uninstall Flipside?";
        sub.Text = on ? "It goes in your own user folder, so it doesn't need an administrator. You can take it off again in Windows Settings, under Apps." : "Your normal Windows taskbar comes back, and Flipside is taken off this PC.";
        tick.Content = on ? "Add a shortcut to the desktop" : "Delete my Flipside settings too"; no.Content = "Cancel"; yes.Content = on ? (had ? "Update" : "Install") : "Uninstall";
        w.MouseLeftButtonDown += (o, e) => { try { w.DragMove(); } catch { } }; w.Closing += (o, e) => { if (busy) e.Cancel = true; }; no.Click += (o, e) => w.Close();
        yes.Click += async (o, e) =>
        {
            if (busy) return; if (done) { if (on) try { Setup.Open(); } catch (Exception x) { MessageBox.Show(w, x.Message, "Flipside"); } w.Close(); return; }
            busy = true; bool t = tick.IsChecked == true; F("Box").Visibility = F("Foot").Visibility = Visibility.Collapsed; F("Track").Visibility = Visibility.Visible; head.Text = on ? "Installing Flipside" : "Removing Flipside"; sub.Text = "This only takes a moment."; string bad = null; w.UpdateLayout(); double wide = F("Track").ActualWidth; int shown = -1;
            Action<double> bar = p => { int now = (int)(p * 100); if (now != shown) { shown = now; w.Dispatcher.BeginInvoke(new Action(() => F("Fill").Width = wide * p)); } };
            try { await Task.Run(() => { if (on) Setup.Install(t, bar); else { bar(.4); Setup.Remove(t); bar(1); } }); } catch (Exception x) { bad = x.Message; }
            busy = false; F("Track").Visibility = Visibility.Collapsed; F("Foot").Visibility = Visibility.Visible;
            if (bad != null) { head.Text = "That didn't work"; sub.Text = bad; F("Box").Visibility = Visibility.Visible; yes.Content = "Try again"; return; }
            done = true; head.Text = on ? "Flipside is ready" : "Flipside is gone"; sub.Text = on ? "You'll find it in the Start menu too." : "Thanks for trying it."; no.Visibility = on ? Visibility.Visible : Visibility.Collapsed; no.Content = "Close"; yes.Content = on ? "Open Flipside" : "Close"; yes.Focus();
        };
        w.Loaded += (o, e) => yes.Focus(); return w;
    }
}
