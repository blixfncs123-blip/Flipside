using System.Runtime.InteropServices;
using Windows.ApplicationModel;

namespace Flipside;

/// <summary>For the copy that comes from the MSIX installer. Windows keeps that one in a folder nobody can change, so it starts at sign-in and updates in its own way. Listed() is for the ordinary installer.</summary>
public static class Packed
{
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFullName(ref int length, char[] name);
    public static readonly bool On = Look();
    static bool Look() { int n = 0; return GetCurrentPackageFullName(ref n, null) == 122; } // 122: it has a name, and it's longer than nothing
    const string Id = "FlipsideStart"; // the same as in AppxManifest.xml
    public static bool AtLogin
    {
        get => Ask(async () => (await StartupTask.GetAsync(Id)).State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy);
        set => Ask(async () => { var t = await StartupTask.GetAsync(Id); if (value) await t.RequestEnableAsync(); else t.Disable(); return true; });
    }
    /// <summary>If the installer put this copy here, Windows' list of apps shows its version. Updating from inside Flipside has to change it there too.</summary>
    public static void Listed()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Flipside", true); var here = Path.GetDirectoryName(Environment.ProcessPath);
            if (k?.GetValue("InstallLocation") is string at && at.Equals(here, StringComparison.OrdinalIgnoreCase) && k.GetValue("DisplayVersion") as string != App.Version) k.SetValue("DisplayVersion", App.Version);
        }
        catch (Exception e) { Log.Write("apps list: " + e.Message); }
    }
    static bool Ask(Func<Task<bool>> f) { try { return Task.Run(f).GetAwaiter().GetResult(); } catch (Exception e) { Log.Write("start at sign-in: " + e.Message); return false; } }
}
