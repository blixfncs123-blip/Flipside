using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Flipside;

/// <summary>
/// Looks on Flipside's GitHub page for a newer version, and swaps the program for it when you say so.
/// The download is checked against the fingerprint GitHub gives for it before anything is replaced.
/// </summary>
public static class Update
{
#if UPDATETEST
    const string Api = "http://127.0.0.1:8765/latest.json", Files = "http://127.0.0.1:8765/";
#else
    const string Api = "https://api.github.com/repos/blixfncs123-blip/Flipside/releases?per_page=10", Files = "https://github.com/blixfncs123-blip/Flipside/releases/download/";
#endif
    public const string Page = "https://github.com/blixfncs123-blip/Flipside/releases";
    public enum Step { Idle, Looking, Newest, Ready, Loading, Swapping, Failed }
    public sealed record Release(string Name, string Url, string Sha, long Size, bool Beta);
    public static volatile Step Now; public static volatile Release Found; public static volatile int Percent; static volatile string problem;
    static readonly string Exe = Environment.ProcessPath, Old = Exe + ".old", New = Exe + ".new";
    /// <summary>Only the one-file download can replace itself.</summary>
    static bool OneFile => !File.Exists(Path.Combine(AppContext.BaseDirectory, "Flipside.dll"));

    public static string Words => Now switch
    {
        Step.Looking => "Looking…", Step.Newest => "You have the newest version.", Step.Ready => Found.Name + " is ready. " + (Found.Beta ? "It's a beta, so it might have a few bugs." : "Your settings stay as they are."),
        Step.Loading => $"Downloading {Found.Name}… {Percent}%", Step.Swapping => "Restarting…", Step.Failed => problem, _ => "See if there's a newer Flipside."
    };
    public static string Button => Now switch { Step.Ready => "Update", Step.Looking or Step.Loading or Step.Swapping => null, _ => "Check" };
    public static void Press() { if (Now == Step.Ready) Go(); else if (Button != null) Task.Run(() => Look(false)); }

