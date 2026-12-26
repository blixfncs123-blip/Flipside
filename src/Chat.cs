using System.Numerics;
using System.Text;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace Flipside;

/// <summary>The AI chat that drops down from the top bar. Conversations are only kept in memory, never saved.</summary>
public class Chat : Surface
{
    const float WW = 430, M = 34, Head = 46, Top = 40; static readonly float MaxH = Math.Min(620, Gpu.Displays.Min(d => d.Mon.H / d.Scale) - Top - 130);
    protected override bool TakesFocus => true;
    class Block { public IDWriteTextLayout L; public float Y, H; public bool Code; public string Raw; public int Id; }
    class Msg { public bool Me, Done; public readonly StringBuilder Text = new(); public string Note; public List<Block> Blocks; public int Laid = -1; public float H; }
    readonly List<Msg> talk = new(); bool picking, pinned; int pick; CancellationTokenSource stop; string copied;
    string q = ""; int caret, anchor; long blink; bool blinking; float inTop;
    readonly Spring open = new(0, 380, 30), height = new(Head, 420, 38), scr = new(0, 420, 42); bool stick = true;

    public Chat() : base("Flipside Chat", Gpu.Mon.L, Gpu.Mon.T + (int)((Top - M) * Gpu.Scale), (int)((WW + M * 2) * Gpu.Scale), (int)((MaxH + M * 2) * Gpu.Scale)) { }
    protected override bool ClosesSoftly => true; protected override bool Closed => open.V < .03f;
    protected override void BeginClose() { (open.K, open.D) = (900, 60); open.To = 0; }
    bool Busy => stop != null;

    /// <summary>Opens under the top bar, with its right edge near this spot.</summary>
    public void Toggle(int right, Display on = null)
    {
        on ??= Gpu.Main; if (Visible) { bool same = on == D; Hide(); if (same) return; }
        App.ClosePopovers(); App.Preview.Hide(); if (OnScreen) HideNow(); D = on; int w = (int)((WW + M * 2) * S), px = Math.Clamp(right - (int)((WW + M) * S), D.Mon.L - (int)((M - 10) * S), D.Mon.R - w + (int)((M - 10) * S) - Dock.Taken(D, 2)); Place(px, D.Mon.T + (int)((Top - M) * S), w, (int)((MaxH + M * 2) * S));
        picking = Ai.Now == null; pick = Math.Max(0, Array.IndexOf(Ai.All, Ai.Now)); (open.K, open.D) = (520, 40); open.Snap(0); open.To = 1; blink = Clock.Now; first = true; Show(); App.OpenedAt = Clock.Now; if (Ai.Now?.Id == "ollama") FindLocal();
    }
    bool first;
    static void FindLocal() => Task.Run(async () => { var l = await Ai.OllamaModels(); if (l is { Length: > 0 }) Ui.Post(() => UseLocal(l)); });
    static string UseLocal(string[] l) { Config.I.AiModels.TryGetValue("ollama", out var m); if (m == null || !l.Contains(m)) { Config.I.AiModels["ollama"] = m = l[0]; Config.Save(); } App.Chat.Dirty = true; return m; }

    // ---------- asking ----------

    /// <summary>Starts again with nothing said, so one AI never gets to see what was said to another.</summary>
    public void Fresh() { stop?.Cancel(); stop = null; foreach (var m in talk) Free(m); talk.Clear(); stick = true; scr.Snap(0); Dirty = true; }
    public void Choose(string id) { if (Config.I.Ai != id) Fresh(); Ai.Pick(id); picking = false; Dirty = true; if (id == "ollama") FindLocal(); }

    void Send()
    {
        var k = Ai.Now; var text = q.Trim(); if (text.Length == 0 || Busy || !Ai.Ready(k)) return; q = ""; caret = anchor = 0;
        if (k.Hand) { Ai.HandOver(k.Id, text); Hide(); return; }
        var me = new Msg { Me = true, Done = true }; me.Text.Append(text); talk.Add(me); Answer(k);
    }
    void Again() { if (Busy || talk.Count < 2 || !Ai.Ready(Ai.Now) || Ai.Now.Hand) return; Free(talk[^1]); talk.RemoveAt(talk.Count - 1); Answer(Ai.Now); }

