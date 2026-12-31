namespace Flipside;

/// <summary>An app somebody asked Flipside to leave alone. A Store app is known by its id, anything else by the name of its file, as folders often change with every update.</summary>
public class LeftApp { public string Name { get; set; } public string Key { get; set; } }

/// <summary>Apps in this list keep their own window buttons, get no window animation and are never asked for a picture. They still show up in the dock.</summary>
public static class Alone
{
    static string KeyOf(string exe, string aumid) => aumid != null && aumid.Contains('!') ? aumid : exe == null ? null : Path.GetFileName(exe);
    static bool Listed(string key) => key != null && Config.I.LeaveAlone.Any(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase));
    public static bool Has(IntPtr h) { if (Config.I.LeaveAlone.Count == 0 || h == 0) return false; var (exe, id) = Apps.Identify(h); return Listed(KeyOf(exe, id)); }
    /// <summary>The open apps that could be added, by name.</summary>
    public static List<LeftApp> Open()
    {
        var l = new List<LeftApp>(); foreach (var i in Apps.All.ToArray()) if (i.Kind == Kind.App && i.Wins.Count > 0 && KeyOf(i.Exe, i.Aumid) is { } k && !Listed(k) && !l.Any(a => string.Equals(a.Key, k, StringComparison.OrdinalIgnoreCase))) l.Add(new LeftApp { Name = i.Name, Key = k });
        return l.OrderBy(a => a.Name).ToList();
    }
    // the list is swapped for a new one instead of changed, because other threads read it
    public static void Add(LeftApp a) { if (Listed(a.Key)) return; Config.I.LeaveAlone = Config.I.LeaveAlone.Append(a).ToList(); Config.Changed(); }
    public static void Remove(LeftApp a) { Config.I.LeaveAlone = Config.I.LeaveAlone.Where(x => x != a).ToList(); Config.Changed(); }
}
