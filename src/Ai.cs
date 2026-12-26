using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models.Beta.Messages;

namespace Flipside;

/// <summary>One choice in the "Choose your AI" list. Hand means the question opens in that AI's own app or website.</summary>
public record AiKind(string Id, string Name, string Sub, bool Hand, bool Key, string Link, string LinkText, params (string id, string name)[] Models);

/// <summary>Something went wrong that the person can read and act on.</summary>
public class AiProblem : Exception { public AiProblem(string m) : base(m) { } }

/// <summary>Talks to whichever AI was picked. Nothing leaves the PC until a question is sent, and it only goes to that AI.</summary>
public static class Ai
{
    public static readonly AiKind[] All =
    {
        new("claude-app", "Claude app", "Free, no key. Opens your question in the Claude app or website.", true, false, null, null),
        new("chatgpt-web", "ChatGPT website", "Free, no key. Opens your question in your browser.", true, false, null, null),
        new("ollama", "Ollama", "Free, no key. Runs on your own PC, so nothing leaves it.", false, false, "https://ollama.com/download", "Get Ollama"),
        new("gemini", "Gemini", "Needs a key. Google has a free tier, and may use what you type there to improve its products.", false, true, "https://aistudio.google.com/apikey", "Get a key", ("gemini-3.8-flash", "3.8 Flash"), ("gemini-3.5-flash-lite", "3.5 Flash-Lite, lightest")),
        new("claude", "Claude", "Needs an API key. You pay Anthropic for what you use.", false, true, "https://platform.claude.com/settings/keys", "Get a key", ("claude-opus-5-6", "Opus 5.6, smartest"), ("claude-sonnet-5-6", "Sonnet 5.6"), ("claude-haiku-5-5", "Haiku 5.5, cheapest")),
        new("openai", "ChatGPT", "Needs an API key. You pay OpenAI for what you use.", false, true, "https://platform.openai.com/api-keys", "Get a key", ("gpt-6.2-sol", "GPT-6.2 Sol, smartest"), ("gpt-6.1-terra", "GPT-6.1 Terra"), ("gpt-6-luna", "GPT-6 Luna, cheapest")),
    };
    public static AiKind Now => Film.On ? Film.Assistant : All.FirstOrDefault(k => k.Id == Config.I.Ai);
    public static bool Ready(AiKind k) => k != null && (!k.Key || TestHost != null || Keys.Has(k.Id));
    public static string Model(AiKind k) { Config.I.AiModels.TryGetValue(k.Id, out var m); return k.Models.Length == 0 ? m : k.Models.Any(x => x.id == m) ? m : k.Models[0].id; }
    public static void Pick(string id) { Config.I.Ai = id; Config.Save(); Ui.Post(App.RedrawAll); }

    // ---------- questions that open somewhere else ----------