    void Answer(AiKind k)
    {
        // only finished pairs are sent along, newest first until there's plenty for it to go on
        var said = new List<(bool, string)> { (true, talk[^1].Text.ToString()) }; int size = said[0].Item2.Length;
        for (int i = talk.Count - 3; i >= 0; i -= 2) { string ask = talk[i].Text.ToString(), ans = talk[i + 1].Text.ToString(); size += ask.Length + ans.Length; if (size > 60000) break; if (ans.Trim().Length > 0) said.InsertRange(0, new[] { (true, ask), (false, ans) }); }
        var m = new Msg(); talk.Add(m); stick = true; var c = stop = new CancellationTokenSource(); string model = Ai.Model(k);
        Task.Run(async () =>
        {
            string bad = null;
            try
            {
                if (k.Id == "ollama")
                {
                    var l = await Ai.OllamaModels() ?? throw new AiProblem("Ollama isn't running. Open it, then try again."); if (l.Length == 0) throw new AiProblem("Ollama has no models yet. Download one in Ollama first.");
                    if (model == null || !l.Contains(model)) { model = l[0]; Ui.Post(() => UseLocal(l)); }
                }
                await foreach (var p in Ai.Ask(k, model, said, c.Token)) { var piece = p; Ui.Post(() => { if (stop == c) { m.Text.Append(piece); Dirty = true; } }); }
            }
            catch (AiProblem e) { bad = e.Message; }
            catch (Exception) when (c.IsCancellationRequested) { }
            catch (Exception e) { bad = "Something went wrong. Try again."; Log.Write("ai: " + e.GetType().Name + " from " + k.Id); }
            Ui.Post(() => { if (stop != c) return; stop = null; m.Done = true; m.Note = bad; Dirty = true; });
        });
        Dirty = true;
    }
    void Stop() { if (!Busy) return; stop.Cancel(); stop = null; talk[^1].Done = true; talk[^1].Note = "Stopped."; Dirty = true; }

    // ---------- keyboard ----------