    public static bool JustDone; // this is the first start after an update
    public static void Start()
    {
        if (JustDone && Config.I.Welcomed) Ui.After(1500, () => App.UpdateCard.Welcome());
        Ui.After(30_000, Quiet); Ui.Every(24 * 3600_000, Quiet);
        Ui.After(15_000, () => Task.Run(CleanUp));
    }
    public static void Quiet() { if (!Config.I.LookForUpdates) return; if (Now == Step.Ready) { if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > Config.I.UpdateLater) App.UpdateCard.Offer(); } else if (Now is Step.Idle or Step.Newest or Step.Failed) Task.Run(() => Look(true)); }

    /// <summary>
    /// Clears away what earlier versions left behind: the old program, a half-finished download, and the helper files Windows unpacks for each version.
    /// Only ever touches Flipside's own leftovers. The old program is kept until the new one has clearly started.
    /// </summary>
    static void CleanUp()
    {
        if (!OneFile) return; int n = 0; foreach (var f in new[] { Old, New }) try { if (File.Exists(f) && Now is not (Step.Loading or Step.Swapping)) { File.Delete(f); n++; } } catch { }
        try
        {
            var root = Path.Combine(Path.GetTempPath(), ".net", "Flipside"); string mine = null; using var p = Process.GetCurrentProcess();
            foreach (ProcessModule m in p.Modules) if (m.FileName.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) mine = Path.GetDirectoryName(m.FileName);
            if (mine != null) foreach (var d in Directory.GetDirectories(root)) if (!d.Equals(mine, StringComparison.OrdinalIgnoreCase)) try { Directory.Delete(d, true); n++; } catch { }
        }
        catch (Exception e) { Log.Write("cleaning up: " + e.Message); }
        if (n > 0) Log.Write($"cleaned up {n} leftovers");
    }
    static Version Tidy_(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
    /// <summary>"v1.1.0" is 1.1.0, and "v1.01-beta" is 1.0.1, the way Flipside's own names are written.</summary>
    static Version Number(string tag)
    {
        var p = tag.TrimStart('v').Split('-')[0].Split('.'); if (p.Length == 2 && p[1].Length == 2 && p[1][0] == '0') p = new[] { p[0], "0", p[1][1..] };
        return Version.TryParse(string.Join('.', p), out var v) ? Tidy_(v) : null;
    }

    static HttpClient Web() { var h = new HttpClient { Timeout = TimeSpan.FromMinutes(30) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Flipside"); return h; }
    static async Task Look(bool quiet)
    {
        Now = Step.Looking;
        try
        {
            using var h = Web(); using var stop = new CancellationTokenSource(15_000); using var j = JsonDocument.Parse(await h.GetStringAsync(Api, stop.Token));
            var mine = Tidy_(typeof(App).Assembly.GetName().Version); Version best = null; Release found = null;
            foreach (var r in j.RootElement.EnumerateArray())
            {
                if (r.GetProperty("draft").GetBoolean() || Number(r.GetProperty("tag_name").GetString()) is not { } v || v <= mine || best != null && v <= best) continue; bool beta = r.GetProperty("prerelease").GetBoolean(); var name = r.GetProperty("name").GetString();
                foreach (var a in r.GetProperty("assets").EnumerateArray()) if (a.GetProperty("name").GetString() == "Flipside.exe")
                    {
                        string url = a.GetProperty("browser_download_url").GetString(), sha = a.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : ""; if (!url.StartsWith(Files) || !sha.StartsWith("sha256:")) continue;
                        best = v; found = new Release(string.IsNullOrWhiteSpace(name) || name.Length > 30 ? "A new version" : name, url, sha[7..], a.GetProperty("size").GetInt64(), beta);
                    }
            }
            Found = found; Now = found == null ? Step.Newest : Step.Ready; if (found == null) return; Log.Write("update: " + found.Name);
            if (quiet && DateTimeOffset.UtcNow.ToUnixTimeSeconds() > Config.I.UpdateLater) Ui.Post(() => App.UpdateCard.Offer());
        }
        catch (Exception e) { Log.Write("update check: " + e.Message); problem = "Couldn't reach GitHub. Try again later."; Now = quiet ? Step.Idle : Step.Failed; }
    }

    static void Go()
    {
        if (!OneFile) { N.Open(Page); return; } // built from the code, so there's no single file to swap
        Now = Step.Loading; Percent = 0; Task.Run(async () =>
        {
            var f = Found; try
            {
                using (var h = Web())
                using (var r = await h.GetAsync(f.Url, HttpCompletionOption.ResponseHeadersRead))
                {
                    r.EnsureSuccessStatusCode(); using var from = await r.Content.ReadAsStreamAsync(); using var to = File.Create(New); using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); var b = new byte[1 << 17]; long done = 0;
                    while (true) { using var slow = new CancellationTokenSource(60_000); int n = await from.ReadAsync(b, slow.Token); if (n == 0) break; done += n; if (done > f.Size) break; to.Write(b, 0, n); sum.AppendData(b, 0, n); Percent = (int)(done * 100 / Math.Max(1, f.Size)); }
                    if (done != f.Size || !Convert.ToHexString(sum.GetHashAndReset()).Equals(f.Sha, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the download doesn't match");
                }
                Now = Step.Swapping; await Task.Delay(1300); File.Delete(Old); File.Move(Exe, Old); try { File.Move(New, Exe); } catch { File.Move(Old, Exe); throw; }
                Log.Write("update: changing to " + f.Name); Ui.Post(() => App.Restart($"--updated {Environment.ProcessId}"));
            }
            catch (Exception e)
            {
                Log.Write("update: " + e.Message); try { File.Delete(New); } catch { }
                problem = e is UnauthorizedAccessException ? "Flipside can't change files in its folder. Get the new version from GitHub instead." : e is InvalidDataException ? "The download came through damaged, so nothing was changed. Try again." : "The download stopped, so nothing was changed. Try again."; Now = Step.Failed;
            }
        });
    }
    /// <summary>The new version's first moments: wait until the old one has put everything back and gone.</summary>
    public static void Arrive(string pid)
    {
        JustDone = true;
        try { using var p = Process.GetProcessById(int.Parse(pid)); p.WaitForExit(15_000); } catch { }
        for (int i = 0; i < 50; i++) try { using var f = File.Open(Old, FileMode.Open, FileAccess.ReadWrite, FileShare.None); break; } catch (FileNotFoundException) { break; } catch { Thread.Sleep(100); }
    }
}