    /// <summary>Asks Windows, because an app from the Store isn't listed the old way.</summary>
    static bool HasClaudeApp { get { try { return Windows.System.Launcher.QueryUriSupportAsync(new Uri("claude://claude.ai/new"), Windows.System.LaunchQuerySupportType.Uri).AsTask() is var t && t.Wait(2000) && t.Result == Windows.System.LaunchQuerySupportStatus.Available; } catch (Exception e) { Log.Write("looking for the Claude app: " + e.GetType().Name); return false; } } }
    public static string Link(string id, string q)
    {
        if (id == "claude-app" && HasClaudeApp) return "claude://claude.ai/new?q=" + Uri.EscapeDataString(Cut(q, 13000));
        return (id == "claude-app" ? "https://claude.ai/new?q=" : "https://chatgpt.com/?q=") + Uri.EscapeDataString(Cut(q, 4000));
    }
    static string Cut(string s, int n) => s.Length <= n ? s : s[..(char.IsHighSurrogate(s[n - 1]) ? n - 1 : n)];
    public static void HandOver(string id, string q) => Task.Run(() => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Link(id, q)) { UseShellExecute = true }); } catch (Exception e) { Log.Write("couldn't open " + id + ": " + e.GetType().Name); } });

    // ---------- questions answered in the panel ----------

    static string Rules => "You are the assistant in Flipside, a small chat panel on a Windows desktop. Answer directly and keep it short unless you're asked for more. Use plain text with light Markdown only: bold, bullet lists and code blocks. No tables and no LaTeX. You can't see the screen, open files or control the computer. Today is " + DateTime.Now.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ".";
    static readonly HttpClient web = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10), AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
    const string Local = "http://127.0.0.1:11434";
    /// <summary>Only the self-check changes this, and it never uses a saved key.</summary>
    internal static string TestHost;

    /// <summary>Streams the answer piece by piece. Throws AiProblem with a plain message when it can't.</summary>
    public static IAsyncEnumerable<string> Ask(AiKind k, string model, List<(bool me, string text)> talk, CancellationToken stop) => Ask(k, model, talk, !k.Key ? null : TestHost != null ? "made-up-key" : Keys.Get(k.Id), stop);
    internal static IAsyncEnumerable<string> Ask(AiKind k, string model, List<(bool me, string text)> talk, string key, CancellationToken stop)
    {
        if (k.Key && string.IsNullOrEmpty(key)) throw new AiProblem($"{k.Name} needs a key first. Add one in Settings, AI.");
        return k.Id switch
        {
            "claude" => Claude(model, talk, key, stop),
            "openai" => OpenAi(model, talk, key, stop),
            "gemini" => Chat(k, (TestHost ?? "https://generativelanguage.googleapis.com") + "/v1beta/openai/chat/completions", model, talk, key, stop),
            _ => Chat(k, Local + "/v1/chat/completions", model ?? throw new AiProblem("Ollama has no models yet. Open Ollama and download one first."), talk, null, stop),
        };
    }

    static async IAsyncEnumerable<string> Claude(string model, List<(bool me, string text)> talk, string key, [EnumeratorCancellation] CancellationToken stop)
    {
        // both set here, so nothing else on the PC can change where the key goes
        var client = new AnthropicClient { ApiKey = key, AuthToken = null, BaseUrl = TestHost ?? "https://api.anthropic.com" };
        var ask = new MessageCreateParams
        {
            Model = model, MaxTokens = 16000, System = Rules, OutputConfig = new BetaOutputConfig { Effort = Effort.Low },
            Messages = talk.Select(t => t.me ? (BetaMessageParam)new BetaUserMessageParam { Content = t.text } : new BetaAssistantMessageParam { Content = t.text }).ToList()
        };
        // if this model declines something harmless by mistake, Anthropic lets another Claude model answer instead
        if (!model.Contains("haiku")) ask = ask with { Betas = ["server-side-fallback-2026-07-01"], Fallbacks = new Default() };
        var whole = new BetaMessageContentAggregator(); var parts = client.Beta.Messages.CreateStreaming(ask, stop).CollectAsync(whole).GetAsyncEnumerator(stop);
        try
        {
            while (true)
            {
                string piece = null;
                try { if (!await parts.MoveNextAsync()) break; if (parts.Current.TryPickContentBlockDelta(out var d) && d.Delta.TryPickText(out var t)) piece = t.Text; }
                catch (AnthropicUnauthorizedException) { throw Bad("Claude", 401, ""); }
                catch (AnthropicForbiddenException) { throw Bad("Claude", 403, ""); }
                catch (AnthropicNotFoundException) { throw Bad("Claude", 404, ""); }
                catch (AnthropicRateLimitException) { throw Bad("Claude", 429, ""); }
                catch (AnthropicApiException e) { throw Bad("Claude", (int)e.StatusCode, e.Message); }
                catch (AnthropicIOException) { throw Offline("Claude"); }
                catch (AnthropicInvalidDataException) { throw Dropped; }
                catch (AnthropicServiceException e) { throw Bad("Claude", 500, e.Message); }
                catch (TaskCanceledException) when (!stop.IsCancellationRequested) { throw new AiProblem("Claude took too long to answer. Try again."); }
                if (!string.IsNullOrEmpty(piece)) yield return piece;
            }
        }
        finally { await parts.DisposeAsync(); }
        BetaMessage end; try { end = whole.Message(); } catch (AnthropicInvalidDataException) { throw Dropped; }
        if (end.StopReason == "refusal") throw new AiProblem("Claude can't help with that one."); if (end.StopReason == "max_tokens") yield return "\n\n(That answer hit the length limit.)";
    }

    static async IAsyncEnumerable<string> OpenAi(string model, List<(bool me, string text)> talk, string key, [EnumeratorCancellation] CancellationToken stop)
    {
        var body = new { model, stream = true, store = false, instructions = Rules, input = talk.Select(t => new { role = t.me ? "user" : "assistant", content = t.text }) }; bool done = false;
        await foreach (var e in Events("ChatGPT", (TestHost ?? "https://api.openai.com") + "/v1/responses", body, key, 90, stop))
        {
            switch (Str(e, "type"))
            {
                case "response.output_text.delta" or "response.refusal.delta": yield return Str(e, "delta"); break;
                case "response.completed": done = true; break;
                case "response.incomplete": done = true; yield return "\n\n(That answer was cut short.)"; break;
                case "response.failed": throw Bad("ChatGPT", 500, e.GetRawText());
                case "error": throw Bad("ChatGPT", 500, e.GetRawText());
            }
        }
        if (!done) throw Dropped;
    }

    static async IAsyncEnumerable<string> Chat(AiKind k, string url, string model, List<(bool me, string text)> talk, string key, [EnumeratorCancellation] CancellationToken stop)
    {
        var body = new { model, stream = true, messages = talk.Select(t => new { role = t.me ? "user" : "assistant", content = t.text }).Prepend(new { role = "system", content = Rules }) }; bool any = false, done = false;
        await foreach (var e in Events(k.Name, url, body, key, key == null ? 300 : 90, stop)) // a model on this PC can take a while to load
        {
            if (e.ValueKind == JsonValueKind.Undefined) { done = true; break; }
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("error", out _)) throw Bad(k.Name, 500, e.GetRawText());
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("choices", out var c) || c.ValueKind != JsonValueKind.Array || c.GetArrayLength() == 0) continue;
            var why = Str(c[0], "finish_reason"); if (why != null) done = true; if (!c[0].TryGetProperty("delta", out var d)) continue;
            var s = Str(d, "content"); if (!string.IsNullOrEmpty(s)) { any = true; yield return s; } if (why == "length") yield return "\n\n(That answer hit the length limit.)";
        }
        if (!done) throw Dropped; if (!any) throw new AiProblem($"{k.Name} sent back an empty answer. Try asking another way.");
    }

    static string Str(JsonElement e, string n) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>Sends the question and reads the answer as it is written.</summary>
    static async IAsyncEnumerable<JsonElement> Events(string who, string url, object body, string key, int patience, [EnumeratorCancellation] CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop); limit.CancelAfter(patience * 1000);
        using var q = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") }; if (key != null) q.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        HttpResponseMessage r;
        try { r = await web.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, limit.Token); }
        catch (HttpRequestException) { throw Offline(who); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new AiProblem($"{who} took too long to answer. Try again."); }
        using (r)
        {
            if (!r.IsSuccessStatusCode) { string why = ""; try { why = await r.Content.ReadAsStringAsync(limit.Token); } catch { } throw Bad(who, (int)r.StatusCode, why); }
            using var lines = new StreamReader(await r.Content.ReadAsStreamAsync(limit.Token), Encoding.UTF8);
            while (true)
            {
                string l; limit.CancelAfter(patience * 1000);
                try { l = await lines.ReadLineAsync(limit.Token); }
                catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new AiProblem($"{who} stopped answering. Try again."); }
                catch (IOException) { throw Dropped; }
                if (l == null) yield break; if (!l.StartsWith("data:")) continue; l = l[5..].Trim(); if (l == "[DONE]") { yield return default; yield break; } // an empty one marks a proper ending
                 if (l.Length == 0) continue;
                JsonElement e; try { using var d = JsonDocument.Parse(l); e = d.RootElement.Clone(); } catch (JsonException) { continue; }
                yield return e;
            }
        }
    }

    static AiProblem Dropped => new("The connection dropped before the answer finished. Try again.");
    static AiProblem Offline(string who) => new(who == "Ollama" ? "Ollama isn't running. Open it, then ask again." : $"Couldn't reach {who}. Check your internet connection.");
    static AiProblem Bad(string who, int code, string why)
    {
        why ??= ""; bool Has(string s) => why.Contains(s, StringComparison.OrdinalIgnoreCase); Log.Write($"ai: {who} answered {code}");
        if (code is 401 || Has("valid API key") || Has("API key not valid") || Has("API_KEY_INVALID") || Has("invalid_api_key")) return new($"{who} didn't accept that key. Check it in Settings, AI.");
        if (code == 402 || Has("credit balance") || Has("insufficient_quota") || Has("billing")) return new($"Your {who} account has no credit left. Add some on its website, or pick a free AI.");
        if (code == 403) return new($"{who} says this key isn't allowed to do that.");
        if (code == 404) return new(who == "Ollama" ? "Ollama doesn't have that model any more. Pick another in Settings, AI." : $"Your {who} account can't use that model. Pick another in Settings, AI.");
        if (code == 429) return new($"You've reached {who}'s limit for now. Wait a bit, then try again.");
        if (code >= 500) return new($"{who} is having trouble right now. Try again in a minute.");
        return new($"{who} couldn't answer that (error {code}).");
    }

    /// <summary>The models already downloaded in Ollama, or null when it isn't running. Ones that run in Ollama's cloud are left out, because this choice promises to stay on the PC.</summary>
    public static async Task<string[]> OllamaModels()
    {
        try
        {
            using var t = new CancellationTokenSource(2500); using var d = JsonDocument.Parse(await web.GetStringAsync(Local + "/api/tags", t.Token));
            return d.RootElement.GetProperty("models").EnumerateArray().Where(m => !m.TryGetProperty("remote_host", out _)).Select(m => Str(m, "name")).Where(n => n != null && !n.Contains("cloud", StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        catch { return null; }
    }

    /// <summary>"Flipside.exe --aicheck folder http://127.0.0.1:port" runs each connection against a pretend server with a made-up key and writes down what came back.</summary>
    public static int Check(string[] a)
    {
        var said = new StringBuilder(); if (a.Length > 2) { if (!new Uri(a[2]).IsLoopback) return 2; TestHost = a[2]; }
        foreach (var k in All.Where(x => x.Key)) foreach (var m in k.Models)
        {
            said.Append(k.Id + " " + m.id + ": ");
            try { Task.Run(async () => { await foreach (var p in Ask(k, m.id, new() { (true, "Say hello"), (false, "Hello"), (true, "Again") }, "made-up-key", default)) said.Append("[" + p + "]"); }).Wait(); } catch (AggregateException e) { said.Append(e.InnerException is AiProblem ? "PROBLEM " + e.InnerException.Message : "CRASH " + e.InnerException); }
            said.AppendLine();
        }
        File.WriteAllText(Path.Combine(a[1], "aicheck.txt"), said.ToString()); return 0;
    }
}

/// <summary>API keys, locked with Windows' own encryption so only this Windows account on this PC can read them.</summary>
public static class Keys
{
    static readonly string At = Path.Combine(Config.Dir, "ai-keys.dat"); static readonly byte[] salt = Encoding.UTF8.GetBytes("Flipside AI keys"); static readonly object L = new(); static Dictionary<string, string> all;
    static Dictionary<string, string> Read() { if (all != null) return all; try { all = File.Exists(At) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(At)) : null; } catch (Exception e) { Log.Write("keys unreadable: " + e.GetType().Name); } return all ??= new(); }
    public static bool Has(string id) { lock (L) return Read().ContainsKey(id); }
    public static string Get(string id) { lock (L) try { return Read().TryGetValue(id, out var s) ? Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), salt, DataProtectionScope.CurrentUser)) : null; } catch (Exception e) { Log.Write("key for " + id + " can't be opened on this PC: " + e.GetType().Name); return null; } }
    public static void Set(string id, string key)
    {
        lock (L) { var d = Read(); if (string.IsNullOrWhiteSpace(key)) d.Remove(id); else d[id] = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), salt, DataProtectionScope.CurrentUser)); if (d.Count == 0) { File.Delete(At); return; } File.WriteAllText(At + ".tmp", JsonSerializer.Serialize(d)); File.Move(At + ".tmp", At, true); }
    }
}