    protected override bool Message(uint m, IntPtr w, IntPtr l, ref IntPtr r)
    {
        switch (m)
        {
            case 0x06: if (((long)w & 0xFFFF) == 0 && Visible && !pinned && !App.Hold && Clock.Now - App.OpenedAt > 250) Hide(); return false;
            case 0x10: Hide(); return true; // Alt+F4 closes the panel, not the window behind it for good
            case 0x100 or 0x102 or 0x104 when !Visible: return true;
            case 0x102: char c = (char)w; if (c >= ' ' && c != 127 && !picking && CanType) Type(c.ToString()); return true;
            case 0x100 when (int)w == 0x1B && ((long)l & 0x40000000) != 0: return true;
            case 0x100: Key((int)w); return true;
            case 0x7B: return true;
        }
        return false;
    }
    bool CanType => Ai.Ready(Ai.Now);
    void Type(string s) { Cut(); if (q.Length + s.Length > 40000) s = s[..Math.Max(0, 40000 - q.Length)]; q = q.Insert(caret, s); caret = anchor = caret + s.Length; Typed(); }
    void Cut() { if (caret == anchor) return; int a = Math.Min(caret, anchor), b = Math.Max(caret, anchor); q = q.Remove(a, b - a); caret = anchor = a; }
    void Typed() { blink = Clock.Now; Dirty = true; }
    int Step(int at, int d) { at = Math.Clamp(at + d, 0, q.Length); if (at > 0 && at < q.Length && char.IsLowSurrogate(q[at])) at = Math.Clamp(at + d, 0, q.Length); return at; } // an emoji is two letters long
    int Word(int at, int d) { if (d < 0) { while (at > 0 && char.IsWhiteSpace(q[at - 1])) at--; while (at > 0 && !char.IsWhiteSpace(q[at - 1])) at--; } else { while (at < q.Length && !char.IsWhiteSpace(q[at])) at++; while (at < q.Length && char.IsWhiteSpace(q[at])) at++; } return at; }
    void Key(int k)
    {
        bool ctrl = N.GetKeyState(0x11) < 0, shift = N.GetKeyState(0x10) < 0; blink = Clock.Now; Dirty = true;
        if (k == 0x1B) { if (App.Popup.Visible) App.ClosePopovers(); else if (picking && Ai.Now != null) picking = false; else if (Busy) Stop(); else Hide(); return; }
        if (picking) { if (k is 0x26 or 0x28) pick = Math.Clamp(pick + (k == 0x26 ? -1 : 1), 0, Ai.All.Length - 1); else if (k == 0x0D) Choose(Ai.All[pick].Id); return; }
        if (k == 0x4E && ctrl) { Fresh(); return; }
        if (k is 0x21 or 0x22) { Scroll(k == 0x21 ? 240 : -240); return; }
        if (!CanType) { if (k == 0x0D) App.OpenSettings("AI"); return; }
        void To(int at) { caret = at; if (!shift) anchor = at; }
        switch (k)
        {
            case 0x0D: if (shift) Type("\n"); else Send(); break;
            case 0x25: if (caret != anchor && !shift && !ctrl) To(Math.Min(caret, anchor)); else To(ctrl ? Word(caret, -1) : Step(caret, -1)); break;
            case 0x27: if (caret != anchor && !shift && !ctrl) To(Math.Max(caret, anchor)); else To(ctrl ? Word(caret, 1) : Step(caret, 1)); break;
            case 0x26 or 0x28: { using var l = InLayout(q); l.HitTestTextPosition((uint)caret, false, out float cx, out float cy, out var hm); To(k == 0x26 && cy < 2 ? 0 : k == 0x28 && cy + hm.Height > l.Metrics.Height - 2 ? q.Length : At_(l, cx, cy + hm.Height * (k == 0x26 ? -.5f : 1.5f))); break; }
            case 0x24: To(ctrl || caret == 0 ? 0 : q.LastIndexOf('\n', caret - 1) + 1); break; case 0x23: { int e = ctrl ? -1 : q.IndexOf('\n', caret); To(e < 0 ? q.Length : e); break; }
            case 0x08: if (caret == anchor) anchor = ctrl ? Word(caret, -1) : Step(caret, -1); Cut(); break;
            case 0x2E: if (caret == anchor) anchor = ctrl ? Word(caret, 1) : Step(caret, 1); Cut(); break;
            case 0x41 when ctrl: anchor = 0; caret = q.Length; break;
            case 0x43 or 0x58 when ctrl: if (caret != anchor) { Clip(q[Math.Min(caret, anchor)..Math.Max(caret, anchor)]); if (k == 0x58) Cut(); } break;
            case 0x56 when ctrl: try { var t = System.Windows.Clipboard.GetText(); if (!string.IsNullOrEmpty(t)) Type(t.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\0", "")); } catch { } break;
        }
    }
    static bool Clip(string s) { try { System.Windows.Clipboard.SetText(s); return true; } catch (Exception e) { Log.Write("clipboard: " + e.Message); return false; } }
    void Copy(string id, string s) { if (!Clip(s)) return; copied = id; Dirty = true; Ui.After(1400, () => { if (copied == id) { copied = null; Dirty = true; } }); }

    // ---------- laying out text ----------

    static readonly Dictionary<(float, int, bool), IDWriteTextFormat> forms = new();
    static IDWriteTextLayout Lay(string s, float size, float w, int weight = 400, bool mono = false)
    {
        if (!forms.TryGetValue((size, weight, mono), out var f)) { f = Gpu.DW.CreateTextFormat(mono ? Win.Code : Win.Text, (FontWeight)weight, Vortice.DirectWrite.FontStyle.Normal, size); f.WordWrapping = WordWrapping.EmergencyBreak; forms[(size, weight, mono)] = f; }
        return Gpu.DW.CreateTextLayout(s, f, w, 100000);
    }
    void Put(IDWriteTextLayout l, float x, float y, Color4 c) => Gpu.Dc.DrawTextLayout(new Vector2(x, y), l, Brush(c), DrawTextOptions.EnableColorFont);
    float Para(string s, float x, float y, float w, float size, Color4 c, int weight = 400) { using var l = Lay(s, size, w, weight); Put(l, x, y, c); return l.Metrics.Height; }
    const float InW = WW - 78; IDWriteTextLayout InLayout(string s) => Lay(s, 14.5f, InW);
    static int At_(IDWriteTextLayout l, float x, float y) { l.HitTestPoint(x, y, out var trail, out _, out var hm); return (int)(hm.TextPosition + (trail ? hm.Length : 0)); }

    static void Free(Msg m) { if (m.Blocks != null) foreach (var b in m.Blocks) b.L.Dispose(); m.Blocks = null; m.Laid = -1; }
    /// <summary>Splits an answer into paragraphs and code, and turns light Markdown into bold, bullets and code letters.</summary>
    static void Arrange(Msg m)
    {
        if (m.Laid == m.Text.Length) return; Free(m); m.Laid = m.Text.Length; m.Blocks = new(); float y = 0; int id = 0; var s = m.Text.ToString();
        void Add(Block b) { b.H = b.L.Metrics.Height; if (m.Blocks.Count > 0) y += b.Code || m.Blocks[^1].Code ? 10 : 8; b.Y = y; b.Id = id++; y += b.H + (b.Code ? 20 : 0); m.Blocks.Add(b); }
        if (m.Me) { Add(new Block { L = Lay(s, 14, 292), Raw = s }); m.H = y; return; }
        var text = new List<string>(); void Flush() { while (text.Count > 0 && text[^1].Trim().Length == 0) text.RemoveAt(text.Count - 1); while (text.Count > 0 && text[0].Trim().Length == 0) text.RemoveAt(0); if (text.Count > 0) Add(new Block { L = Words(text), Raw = string.Join("\n", text) }); text.Clear(); }
        var lines = s.Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].TrimStart().StartsWith("```")) { text.Add(lines[i]); continue; }
            Flush(); int j = i + 1; while (j < lines.Length && !lines[j].TrimStart().StartsWith("```")) j++; var code = string.Join("\n", lines[(i + 1)..Math.Min(j, lines.Length)]); if (code.Length > 0) Add(new Block { L = Lay(code, 12.5f, WW - 60, 400, true), Code = true, Raw = code }); i = j;
        }
        Flush(); m.H = y;
    }
    static IDWriteTextLayout Words(List<string> lines)
    {
        var t = new StringBuilder(); var bold = new List<(int, int)>(); var mono = new List<(int, int)>(); var big = new List<(int, int)>(); var lean = new List<(int, int)>();
        foreach (var raw in lines)
        {
            if (t.Length > 0) t.Append('\n'); var l = raw; int from = t.Length, h = 0; while (h < l.Length && l[h] == '#') h++; bool head = h is > 0 and < 7 && h < l.Length && l[h] == ' '; if (head) l = l[(h + 1)..];
            var tr = l.TrimStart(); if (tr.Length > 2 && tr[0] is '-' or '*' && tr[1] == ' ') l = new string(' ', Math.Min(6, l.Length - tr.Length)) + "•  " + tr[2..];
            for (int i = 0; i < l.Length;)
            {
                if (l[i] == '`' && l.IndexOf('`', i + 1) is var e and > 0) { mono.Add((t.Length, e - i - 1)); t.Append(l, i + 1, e - i - 1); i = e + 1; }
                else if (i + 2 < l.Length && l[i] == '*' && l[i + 1] == '*' && l.IndexOf("**", i + 2, StringComparison.Ordinal) is var b and > 0) { int at = t.Length; var inner = l[(i + 2)..b].Replace("`", ""); t.Append(inner); bold.Add((at, inner.Length)); i = b + 2; }
                else if (l[i] == '*' && i + 1 < l.Length && !char.IsWhiteSpace(l[i + 1]) && (i == 0 || !char.IsLetterOrDigit(l[i - 1])) && l.IndexOf('*', i + 1) is var z and > 0 && !char.IsWhiteSpace(l[z - 1])) { lean.Add((t.Length, z - i - 1)); t.Append(l, i + 1, z - i - 1); i = z + 1; }
                else t.Append(l[i++]);
            }
            if (head) { bold.Add((from, t.Length - from)); big.Add((from, t.Length - from)); }
        }
        var o = Lay(t.ToString(), 14, WW - 40); static TextRange R((int a, int n) r) => new((uint)r.a, (uint)r.n);
        foreach (var r in bold) if (r.Item2 > 0) o.SetFontWeight(FontWeight.SemiBold, R(r)); foreach (var r in mono) if (r.Item2 > 0) { o.SetFontFamilyName(Win.Code, R(r)); o.SetFontSize(12.8f, R(r)); } foreach (var r in lean) if (r.Item2 > 0) o.SetFontStyle(Vortice.DirectWrite.FontStyle.Italic, R(r)); foreach (var r in big) if (r.Item2 > 0) o.SetFontSize(15.5f, R(r)); return o;
    }

    // ---------- drawing ----------

    static ID2D1PathGeometry star;
    /// <summary>The four-pointed star used for the AI button.</summary>
    public static void Star(Surface on, float cx, float cy, float r, Color4 c)
    {
        if (star == null)
        {
            star = Gpu.D2F.CreatePathGeometry(); using var s = star.Open(); s.BeginFigure(new Vector2(0, -1), FigureBegin.Filled); var p = new[] { new Vector2(0, -1), new Vector2(1, 0), new Vector2(0, 1), new Vector2(-1, 0), new Vector2(0, -1) };
            for (int i = 0; i < 4; i++) { var mid = (p[i] + p[i + 1]) * .10f; for (int n = 1; n <= 10; n++) { float t = n / 10f; s.AddLine(p[i] * (1 - t) * (1 - t) + mid * 2 * t * (1 - t) + p[i + 1] * t * t); } } s.EndFigure(FigureEnd.Closed); s.Close();
        }
        var old = Gpu.Dc.Transform; Gpu.Dc.Transform = Matrix3x2.CreateScale(r) * Matrix3x2.CreateTranslation(cx, cy) * old; Gpu.Dc.FillGeometry(star, on.BrushPublic(c)); Gpu.Dc.Transform = old;
    }

    static readonly int[] tints = { 0xD97757, 0x6E6E76, 0x3DB35F, 0x3B7BF0, 0xD97757, 0x6E6E76 };
    void Scroll(float d) { float to = Math.Clamp(scr.To - d, 0, far); scr.To = to; stick = to >= far - 2; Dirty = true; } float far;

    protected override void Draw(float dt)
    {
        var k = Ai.Now; if (k == null) picking = true; bool typing = !picking && CanType, needKey = !picking && !typing; var fg = Fg; var fg2 = Fg2; var soft = Theme.Light ? Black(.07f) : White(.10f);
        // how tall everything wants to be
        using var inp = typing ? InLayout(q) : null; float line = 19.3f, inText = typing ? Math.Clamp(inp.Metrics.Height, line, line * 5) : 0, foot = typing ? inText + 32 : needKey ? 108 : 0, content = 0;
        if (picking) content = Ai.All.Length * 60 + 10; else { foreach (var m in talk) { Arrange(m); content += Space(m); } if (talk.Count > 0) content += 14; }
        height.To = Math.Min(MaxH, Head + content + foot); if (first) { height.Snap(height.To); first = false; } Ease(open, dt); Ease(height, dt);
        float view = height.To - Head - foot; far = Math.Max(0, content - view); if (picking) scr.To = Math.Clamp(scr.To, 0, far); else if (stick) scr.To = far; else scr.To = Math.Min(scr.To, far); Ease(scr, dt);

        float p = open.V, x = M, y = M - (1 - p) * 10, h = height.V; A = Math.Clamp(p * 1.4f, 0, 1);
        var g = MakeGlass(x, y, WW, h, 22); g.Blur = 20; g.Corner = 2.3f; g.ShadowS = 24; g.ShadowA = .15f; g.Tint = Theme.Light ? new Color4(.97f, .97f, .98f, .74f) : new Color4(.11f, .12f, .14f, .66f); Add(g); NextLayer();
        Region(new RECT((int)((x - 6) * S), (int)((M - 6) * S), (int)((x + WW + 6) * S), (int)((M + h + 12) * S)));

        // header: which AI, which model, and the small buttons
        float bx = x + WW - 12; void Btn(string id, string sym, Action a, bool on = false) { bx -= 30; if (Hot == id || on) Fill(bx, y + 8, 30, 30, 9, soft); Sym(sym, bx + 15, y + 23, 13.5f, on ? Theme.Blue : fg2); Area(id, bx, y + 6, 30, 34, a); bx -= 2; }
        Btn("close", "\uE711", Hide); Btn("set", "\uE713", () => App.OpenSettings("AI")); Btn("pin", pinned ? "\uE841" : "\uE718", () => pinned = !pinned, pinned); if (!picking && talk.Count > 0) Btn("new", "\uE70F", Fresh);
        if (picking) { Text(k == null ? "Choose your AI" : "Switch AI", x + 18, y, 200, Head - 1, 15, fg, 600); if (k != null) { float bw = Measure("Switch AI", 15, 600) + 28; if (Hot == "back") Fill(x + 10, y + 8, bw, 30, 9, soft); Area("back", x + 10, y + 6, bw, 34, () => picking = false); } }
        else
        {
            float nw = Measure(k.Name, 15, 600); if (Hot == "who") Fill(x + 9, y + 8, nw + 34, 30, 9, soft); Text(k.Name, x + 18, y, nw + 4, Head - 1, 15, fg, 600); Sym("\uE70D", x + 18 + nw + 12, y + 24, 9, fg2); Area("who", x + 9, y + 6, nw + 34, 34, () => { picking = true; pick = Array.IndexOf(Ai.All, Ai.Now); scr.Snap(0); });
            var id = Ai.Model(k); var name = k.Models.FirstOrDefault(m => m.id == id).name?.Split(',')[0] ?? id; float mx = x + nw + 48, mw = name == null ? 0 : Math.Min(Measure(name, 12.5f), bx - mx - 20);
            if (mw > 20) { if (Hot == "model") Fill(mx - 8, y + 10, mw + 16, 26, 8, soft); Text(name, mx, y + 1, mw + 2, Head - 1, 12.5f, fg2); Area("model", mx - 8, y + 6, mw + 16, 34, () => Models(k, mx, y)); }
        }
        if (h < Head + 8) { A = 1; return; }
        if (content > 0) Line(x + 16, y + Head, x + WW - 16, y + Head, Theme.Light ? Black(.10f) : White(.12f));

        float vt = y + Head + 1, vb = y + h - foot; var dc = Gpu.Dc;
        if (vb > vt + 1)
        {
            Area("back0", x, vt, WW, vb - vt).Wheel = Wheel; dc.PushAxisAlignedClip(new Vortice.RawRectF(x, vt, x + WW, vb), AntialiasMode.PerPrimitive);
            Hit Spot(string id, float ax, float ay, float aw, float ah, Action a) { float t = Math.Max(ay, vt), b = Math.Min(ay + ah, vb); if (b <= t) return null; var r = Area(id, ax, t, aw, b - t, a); r.Wheel = Wheel; return r; }
            if (picking) for (int i = 0; i < Ai.All.Length; i++)
                {
                    var o = Ai.All[i]; float ry = vt + 5 + i * 60 - scr.V; int n = i; if (i == pick) Fill(x + 8, ry, WW - 16, 58, 13, soft); FillPublic(x + 20, ry + 12, 34, 34, 10, Rgb(tints[i], .95f), true); if (o.Id == "ollama") Sym("\uE977", x + 37, ry + 29, 17, White()); else if (o.Hand) Sym("\uE8A7", x + 37, ry + 29, 15, White()); else Star(this, x + 37, ry + 29, 10, White());
                    using (var sub = Lay(o.Sub, 12, WW - 112)) { float th = 20 + sub.Metrics.Height, ty = ry + (58 - th) / 2 - 1; Text(o.Name, x + 66, ty, 250, 20, 14.5f, fg, 600); Put(sub, x + 66, ty + 20, fg2); } if (o == k) Sym("\uE73E", x + WW - 28, ry + 29, 12, Theme.Blue);
                    var ar = Spot("ai" + i, x + 8, ry, WW - 16, 60, () => Choose(o.Id)); if (ar != null) ar.Enter = () => pick = n;
                }
            else
            {
                float my = vt + 10 - scr.V;
                for (int i = 0; i < talk.Count; i++)
                {
                    var m = talk[i]; float mh = Space(m); if (my > vb || my + mh < vt) { my += mh; continue; }
                    if (m.Me) { var b = m.Blocks[0]; float bw = b.L.Metrics.Width; Fill(x + WW - 16 - bw - 26, my, bw + 26, m.H + 18, 16, new Color4(.04f, .46f, .98f, .92f)); Put(b.L, x + WW - 16 - bw - 13, my + 8.5f, White()); my += mh; continue; }
                    foreach (var b in m.Blocks)
                    {
                        float by = my + b.Y; if (!b.Code) { Put(b.L, x + 20, by, fg); continue; }
                        Fill(x + 18, by, WW - 36, b.H + 20, 11, Theme.Light ? Black(.06f) : Black(.28f)); Put(b.L, x + 30, by + 10, fg); var id = "code" + i + "." + b.Id; bool on = Hot == id; if (on || copied == id) Fill(x + WW - 50, by + 5, 28, 26, 7, Theme.Light ? new Color4(.9f, .9f, .92f, 1) : new Color4(.25f, .26f, .29f, 1)); Sym(copied == id ? "\uE73E" : "\uE8C8", x + WW - 36, by + 18, 12, fg2); Spot(id, x + WW - 52, by + 3, 32, 30, () => Copy(id, b.Raw));
                    }
                    float fy = my + m.H; if (m.Blocks.Count == 0 && !m.Done) { float t = Clock.Now / 1000f; for (int d = 0; d < 3; d++) Dot(x + 25 + d * 11, my + 11, 3.2f, new Color4(fg.R, fg.G, fg.B, .28f + .5f * MathF.Max(0, MathF.Sin(t * 5 - d * .8f)))); }
                    if (m.Done)
                    {
                        if (m.Note != null) { fy += m.Blocks.Count > 0 ? 8 : 0; fy += Para(m.Note, x + 20, fy, WW - 40, 13, fg2) + 8; } else fy += 4; float ax = x + 20;
                        void Pill(string id, string s, Action a) { float w = Measure(s, 12.5f, 500) + 22; Fill(ax, fy, w, 25, 8, Hot == id ? White(.22f) : soft); Text(s, ax, fy - .5f, w, 25, 12.5f, fg, 500, 1); Spot(id, ax, fy, w, 25, a); ax += w + 7; }
                        if (m.Note != null && i == talk.Count - 1) { Pill("again", "Try again", Again); if (k.Id == "ollama") Pill("get", "Get Ollama", () => N.Open(k.Link)); else if (m.Note.Contains("Settings, AI")) Pill("fix", "AI settings", () => App.OpenSettings("AI")); }
                        else if (m.Text.Length > 0) { var id = "copy" + i; if (Hot == id) Fill(x + 14, fy, 28, 24, 7, soft); Sym(copied == id ? "\uE73E" : "\uE8C8", x + 28, fy + 12, 12.5f, fg2); Spot(id, x + 12, fy, 32, 24, () => Copy(id, m.Text.ToString())); }
                    }
                    my += mh;
                }
            }
            dc.PopAxisAlignedClip();
            if (far > 0) { float bh = Math.Max(28, view * view / content), by = vt + 3 + (vb - vt - 6 - bh) * Math.Clamp(scr.V / far, 0, 1); Fill(x + WW - 7, by, 3, bh, 1.5f, new Color4(fg.R, fg.G, fg.B, .25f)); }
        }
        if (needKey)
        {
            float ky = y + h - foot; Para($"{k.Name} needs a key before it can answer here. " + (k.Id == "gemini" ? "Google gives you one free." : "Making one is free, then you pay for what you use."), x + 20, ky + 12, WW - 40, 13.5f, fg2); float ax = x + 20;
            foreach (var (id, s, a) in new (string, string, Action)[] { ("addkey", "Add key", () => App.OpenSettings("AI")), ("getkey", k.LinkText, () => N.Open(k.Link)) }) { float w = Measure(s, 13, 500) + 28; bool main = id == "addkey"; Fill(ax, ky + 64, w, 29, 9, main ? Theme.Blue : Hot == id ? White(.22f) : soft); Text(s, ax, ky + 63.5f, w, 29, 13, main ? White() : fg, 500, 1); Area(id, ax, ky + 62, w, 33, a); ax += w + 8; }
        }
        else if (typing) Box(inp, k, x, y + h - foot, inText, fg, soft);
        A = 1; if (Busy) Again_(50); else if (typing) Again_(280);
    }
    /// <summary>The typing box, with its send or stop button.</summary>
    void Box(IDWriteTextLayout l, AiKind k, float x, float y, float th, Color4 fg, Color4 soft)
    {
        Fill(x + 10, y + 2, WW - 20, th + 20, 16, soft); float tx = x + 24, ty = y + 12; l.HitTestTextPosition((uint)caret, false, out float cx, out float cy, out var hm); float ch = hm.Height > 0 ? hm.Height : 19.3f;
        if (cy < inTop) inTop = cy; if (cy + ch > inTop + th) inTop = cy + ch - th; inTop = Math.Clamp(inTop, 0, Math.Max(0, l.Metrics.Height - th));
        Gpu.Dc.PushAxisAlignedClip(new Vortice.RawRectF(tx - 3, ty - 2, tx + InW + 4, ty + th + 2), AntialiasMode.PerPrimitive);
        if (caret != anchor)
        {
            uint a = (uint)Math.Min(caret, anchor), n = (uint)Math.Abs(caret - anchor); var boxes = new HitTestMetrics[Math.Max(64, q.Count(c => c == '\n') * 2 + q.Length / 10 + 8)]; l.HitTestTextRange(a, n, tx, ty - inTop, boxes, out uint got);
            for (int i = 0; i < Math.Min(got, (uint)boxes.Length); i++) Fill(boxes[i].Left, boxes[i].Top, Math.Max(boxes[i].Width, 4), boxes[i].Height, 2, new Color4(Theme.Blue.R, Theme.Blue.G, Theme.Blue.B, .5f));
        }
        if (q.Length == 0) Text(k.Id == "claude-app" ? "Ask, and it opens in Claude" : k.Id == "chatgpt-web" ? "Ask, and it opens in ChatGPT" : $"Ask {k.Name}", tx + 1, ty - 1, InW, 21, 14.5f, new Color4(fg.R, fg.G, fg.B, .42f)); else Put(l, tx, ty - inTop, fg);
        if ((Clock.Now - blink) % 1060 < 560 || Clock.Now - blink < 400) Fill(tx + cx, ty + cy - inTop + 1, 1.8f, ch - 2, .9f, Theme.Blue); Gpu.Dc.PopAxisAlignedClip();
        var area = Area("slidetext", x + 10, y, WW - 58, th + 24); area.Wheel = Wheel; area.Drag = (mx, my) => { using var t = InLayout(q); caret = Math.Clamp(At_(t, mx - tx, my - ty + inTop), 0, q.Length); if (!dragging) anchor = caret; blink = Clock.Now; };
        float bx = x + WW - 31, by = y + th + 2; bool can = Busy || q.Trim().Length > 0; Dot(bx, by, 13, can ? Theme.Blue : soft); if (Busy) Fill(bx - 4.5f, by - 4.5f, 9, 9, 2, White()); else Sym(k.Hand ? "\uE8A7" : "\uE74A", bx, by, 12.5f, can ? White() : new Color4(fg.R, fg.G, fg.B, .4f), 600); Area("send", bx - 17, by - 17, 34, 34, () => { if (Busy) Stop(); else Send(); });
    }
    float Space(Msg m) { if (m.Me) return m.H + 18 + 12; float h = m.H; if (!m.Done) return Math.Max(h, 22) + 14; if (m.Note == null) return h + 4 + 24 + 10; using var l = Lay(m.Note, 13, WW - 40); return h + (m.Blocks.Count > 0 ? 8 : 0) + l.Metrics.Height + 8 + (m == talk[^1] || m.Text.Length > 0 ? 25 : 0) + 14; }
    void Wheel(int d) => Scroll(d / 120f * 60);
    void Again_(int ms) { if (blinking) return; blinking = true; Ui.After(ms, () => { blinking = false; if (Visible) Dirty = true; }); }
    void Models(AiKind k, float x, float y)
    {
        void Show_((string id, string name)[] l) => App.Popup.Open(this, l.Select(m => new MenuItem(m.name, () => { Config.I.AiModels[k.Id] = m.id; Config.Save(); Dirty = true; }) { Check = m.id == Ai.Model(k) }).ToList(), X + (int)((x - 10) * S), Y + (int)((y + Head - 6) * S), false, "aimodel");
        if (k.Models.Length > 0) Show_(k.Models); else Task.Run(async () => { var l = await Ai.OllamaModels(); if (l is { Length: > 0 }) Ui.Post(() => { if (Visible) Show_(l.Select(n => (n, n)).ToArray()); }); });
    }

    // ---------- only for filming, with made-up words ----------

    public float Tall => height.V;
    public void Stage(string typed) { q = typed; caret = anchor = q.Length; Dirty = true; }
    public void StageSend(string text) { Stage(""); var me = new Msg { Me = true, Done = true }; me.Text.Append(text); talk.Add(me); talk.Add(new Msg()); stick = true; }
    public void StageSay(string text, bool done) { var m = talk[^1]; m.Text.Clear(); m.Text.Append(text); m.Done = done; Dirty = true; }

    // ---------- only for the test script ----------

    public void Test(string s)
    {
        var i = s.IndexOf(' '); string c = i < 0 ? s : s[..i], a = i < 0 ? "" : s[(i + 1)..].Replace("\\n", "\n");
        switch (c)
        {
            case "server": Fresh(); Ai.TestHost = a.Length > 0 && Uri.TryCreate(a, UriKind.Absolute, out var u) && u.IsLoopback ? a : null; Config.I.Ai = ""; picking = true; break;
            case "pick": Config.I.Ai = a; Fresh(); picking = false; Dirty = true; break; case "type": Type(a); break; case "key": Key(Convert.ToInt32(a, 16)); break;
            case "send" when Ai.TestHost != null && !Ai.Now.Hand: Send(); break; case "say": Log.Write($"chat {Ai.Now?.Id} {Ai.Model(Ai.Now ?? Ai.All[0])} busy {Busy} box [{q}] caret {caret}/{anchor} scroll {scr.To:0}/{far:0} | " + string.Join(" | ", talk.Select(m => (m.Me ? "me: " : "ai: ") + m.Text.ToString().Replace("\n", "~") + (m.Note == null ? "" : " NOTE " + m.Note)))); break;
        }
        Dirty = true;
    }
}
