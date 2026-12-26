using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Controls;

namespace Flipside;

/// <summary>Lets whoever makes Flipside see how many copies are on right now. Every ten minutes it sends a random code, made new each time Flipside starts, and the version. Nothing else, and nothing at all until the person has said yes in the setup. Settings, About, "Count me" switches it off.</summary>
public static class Online
{
    static readonly string Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
    static readonly string Test = int.TryParse(Environment.GetEnvironmentVariable("FLIPSIDE_COUNT_TEST"), out var port) ? "http://127.0.0.1:" + port : null; // for testing: a server on this PC
    public static bool Skip; // the maker's own copy doesn't count itself

    public static void Start() { if (!Skip && Complain.Home.Length > 0) Task.Run(Loop); }
    static async Task Loop()
    {
        await Task.Delay(Test != null ? 500 : 20_000);
        long next = 0;
        while (true)
        {
            bool on = Config.I.CountMe && Config.I.CountAsked; long left = next - Environment.TickCount64;
            if (on && left <= 0)
            {
                int wait = 600; try { wait = await Say(); } catch { } // no internet, or the server is busy: try again next time
                left = Test != null ? 3000 : Math.Clamp(wait, 300, 86400) * 1000L; next = Environment.TickCount64 + left;
            }
            await yes.WaitAsync(on ? TimeSpan.FromMilliseconds(left) : Timeout.InfiniteTimeSpan); // after a no it sleeps until they change their mind
        }
    }
    static readonly SemaphoreSlim yes = new(0);
    /// <summary>They have just said yes, so they count from now on, not from the next round.</summary>
    public static void Answered() { if (Config.I.CountMe && yes.CurrentCount == 0) yes.Release(); }
    static async Task<int> Say()
    {
        using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Flipside");
        using var body = new StringContent(JsonSerializer.Serialize(new { id = Id, version = Complain.Ours }), Encoding.UTF8, "application/json"); await body.LoadIntoBufferAsync();
        using var r = await h.PostAsync((Test ?? Complain.Home) + "/on", body); if (!r.IsSuccessStatusCode) return 600; using var j = JsonDocument.Parse(await r.Content.ReadAsStringAsync()); return j.RootElement.GetProperty("again").GetInt32();
    }
}

public partial class SettingsWindow
{
    void Counting() => Section("Counting", Row("Count me", "Shows the person who makes Flipside that one more copy is on, and which version. It never says who you are.", Toggle(Config.I.CountMe && Config.I.CountAsked, v => { Config.I.CountMe = v; Config.I.CountAsked = true; Config.Save(); Online.Answered(); })));
}
