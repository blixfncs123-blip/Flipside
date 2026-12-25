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
        while (true)
        {
            int wait = 600; if (Config.I.CountMe && Config.I.CountAsked) try { wait = await Say(); } catch { } // no internet, or the server is busy: try again next time
            await Task.Delay(TimeSpan.FromSeconds(Test != null ? 3 : Math.Clamp(wait, 300, 86400)));
        }
    }
    static async Task<int> Say()
    {
        using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Flipside");
        using var body = new StringContent(JsonSerializer.Serialize(new { id = Id, version = Complain.Ours }), Encoding.UTF8, "application/json"); await body.LoadIntoBufferAsync();
        using var r = await h.PostAsync((Test ?? Complain.Home) + "/on", body); if (!r.IsSuccessStatusCode) return 600; using var j = JsonDocument.Parse(await r.Content.ReadAsStringAsync()); return j.RootElement.GetProperty("again").GetInt32();
    }
}

public partial class SettingsWindow
{
    void Counting() => Section("Counting", Row("Count me", "Shows the person who makes Flipside that one more copy is on, and which version. It never says who you are.", Toggle(Config.I.CountMe && Config.I.CountAsked, v => { Config.I.CountMe = v; Config.I.CountAsked = true; Config.Save(); })));
}
