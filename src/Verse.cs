using System.Globalization;
using System.Numerics;
using System.Windows.Media.Imaging;
using Vortice;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Flipside;

/// <summary>One word of the song and when it's sung. The library only knows when each line starts, so the words in between are worked out from how long they take to say.</summary>
public sealed class Sung { public string S; public double At, End; public int Line; }

/// <summary>
/// Draws the words of a song big and moving. Everything follows from the place in the song alone, so skipping, pausing and going back all just work.
/// Letters are drawn once, as small pictures, and only moved after that. That keeps it light enough to run next to a game or a video.
/// </summary>
public sealed class Verse
{
    public static readonly string[] Looks = { "Blocks", "Rush", "Tower", "Poster", "Sketch" };
    public float W, H, S = 1; public int Tone = 0x8FB4D9, Screen; public string Look = "Mix"; public bool Bright; // what's behind is bright, so writing without a panel should be dark

    // ---------- the words ----------

    List<Sung> words = new(); List<(double at, int from, int to)> lines = new(); object made; int seed;
    public bool Any => words.Count > 0;
    /// <summary>Takes in a new song. Costs nothing if it's still the same one.</summary>
    public void Song(List<(double at, string s)> l) { if (ReferenceEquals(l, made)) return; made = l; (words, lines) = Read(l); seed = l.Count > 0 ? l.Sum(x => x.s.Length) : 0; Forget(); }

    static bool Cjk(char c) => c is >= '\u3040' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF'; static bool Thai(char c) => c is >= '\u0E00' and <= '\u0EFF' or >= '\u1000' and <= '\u109F' or >= '\u1780' and <= '\u17FF';
    static float Long(string w) { int v = 0; bool was = false; foreach (var c in w) { if (Cjk(c)) { v++; continue; } bool now = "aeiouyàáâäãåæèéêëìíîïòóôöõøœùúûüýаеёиоуыэюяαεηιουω".Contains(char.ToLowerInvariant(c)); if (now && !was) v++; was = now; } return Math.Max(1, v) + w.Length * .10f; }
    static IEnumerable<string> Split(string s)
    {
        foreach (var w in s.Replace("♪", " ").Replace("♫", " ").Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
        {
            int step = w.Any(Cjk) ? 3 : w.Any(Thai) ? 7 : 0; if (step == 0 || w.Length <= step + 1) { yield return w; continue; } // languages written without spaces
            var e = StringInfo.GetTextElementEnumerator(w); var part = ""; while (e.MoveNext()) { part += e.GetTextElement(); if (part.Length >= step) { yield return part; part = ""; } } if (part.Length > 0) yield return part;
        }
    }
    static (List<Sung>, List<(double, int, int)>) Read(List<(double at, string s)> l)
    {
        var all = new List<Sung>(); var li = new List<(double, int, int)>();
        for (int i = 0; i < l.Count; i++)
        {
            var w = Split(l[i].s).ToList(); if (w.Count == 0) continue; double room = i + 1 < l.Count ? l[i + 1].at - l[i].at : 5; if (room < .05) continue; float sum = w.Sum(Long); double len = Math.Min(room * .96, Math.Max(sum * .30, Math.Min(room * .80, sum * .52))), at = l[i].at;
            while (w.Count > 1 && len / w.Count < .19) { int k = Enumerable.Range(0, w.Count - 1).MinBy(j => w[j].Length + w[j + 1].Length); w[k] += (w[k].Any(Cjk) ? "" : " ") + w[k + 1]; w.RemoveAt(k + 1); } // sung too fast to read one at a time
            int from = all.Count; sum = w.Sum(Long); foreach (var s in w) { double d = len * Long(s) / sum; all.Add(new Sung { S = s, At = at, End = at + d, Line = li.Count }); at += d; } li.Add((l[i].at, from, all.Count));
        }
        return (all, li);
    }
    int WordAt(double t) { int a = 0, b = words.Count; while (a < b) { int m = (a + b) / 2; if (words[m].At <= t) a = m + 1; else b = m; } return a - 1; }
    /// <summary>Seconds until something happens again, 0 while it's happening.</summary>
    public double Idle(double t) { int k = WordAt(t); if (k >= 0 && t < words[k].End + Stay + .6) return 0; return k + 1 < words.Count ? Math.Max(0, words[k + 1].At - t - .05) : 60; }
    const double Stay = 1.1; // how long the last word stays once the singing stops

    const int Every = 4; int Part(int line) => Look == "Mix" ? line / Every : 0; string LookOf(int line) => Look == "Mix" ? Looks[(line / Every + Screen * 2 + seed) % Looks.Length] : Look;
    (int from, int to) Range(int line) { if (Look != "Mix") return (0, words.Count); int p = Part(line), a = p * Every, b = Math.Min(lines.Count, a + Every); return (lines[a].from, lines[b - 1].to); }

    /// <summary>Draws this moment of the song. The drawing has to have been started, at the size of the screen in points.</summary>
    public void Draw(double t, float a = 1)
    {
        frame++; int k = WordAt(t); if (k < 0 || W < 100) return; Paints(); var w = words[k]; int line = w.Line; float since = (float)(t - lines[line].at), quiet = Clamp(1 - (float)(t - w.End - Stay) / .5f);
        if (line > 0 && since < .32f && (LookOf(line - 1) != LookOf(line) || LookOf(line) is not ("Rush" or "Tower")) && lines[line].at - words[k = lines[line].from - 1].End < Stay + .5) One(line - 1, k, t, a, since / .32f);
        One(line, WordAt(t), t, a * quiet, -1); if (since > .4f && line + 1 < lines.Count && LookOf(line + 1) == "Blocks") Rows(line + 1); if (frame % 240 == 0) Tidy();
    }
    void One(int line, int k, double t, float a, float leave)
    {
        if (a <= .004f) return; switch (LookOf(line)) { case "Rush": Rush(line, k, t, a * (leave < 0 ? 1 : 1 - leave)); break; case "Tower": Tower(line, k, t, a * (leave < 0 ? 1 : 1 - leave)); break; case "Poster": Poster(line, k, t, a, leave); break; case "Sketch": Sketch(line, k, t, a * (leave < 0 ? 1 : 1 - leave)); break; default: Blocks(line, t, a, leave); break; }
    }

    // ---------- small sums ----------

    static float Clamp(float v) => Math.Clamp(v, 0, 1); static float Smooth(float v) { v = Clamp(v); return v * v * (3 - 2 * v); } static float Out(float v) { v = 1 - Clamp(v); return 1 - v * v * v; } static float Back(float v) { v = Clamp(v) - 1; return 1 + 2.4f * v * v * v + 1.4f * v * v; } static float Mix(float a, float b, float p) => a + (b - a) * p;
    static float Rnd(int n) { uint x = (uint)n * 2654435761u; x ^= x >> 15; x *= 2246822519u; x ^= x >> 13; return (x & 0xFFFFFF) / (float)0x1000000; }
    float U => Math.Min(W / 1920, H / 1080);
    static Matrix4x4 Move(float x, float y, float z = 0) => Matrix4x4.CreateTranslation(x, y, z); static Matrix4x4 Size(float s) => Matrix4x4.CreateScale(s, s, 1); static Matrix4x4 Roll(float deg) => Matrix4x4.CreateRotationZ(deg * MathF.PI / 180); static Matrix4x4 Turn(float deg) => Matrix4x4.CreateRotationY(deg * MathF.PI / 180); static Matrix4x4 Tip(float deg) => Matrix4x4.CreateRotationX(deg * MathF.PI / 180);
    /// <summary>Looks at it from a distance, so that what's further away gets smaller.</summary>
    static Matrix4x4 Seen(float from) { var m = Matrix4x4.Identity; m.M34 = -1 / from; return m; }

    // ---------- colours ----------

    float hue, sat; Color4 big1, big2, side, small1, small2, side1, side2, pale, panel, ink; static readonly Color4 night = new(.09f, .07f, .10f, 1);
    static Color4 Hsv(float h, float s, float v, float a = 1) { h = (h % 1 + 1) % 1 * 6; float F(float n) { float k = (n + h) % 6; return v - v * s * Math.Clamp(Math.Min(k, 4 - k), 0, 1); } return new(F(5), F(3), F(1), a); }
    static Color4 With(Color4 c, float a) => new(c.R, c.G, c.B, c.A * a);
    static Color4 Hex(int c) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, 1);
    /// <summary>Bright green next to anything else looks like a warning, so those become teal or yellow.</summary>
    static float Kind(float h) { h = (h % 1 + 1) % 1; return h is > .20f and < .31f ? .15f : h is >= .31f and < .46f ? .48f : h; }
    /// <summary>Paper and ink that go well together, by the colour of the cover.</summary>
    static readonly (float h, int paper, int ink)[] pairs = { (.08f, 0xFF8A1F, 0x14124A), (.15f, 0xFFE312, 0x1D16DB), (.33f, 0x9BF0B4, 0x083B2B), (.48f, 0x7FE8E0, 0x0B2C4A), (.55f, 0xA9DBFF, 0x0B2A8A), (.63f, 0x2A3BFF, 0xF2F7C4), (.75f, 0xC8B4FF, 0x2A0A66), (.87f, 0xFFA6D0, 0xA8001E), (.98f, 0xFF4A32, 0xFFF1DA) };
    int paintsFor = -1;
    void Paints()
    {
        if (paintsFor == Tone) return; paintsFor = Tone; Forget(); float r = (Tone >> 16 & 255) / 255f, g = (Tone >> 8 & 255) / 255f, b = (Tone & 255) / 255f, hi = Math.Max(r, Math.Max(g, b)), lo = Math.Min(r, Math.Min(g, b)), d = hi - lo; sat = hi > 0 ? d / hi : 0;
        hue = d < .001f ? .74f : (hi == r ? (g - b) / d : hi == g ? 2 + (b - r) / d : 4 + (r - g) / d) / 6; if (sat < .14f) hue = .74f; // a grey cover gives no colour to go by
        big1 = Hsv(hue, .34f, 1); big2 = Hsv(hue, .62f, .92f); side = Hsv(hue, .78f, .40f); float h1 = Kind(hue - .235f), h2 = Kind(hue + .17f); small1 = Hsv(h1, .55f, 1); side1 = Hsv(h1, .9f, .36f); small2 = Hsv(h2, .58f, 1); side2 = Hsv(h2, .9f, .42f); pale = sat < .14f ? new Color4(1, 1, 1, 1) : Hsv(h1, .24f, 1);
        var (_, pa, wr) = sat < .14f ? pairs[1] : pairs.MinBy(q => { float o = MathF.Abs(q.h - hue); return Math.Min(o, 1 - o); }); panel = Hex(pa); ink = Hex(wr);
    }

    // ---------- letters as pictures ----------

    sealed class Pic { public ID2D1Bitmap1 B; public RawRectF R; public float Wide; public int Used; }
    enum Cut { Block, Soft, Plain, Fat, Picture }
    readonly Dictionary<(string, string, int, Cut, int), Pic> pics = new(); readonly Dictionary<(string, string), float[]> spots = new(); readonly Dictionary<Color4, ID2D1SolidColorBrush> brushes = new(); static ID2D1DeviceContext pen; int frame;
    /* Windows files Arial Black under Arial */ const string Heavy = "heavy", Slant = "slant", Serif = "Georgia", Hand = "Segoe Script";
    ID2D1Brush Brush(Color4 c) { if (!brushes.TryGetValue(c, out var b)) { if (brushes.Count > 600) { foreach (var q in brushes.Values) q.Dispose(); brushes.Clear(); } brushes[c] = b = Gpu.Dc.CreateSolidColorBrush(c); } return b; }
    static IDWriteTextFormat Type(string font, float size)
    {
        var f = Gpu.DW.CreateTextFormat(font == "Emoji" ? "Segoe UI Emoji" : font is Heavy or Slant ? "Arial" : font, font is Heavy or Slant ? FontWeight.Black : font == Hand ? FontWeight.Normal : FontWeight.Bold, font == Slant ? Vortice.DirectWrite.FontStyle.Italic : Vortice.DirectWrite.FontStyle.Normal, size);
        f.WordWrapping = WordWrapping.NoWrap; f.SetLineSpacing(LineSpacingMethod.Uniform, size * 1.3f, size); return f; // the writing always stands on the same line, whatever the font
    }
    /// <summary>Where each letter starts in a word that is one point high, and at the end how wide the word is.</summary>
    float[] Spots(string s, string font)
    {
        if (spots.TryGetValue((s, font), out var x)) return x; using var f = Type(font, 100); using var l = Gpu.DW.CreateTextLayout(s, f, 100000, 200); x = new float[s.Length + 1]; for (int i = 0; i < s.Length; i++) { l.HitTestTextPosition((uint)i, false, out x[i], out _, out _); x[i] /= 100; } x[^1] = l.Metrics.WidthIncludingTrailingWhitespace / 100; return spots[(s, font)] = x;
    }
    float Wide(string s, string font) => Spots(s, font)[^1];
    /// <summary>A letter or word, drawn once at about the size it's needed. It stands on y = 0 and starts at x = 0.</summary>
    Pic Get(string s, string font, float size, Cut cut, Color4 a, Color4 b = default, Color4 c = default)
    {
        int px = Math.Clamp((int)(size * S / 6) * 6, 18, 720); var key = (s, font, px, cut, HashCode.Combine(a, b, c)); if (pics.TryGetValue(key, out var p)) { p.Used = frame; return p; }
        pen ??= Gpu.D2D.CreateDeviceContext(DeviceContextOptions.None); using var f = Type(font, px); using var l = Gpu.DW.CreateTextLayout(s, f, 100000, px * 2); float wide = l.Metrics.WidthIncludingTrailingWhitespace, pad = px * .30f; int w = Math.Clamp((int)(wide + pad * 2), 4, 8000), h = (int)(px * 1.3f + pad * 2);
        var to = pen.CreateBitmap(new SizeI(w, h), IntPtr.Zero, 0, new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target)); pen.Target = to; pen.BeginDraw(); pen.Clear(new Color4(0, 0, 0, 0)); pen.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;
        void Put(float dx, float dy, ID2D1Brush k) => pen.DrawTextLayout(new Vector2(pad + dx, pad + dy), l, k, cut == Cut.Picture ? DrawTextOptions.EnableColorFont : DrawTextOptions.None);
        void Around(float r, int n, ID2D1Brush k, float down = 0) { for (int i = 0; i < n; i++) Put(r * MathF.Cos(i * MathF.Tau / n), r * MathF.Sin(i * MathF.Tau / n) + down, k); }
        if (cut is Cut.Block or Cut.Soft) { using var sh = pen.CreateSolidColorBrush(new Color4(0, 0, 0, cut == Cut.Block ? .035f : .028f)); float at = cut == Cut.Block ? px * .115f : px * .03f; for (int i = 1; i <= 4; i++) Around(px * .022f * i, 8, sh, at); }
        if (cut == Cut.Block)
        {
            int deep = Math.Max(3, (int)(px * .10f)); for (int i = deep; i > 0; i--) { float q = i / (float)deep; using var k = pen.CreateSolidColorBrush(new Color4(c.R * (1.25f - .45f * q), c.G * (1.25f - .45f * q), c.B * (1.25f - .45f * q), 1)); Put(i * .55f, i * .85f, k); }
            using var st = pen.CreateGradientStopCollection(new[] { new GradientStop { Position = 0, Color = a }, new GradientStop { Position = 1, Color = b } }); using var lg = pen.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(0, pad + px * .28f), new Vector2(px * .12f, pad + px)), st); using var rim = pen.CreateSolidColorBrush(new Color4(1, 1, 1, .55f)); Put(-px * .009f, -px * .011f, rim); Put(0, 0, lg);
        }
        else { using var k = pen.CreateSolidColorBrush(a); if (cut == Cut.Fat) { Around(px * .016f, 10, k); } Put(0, 0, k); }
        pen.EndDraw(); pen.Target = null; float z = size / px; pics[key] = p = new Pic { B = to, Wide = wide * z, R = new RawRectF(-pad * z, (-pad - px) * z, (w - pad) * z, (h - pad - px) * z), Used = frame }; return p;
    }
    static void Show(Pic p, in Matrix4x4 m, float a, InterpolationMode how = InterpolationMode.Linear) { if (a > .004f) Gpu.Dc.DrawBitmap(p.B, p.R, Math.Min(1, a), how, null, m); }
    void Tidy() { foreach (var k in pics.Where(p => frame - p.Value.Used > 300).Select(p => p.Key).ToList()) { pics[k].B.Dispose(); pics.Remove(k); } if (spots.Count > 800) spots.Clear(); }
    /// <summary>Lets go of every picture.</summary>
    public void Forget() { foreach (var p in pics.Values) p.B.Dispose(); pics.Clear(); rows.Clear(); foreach (var b in brushes.Values) b.Dispose(); brushes.Clear(); }

    /// <summary>Arabic, Hindi and the like join their letters, so those words are never taken apart.</summary>
    static bool Apart(string s) { foreach (var c in s) if (c is >= '\u0300' and <= '\u036F' or >= '\u0590' and <= '\u10FF' or >= '\u1780' and <= '\u17FF' || char.IsSurrogate(c)) return false; return true; }
    static bool Rtl(string s) { foreach (var c in s) if (c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFEFC') return true; return false; }
    static string Caps(string s) => s.ToUpper(CultureInfo.InvariantCulture); static string Bare(string s) => s.Trim(',', '.', ';', ':', '"', '“', '”', '(', ')', '[', ']', '-', '–', '—') is { Length: > 0 } b ? b : s;
    static readonly HashSet<string> Small = new("a an the and or but of in on at to for with from by as is are was were be been am i i'm im you you're he she it it's its we they me my your his her our us them this that so if no not do don't did does can can't will just like when what who how got get up out all oh ooh yeah ah la na uh hey el los las un una de del que y en mi tu te se lo le des et je tu il elle on nous vous les un une dans sur der die das und ich du er sie es wir ist ein eine zu".Split(' '), StringComparer.OrdinalIgnoreCase);
    static bool Strong(string s) { s = Bare(s); return s.Any(Cjk) || s.Length >= 4 && !Small.Contains(s); }

    // ---------- Blocks: solid letters that land one by one, small words small and big words big ----------

    sealed class Letter { public string S; public float X, Mid; public double At; } sealed class Row { public bool Big, Second; public float Size, X, Y; public List<Letter> L = new(); } sealed class Leaf { public double At; public List<Row> Rows = new(); }
    readonly Dictionary<int, List<Leaf>> rows = new();
    List<Leaf> Rows(int line)
    {
        if (rows.TryGetValue(line, out var leaves)) return leaves; if (rows.Count > 6) rows.Clear(); var (_, from, to) = lines[line]; var all = new List<(List<Sung> w, bool big)>(); var some = new List<Sung>(); void Flush() { if (some.Count > 0) all.Add((some, false)); some = new(); }
        for (int i = from; i < to; i++) { var w = words[i]; if (Strong(w.S) || i == to - 1 && some.Count == 0) { Flush(); all.Add((new() { w }, true)); } else { if (some.Sum(x => x.S.Length + 1) + w.S.Length > 15) Flush(); some.Add(w); } } Flush(); if (all.Count == 1) all[0] = (all[0].w, true);
        int per = all.Count <= 4 ? 4 : (int)MathF.Ceiling(all.Count / MathF.Ceiling(all.Count / 4f)); leaves = new(); float u = U;
        for (int p = 0; p < all.Count; p += per)
        {
            var leaf = new Leaf { At = all[p].w[0].At }; float tall = 0, widest = 0; int little = 0; var wide = new List<float>();
            foreach (var (w, big) in all.Skip(p).Take(per)) { var text = Caps(string.Join(" ", w.Select(x => x.S))); float one = Wide(text, Heavy), size = big ? Math.Clamp(1120 * u / one, 60 * u, 250 * u) : Math.Min(96 * u, 760 * u / one); leaf.Rows.Add(new Row { Big = big, Size = size, Second = !big && little++ % 2 == 1 }); tall += size * .96f; wide.Add(one); }
            float fit = Math.Min(1, H * .62f / tall), y = -tall * fit / 2; for (int r = 0; r < leaf.Rows.Count; r++) { leaf.Rows[r].Size *= fit; widest = Math.Max(widest, wide[r] * leaf.Rows[r].Size); }
            for (int r = 0; r < leaf.Rows.Count; r++)
            {
                var row = leaf.Rows[r]; var ws = all[p + r].w; float full = wide[r] * row.Size, spare = widest - full; y += row.Size * .96f; row.Y = y - row.Size * .12f; row.X = -widest / 2 + (row.Big ? spare * (r % 2 == 0 ? .38f : .62f) : spare * (row.Second ? .74f : .12f)); bool rtl = ws.Any(x => Rtl(x.S)); float x0 = 0; if (rtl) ws = Enumerable.Reverse(ws).ToList();
                foreach (var w in ws)
                {
                    var s = Caps(w.S); var at = Spots(s, Heavy); double len = Math.Min(w.End - w.At, .42); if (!Apart(s)) row.L.Add(new Letter { S = s, X = x0, Mid = at[^1] * row.Size / 2, At = w.At }); else for (int i = 0; i < s.Length; i++) if (s[i] != ' ') row.L.Add(new Letter { S = s[i].ToString(), X = x0 + at[i] * row.Size, Mid = (at[i + 1] - at[i]) * row.Size / 2, At = w.At + len * .8 * i / s.Length }); x0 += (at[^1] + .33f) * row.Size;
                }
            }
            leaves.Add(leaf);
        }
        return rows[line] = leaves;
    }
    void Blocks(int line, double t, float a, float leave)
    {
        var leaves = Rows(line); int n = leaves.FindLastIndex(l => l.At <= t + .001); if (n < 0) n = 0; if (n > 0 && leave < 0) { float p = (float)(t - leaves[n].At) / .32f; if (p < 1) Leaf_(leaves[n - 1], line, t, a, p); } Leaf_(leaves[n], line, t, a, leave);
    }
    void Leaf_(Leaf leaf, int line, double t, float a, float leave)
    {
        float u = U, way = line % 2 == 0 ? 1 : -1, slow = (float)(t - leaf.At); var page = Tip(-4) * Turn(way * (15 - slow * 1.6f)) * Roll(way * -4.5f) * Seen(2300 * u) * Move(W / 2, H * .475f); float gone = leave < 0 ? 0 : leave * leave, fade = leave < 0 ? 1 : Clamp(1 - leave * 2.3f);
        foreach (var r in leaf.Rows) foreach (var l in r.L)
        {
            float p = (float)(t - l.At) / .30f; if (p <= 0) continue; float land = Back(p), z = (1 - land) * 620 * u - gone * 3200 * u, turn = (1 - Out(p)) * -38 * way; var pic = Get(l.S, Heavy, r.Size, Cut.Block, r.Big ? big1 : r.Second ? small2 : small1, r.Big ? big2 : r.Second ? small2 : small1, r.Big ? side : r.Second ? side2 : side1);
            var m = Move(-l.Mid, r.Size * .36f) * Turn(turn) * Move(r.X + l.X + l.Mid, r.Y - r.Size * .36f + gone * 90 * u, z) * page; Show(pic, m, a * Clamp(p * 3.2f) * fade); if (p < 1.6f) { var lit = Get(l.S, Heavy, r.Size, Cut.Plain, new Color4(1, 1, 1, 1)); Show(lit, m, a * .8f * fade * Clamp(1.6f - p) * Clamp(p * 2)); } // lit up as it lands
        }
    }

    // ---------- Rush: one word at a time, flying past you ----------

    void Rush(int line, int k, double t, float a)
    {
        var (from, to) = Range(line); if (k < from || k >= to) return; float u = U, go = k + 1 < to && words[k + 1].At - words[k].End < Stay ? (float)Math.Min(.24, (words[k + 1].At - words[k].At) * .6) : 0, e = go > 0 ? Smooth((float)(t - (words[k + 1].At - go)) / go) : 0;
        for (int j = Math.Min(to - 1, k + 4); j >= Math.Max(from, k - 1); j--)
        {
            float d = j - k - e; if (d <= -1) continue; var w = words[j]; if (j > k && w.At - words[j - 1].End > Stay) continue; var s = Bare(w.S); float size = Math.Min(230 * u, W * .60f / Wide(s, Heavy)), first = j == from || w.At - words[j - 1].End > Stay ? Out((float)(t - w.At) / .3f) : 1; if (first <= 0 && j == k) continue;
            float sc = d >= 0 ? 1 / (1 + 1.7f * d) : 1 + d * d * 3.4f, side = (j % 2 == 0 ? 1 : -1) * 74 * u, x = W / 2 + (d >= 0 ? side * MathF.Min(1, d) : side * .4f * d), y = H * .52f - (d >= 0 ? 310 * u * (1 - 1 / (1 + d * 1.15f)) : d * d * -210 * u), al = d >= 0 ? Clamp(1.15f - d * .36f) : MathF.Pow(1 + d, 1.7f); al *= j == k ? first : Clamp((float)(t - words[k].At) / .2f + (j == k + 1 ? 1 : .7f));
            var p = Get(s, Heavy, size, Bright ? Cut.Plain : Cut.Soft, Bright ? night : new Color4(1, 1, 1, 1)); int n = d < -.02f ? 9 : 1; float back = d < 0 ? .55f * -d : 0; // streaks away from the middle as it passes
            for (int i = 0; i < n; i++) { float q = sc * (1 + back * i / n) * Mix(.8f, 1, first); Show(p, Move(-p.Wide / 2, size * .36f) * Size(q) * Move(x, y + (q - sc) * 120 * u), a * al * (n == 1 ? 1 : 2.1f / n)); }
        }
    }

    // ---------- Tower: every word pushes the ones before it up a wall that runs away from you ----------

    void Tower(int line, int k, double t, float a)
    {
        var (from, to) = Range(line); if (k < from || k >= to) return; float u = U, len = (float)Math.Min(.30, (words[k].End - words[k].At) * .8 + .05), e = Out((float)(t - words[k].At) / len), up = 0; for (int i = k; i > from && i > k - 14; i--) if (words[i].At - words[i - 1].End > Stay) { from = i; break; }
        var c = Bright ? night : pale; float speed = e < 1 ? 1 - e : 0; Matrix4x4 low = Move(W / 2, H * .76f);
        for (int j = k; j >= Math.Max(from, k - 7); j--)
        {
            var s = Caps(Bare(words[j].S)); float age = k - j - 1 + e, size = Math.Min(270 * u, W * .46f / Wide(s, Serif)), sc = age >= 0 ? MathF.Pow(.70f, age) : 1 + -age * .5f, tall = size * sc * .85f, al = age < 0 ? 1 + age : Clamp((7 - age) / 2.5f); int side = j % 2 == 0 ? 1 : -1; var p = Get(s, Serif, size, Bright ? Cut.Plain : Cut.Soft, c);
            float wall = Smooth(age), turn = side * Mix(10, 46, wall), x = side * Mix(0, p.Wide / 2 * sc, wall), y = -up + (age < 0 ? -age * 200 * u : 0); int n = speed > .05f ? 5 : 1;
            for (int i = 0; i < n; i++) { float lag = n == 1 ? 0 : i * speed * 26 * u; Show(p, Move(-p.Wide / 2, 0) * Size(sc) * (Move(x * .92f, 0) * Turn(turn)) * Move(0, y + lag) * Roll(side * -1.5f * (1 - wall)) * Seen(1500 * u) * low, a * al * (n == 1 ? 1 : i == 0 ? .62f : .26f)); }
            up += tall * Mix(1, .98f, wall) * (age < 0 ? 1 + age : 1);
        }
    }

    // ---------- Poster: flat colour and fat letters ----------

    void Poly(Color4 c, params Vector2[] p) { using var g = Gpu.D2F.CreatePathGeometry(); using (var s = g.Open()) { s.BeginFigure(p[0], FigureBegin.Filled); for (int i = 1; i < p.Length; i++) s.AddLine(p[i]); s.EndFigure(FigureEnd.Closed); s.Close(); } Gpu.Dc.FillGeometry(g, Brush(c)); }
    void Poster(int line, int k, double t, float a, float leave)
    {
        var (start, from, to) = lines[line]; float u = U, s = (float)(t - start), come = Out(s / .34f), off = leave < 0 ? 0 : leave * leave * (3 - 2 * leave); int kind = (line + seed) % 4; float chars = 0; for (int i = from; i < to; i++) chars += words[i].S.Length + 1; if (kind == 0 && chars > 44) kind = 1; if (kind == 2 && chars > 30) kind = 3; k = Math.Clamp(k, from, to - 1); // too much to fit on that one
        switch (kind) { case 0: Band(line, t, a, come, off); break; case 1: Giant(line, k, t, a, come, off); break; case 2: Round(line, t, a, come, off); break; default: Strings(line, k, t, a, come, off); break; }
    }
    Pic Fat(string s, float size) => Get(s, Serif, size, Cut.Fat, ink);
    static List<(string s, float x, float wide)> Letters(string s, float[] at) { var l = new List<(string, float, float)>(); if (!Apart(s)) { l.Add((s, 0, at[^1])); return l; } for (int i = 0; i < s.Length; i++) if (s[i] != ' ') l.Add((s[i].ToString(), at[i], at[i + 1] - at[i])); return l; }

    /// <summary>A stripe of colour across the whole screen with the line written on it. The letters drop off at the end.</summary>
    void Band(int line, double t, float a, float come, float off)
    {
        var (_, from, to) = lines[line]; float u = U, way = line % 2 == 0 ? -1 : 1, slope = way * .105f; var ws = words.GetRange(from, to - from); if (ws.Any(x => Rtl(x.S))) ws.Reverse(); float all = Wide(string.Join(" ", ws.Select(x => x.S)), Serif); int two = all > 9.5f ? ws.Count / 2 : 0; if (two > 0) { float run = 0; two = 0; while (two < ws.Count - 1 && run < all * .46f) run += Wide(ws[two++].S, Serif) + .25f; }
        var part = two > 0 ? new[] { ws.Take(two).ToList(), ws.Skip(two).ToList() } : new[] { ws }; float size = Math.Min(two > 0 ? 170 * u : 210 * u, part.Min(p => W * .80f / Wide(string.Join(" ", p.Select(x => x.S)), Serif))), row = size * 1.12f, tall = row * part.Length + size * .55f;
        float x0 = -W * .06f, x1 = W * 1.06f, l = Mix(x0, x1, off), r = Mix(x0, x1, come), cy = H * .5f; float Y(float x) => cy + (x - W / 2) * slope; if (r > l) Poly(With(panel, a), new(l, Y(l) - tall / 2), new(r, Y(r) - tall / 2), new(r - tall * .14f, Y(r) + tall / 2), new(l - tall * .14f, Y(l) + tall / 2));
        var lean = Roll(MathF.Atan(slope) * 180 / MathF.PI) * Move(W / 2, cy); int n = 0;
        for (int q = 0; q < part.Length; q++)
        {
            float x = -Wide(string.Join(" ", part[q].Select(z => z.S)), Serif) * size / 2, y = (q - (part.Length - 1) / 2f) * row + size * .34f;
            foreach (var w in part[q]) { var at = Spots(w.S, Serif); var ls = Letters(w.S, at); int i = 0; foreach (var (ch, lx, lw) in ls) { n++; float p = (float)(t - w.At - Math.Min(w.End - w.At, .4) * .8 * i++ / ls.Count) / .20f; if (p <= 0) continue; float drop = off > 0 ? MathF.Max(0, off * 1.5f - Rnd(n * 7 + line) * .5f) : 0; Show(Fat(ch, size), Move(-lw * size / 2, size * .3f) * Roll(drop * (Rnd(n) - .5f) * 260) * Move(x + (lx + lw / 2) * size, y - size * .3f + (1 - Out(p)) * size * .28f + drop * drop * 620 * u) * lean, a * Clamp(p * 1.6f) * (1 - off)); } x += (at[^1] + .25f) * size; }
        }
    }
    /// <summary>A big slab with one word at a time, each letter larger than the last.</summary>
    void Giant(int line, int k, double t, float a, float come, float off)
    {
        float u = U, w = Math.Min(W * .66f, H * 1.25f), h = H * .58f, x = W / 2, y = H * .49f, top = y - h / 2 + h * off, low = y - h / 2 + h * come, tilt = (line % 2 == 0 ? -1 : 1) * 1.6f * MathF.PI / 180; var dc = Gpu.Dc; var old = dc.Transform; dc.Transform = Matrix3x2.CreateRotation(tilt, new Vector2(x, y)) * old; if (low > top) dc.FillRectangle(new System.Drawing.RectangleF(x - w / 2, top, w, low - top), Brush(With(panel, a)));
        dc.PushAxisAlignedClip(new RawRectF(x - w / 2, top, x + w / 2, Math.Max(top, low)), AntialiasMode.PerPrimitive); var s = Bare(words[k].S); double at = words[k].At; int cut = Apart(s) && !s.Contains(' ') && s.Length > 7 ? (s.Length + 1) / 2 : s.Contains(' ') ? s.IndexOf(' ') : 0; var part = cut > 0 ? new[] { s[..cut], s[cut..].Trim() } : new[] { s }; int n = 0;
        float size = part.Min(p => w * .86f / (Wide(p, Serif) * 1.08f)); size = Math.Min(size, h * (part.Length == 2 ? .50f : .82f)); for (int q = 0; q < part.Length; q++)
        {
            var ls = Letters(part[q], Spots(part[q], Serif)); float full = 0; for (int i = 0; i < ls.Count; i++) full += ls[i].wide * Grow(i, ls.Count); float lx = x - full * size / 2, by = y + (part.Length == 2 ? (q == 0 ? -size * .08f : size * .80f) : size * .33f);
            for (int i = 0; i < ls.Count; i++) { float g = Grow(i, ls.Count), p = (float)(t - at - n++ * .028) / .26f; if (p > 0) Show(Fat(ls[i].s, size * g), Move(-ls[i].wide * size * g / 2, 0) * Size(Mix(.55f, 1, Back(p))) * Move(lx + ls[i].wide * size * g / 2, by + (1 - Out(p)) * size * .35f), a * Clamp(p * 2.4f) * Clamp(1 - off * 2.6f)); lx += ls[i].wide * size * g; }
        }
        dc.PopAxisAlignedClip(); dc.Transform = old; static float Grow(int i, int n) => n < 3 ? 1 : .84f + .32f * i / (n - 1);
    }
    /// <summary>A disc with the line running around the inside of it, and stars that turn.</summary>
    void Round(int line, double t, float a, float come, float off)
    {
        var (start, from, to) = lines[line]; float u = U, r = H * .37f * Back(come) * Clamp(1 - off * 2.6f), x = W / 2, y = H * .49f; if (r < 2) return; Gpu.Dc.FillEllipse(new Ellipse(new Vector2(x, y), r, r), Brush(With(panel, a))); var ws = words.GetRange(from, to - from); if (ws.Any(q => Rtl(q.S))) ws.Reverse();
        float all = Wide(string.Join(" ", ws.Select(q => q.S)), Serif), way = r * .70f, size = Math.Min(175 * u * r / (H * .37f), way * 4.6f / all), run = -all * size / 2, spin = (float)(t - start) * 9; if (size < 6) return; var mid = Move(x, y + r * .06f);
        foreach (var w in ws) { var at = Spots(w.S, Serif); var ls = Letters(w.S, at); int i = 0; foreach (var (ch, lx, lw) in ls) { float p = (float)(t - w.At - Math.Min(w.End - w.At, .4) * .8 * i++ / ls.Count) / .22f; if (p <= 0) continue; float an = (run + (lx + lw / 2) * size) / way * 180 / MathF.PI; Show(Fat(ch, size), Move(-lw * size / 2, -way + size * .1f + (1 - Out(p)) * size * .4f) * Roll(an) * mid, a * Clamp(p * 2)); } run += (at[^1] + .25f) * size; }
        void Star(float sx, float sy, float sz, float way_) { var p = Fat("*", sz); Show(p, Move(-p.Wide / 2, sz * .53f) * Roll(spin * way_) * Move(sx, sy), a); } float k = r / (H * .37f); Star(x, y + r * .30f, 430 * u * k, 1);
    }
    /// <summary>A sheet of colour from the top of the screen, with the letters of each word hanging from it on strings.</summary>
    void Strings(int line, int k, double t, float a, float come, float off)
    {
        float u = U, w = W * .74f, x = W / 2, low = H * .70f * come * Clamp(1 - off * 2.6f); if (low > 1) Gpu.Dc.FillRectangle(new System.Drawing.RectangleF(x - w / 2, -4, w, low), Brush(With(panel, a))); var s = Bare(words[k].S); var ls = Letters(s, Spots(s, Serif)); double at = words[k].At; int n = ls.Count; float size = Math.Min(250 * u, w * .90f / Math.Max(1, ls.Sum(q => q.wide) + n * .16f)), full = ls.Sum(q => q.wide) * size + (n - 1) * size * .16f, lx = x - full / 2; var thread = Brush(With(ink, a * .75f * Clamp(1 - off * 2.6f)));
        Gpu.Dc.PushAxisAlignedClip(new RawRectF(x - w / 2, 0, x + w / 2, Math.Max(0, low)), AntialiasMode.PerPrimitive);
        for (int i = 0; i < n; i++)
        {
            float p = (float)(t - at - i * .03) / .5f, lw = ls[i].wide * size, cx = lx + lw / 2; lx += lw + size * .16f; if (p <= 0) continue; float since = (float)(t - at), hang = H * (.23f + (n == 1 ? .1f : i % 2 * .14f) + Rnd(line * 31 + i) * .035f), fall = 1 - MathF.Exp(-p * 5) * MathF.Cos(p * 9), swing = MathF.Sin(since * 3.1f + i * 1.3f) * (1.1f + 5 * MathF.Exp(-since * 2.4f)), y = hang * fall - off * H * .5f;
            float sw = swing * MathF.PI / 180, ex = cx - MathF.Sin(sw) * y, ey = MathF.Cos(sw) * y; Gpu.Dc.DrawLine(new Vector2(cx, 0), new Vector2(ex, ey), thread, 2.2f * u); Show(Fat(ls[i].s, size), Move(-lw / 2, size * .76f) * Roll(swing * 1.6f) * Move(ex, ey), a * Clamp(p * 4));
        }
        Gpu.Dc.PopAxisAlignedClip();
    }

    // ---------- Sketch: the line gets written out, with a ring drawn round the word that matters ----------

    static readonly (string e, string w)[] things = { ("👟", "shoe shoes sneaker sneakers"), ("🚗", "car cars drive driving ride whip"), ("❤️", "love heart hearts lover amor corazón"), ("💔", "heartbreak heartbroken broke"), ("⭐", "star stars superstar"), ("🔥", "fire flame flames burn burning fuego"), ("💸", "money cash dollar dollars rich dinero"), ("🌙", "moon moonlight luna"), ("🌞", "sun sunshine sunlight sol"), ("🌧️", "rain raining"), ("❄️", "snow cold ice winter"), ("🌊", "ocean sea wave waves water"), ("🌹", "rose roses"), ("🌸", "flower flowers spring"), ("💍", "ring diamond diamonds"), ("👑", "king queen crown"), ("👀", "eyes eye"), ("💋", "kiss kisses kissing lips"), ("📱", "phone call calling text"), ("🎵", "music song songs melody"), ("🎸", "guitar"), ("🥁", "drum drums"), ("💃", "dance dancing baila bailar"), ("🎉", "party celebrate"), ("🍷", "wine drink drinking"), ("☕", "coffee"), ("🏠", "home house"), ("✈️", "plane fly flying"), ("🚀", "rocket space"), ("🌍", "world earth"), ("🕐", "time clock"), ("😢", "cry crying tears tear"), ("😂", "laugh laughing"), ("😇", "angel angels heaven"), ("😈", "devil demon demons"), ("👻", "ghost ghosts"), ("🐶", "dog dogs"), ("🐱", "cat cats"), ("🐍", "snake snakes"), ("🦋", "butterfly butterflies"), ("🎄", "christmas"), ("🌈", "rainbow"), ("⚡", "lightning thunder electric"), ("💤", "sleep dream dreams dreaming"), ("🏆", "win winner champion champions"), ("🍬", "sugar candy sweet"), ("🍒", "cherry"), ("🌃", "city night nights tonight"), ("🛣️", "road highway street") };
    static readonly Dictionary<string, string> thing = things.SelectMany(q => q.w.Split(' ').Select(w => (w, q.e))).GroupBy(q => q.w).ToDictionary(q => q.Key, q => q.First().e, StringComparer.OrdinalIgnoreCase);
    void Loop(float cx, float cy, float rx, float ry, float p, Color4 c, float thick, int n0)
    {
        if (p <= 0) return; int n = Math.Max(2, (int)(78 * Clamp(p))); using var g = Gpu.D2F.CreatePathGeometry(); using (var s = g.Open()) { for (int i = 0; i <= n; i++) { float q = i / 78f, an = -2.5f + q * MathF.Tau * 2.06f, wob = 1 + .055f * MathF.Sin(an * 1.7f + n0) + .05f * (q - .5f); var v = new Vector2(cx + rx * wob * MathF.Cos(an) + rx * .025f * MathF.Sin(q * 9 + n0), cy + ry * (wob + .05f * MathF.Sin(q * 7)) * MathF.Sin(an)); if (i == 0) s.BeginFigure(v, FigureBegin.Hollow); else s.AddLine(v); } s.EndFigure(FigureEnd.Open); s.Close(); }
        Gpu.Dc.DrawGeometry(g, Brush(c), thick);
    }
    void Sketch(int line, int k, double t, float a)
    {
        const string face = Slant; var (start, from, to) = lines[line]; float u = U; var ws = words.GetRange(from, to - from); bool rtl = ws.Any(x => Rtl(x.S)); float all = Wide(string.Join(" ", ws.Select(x => x.S)), face); int rowsN = Math.Clamp((int)MathF.Ceiling(all / 15), 1, 3); var part = new List<List<Sung>> { new() }; float run = 0; foreach (var w in ws) { float one = Wide(w.S, face) + .28f; if (part[^1].Count > 0 && run + one > all / rowsN * 1.12f && part.Count < rowsN) { part.Add(new()); run = 0; } part[^1].Add(w); run += one; }
        var star = ws.Where(w => Strong(w.S)).OrderByDescending(w => (thing.ContainsKey(Bare(w.S)) ? 20 : 0) + Bare(w.S).Length + (w == ws[^1] ? 3 : 0)).FirstOrDefault() ?? ws[^1];
        float size = Math.Min(part.Count > 1 ? 122 * u : 150 * u, part.Min(p => W * .82f / (Wide(string.Join(" ", p.Select(x => x.S)), face) + (p.Contains(star) ? .44f : 0)))), row = size * 1.62f; var dark = Bright ? night : new Color4(1, 1, 1, 1); var hot = sat < .14f ? dark : Bright ? Hsv(hue, .85f, .62f) : Hsv(hue, .42f, 1); var cut = Bright ? Cut.Plain : Cut.Soft;
        
        for (int q = 0; q < part.Count; q++)
        {
            var p = part[q]; if (rtl) p = Enumerable.Reverse(p).ToList(); float x = W / 2 - (Wide(string.Join(" ", p.Select(z => z.S)), face) + (p.Contains(star) ? .44f : 0)) * size / 2, y = H * .50f + (q - (part.Count - 1) / 2f) * row + size * .3f;
            foreach (var w in p)
            {
                float full = Wide(w.S, face) * size, since = (float)(t - w.At), go = (float)Math.Clamp((w.End - w.At) * .7, .12, .30), e = Out(since / go); int id = from + ws.IndexOf(w); if (w == star) x += .22f * size; float x0 = x, mid = x + full / 2, cy = y - size * .34f; x += full + (w == star ? .50f : .28f) * size; if (since <= 0) continue;
                bool now = id == k; var pic = Get(w.S, face, size, cut, w == star ? hot : dark); var dc = Gpu.Dc; float shown = Mix(x0 - size * .06f, x0 + full + size * .10f, e); dc.PushAxisAlignedClip(new RawRectF(x0 - size * .3f, y - size * 1.3f, shown, y + size * .6f), AntialiasMode.PerPrimitive); if (e >= 1) { dc.PopAxisAlignedClip(); Show(pic, Move(x0, y), a); } else { Show(pic, Move(x0, y), a); dc.PopAxisAlignedClip(); dc.FillRectangle(new System.Drawing.RectangleF(shown - size * .30f * (1 - e), y - size * .80f, size * .30f * (1 - e), size * .98f), Brush(With(hot, a))); } // a block of colour that writes as it goes
                if (w != star) { if (now && Strong(w.S)) Echo(w, mid, cy, size, since, a, dark, .55f, q == 0, q == part.Count - 1); continue; }
                Loop(mid, cy, full / 2 + size * .30f, size * .66f, (since - .10f) / .42f, With(hot, a * .9f), Math.Max(1.5f, 4.2f * u), id); bool pic_ = thing.ContainsKey(Bare(w.S)), under = q > 0; Echo(w, mid, cy, size, since, a, hot, 1, q == 0 && !(pic_ && !under), q == part.Count - 1 && !(pic_ && under));
                for (int i = 0; i < 12; i++) { float d = (since - .06f) / .5f; if (d is <= 0 or >= 1) break; float an = i * MathF.Tau / 12 + Rnd(id * 13 + i) * .4f, o = Out(d), r0 = 1.25f + o * 1.0f, r1 = r0 + .30f * (1 - d); var c = new Vector2(MathF.Cos(an) * (full / 2 + size * .5f), MathF.Sin(an) * size * 1.1f); dc.DrawLine(new Vector2(mid, cy) + c * r0, new Vector2(mid, cy) + c * r1, Brush(With(dark, a * (1 - d))), Math.Max(1.5f, 4 * u)); }
                if (thing.TryGetValue(Bare(w.S), out var em)) { float pop = (since - .12f) / .32f; if (pop > 0) { float es = 165 * u; Show(Get(em, "Emoji", es, Cut.Picture, dark), Move(-es * .68f, es * .35f) * Size(Back(pop)) * Roll(-10 + 4 * MathF.Sin(since * 2.2f)) * Move(mid + full * .22f, under ? cy + size * 1.55f : cy - size * 1.55f), a * Clamp(pop * 3)); } }
            }
        }
    }
    /// <summary>The same word in handwriting, above and below, gone again in a moment.</summary>
    void Echo(Sung w, float x, float y, float size, float since, float a, Color4 c, float much, bool above, bool below)
    {
        float p = since / .85f; if (p >= 1 || !Apart(w.S)) return; var s = Bare(w.S); float al = Clamp(p * 6) * (1 - Smooth((p - .35f) / .65f)) * a * much; if (above) { var one = Get(s, Hand, size * 1.25f, Cut.Plain, c); Show(one, Move(-one.Wide / 2, 0) * Roll(-5) * Move(x + 30 * p * U, y - size * (1.05f + .25f * p)), al * .42f); } if (!below) return; var two = Get(s, Hand, size * .80f, Cut.Plain, c); Show(two, Move(-two.Wide / 2, 0) * Roll(-3) * Move(x - 20 * p * U, y + size * (1.35f + .15f * p)), al * .75f);
    }

    // ---------- a small moving picture of it, for What's new ----------

    /// <summary>Several styles taking turns on one small picture. Everything it needs is made once and let go of at the end.</summary>
    public sealed class Reel : IDisposable
    {
        static readonly List<(double, string)> line = new() { (0, "Turn the music up"), (2.3, "and dance") }; readonly Verse[] all; readonly ID3D11Texture2D made, read; readonly ID2D1Bitmap1 to; readonly int w, h;
        public Reel((string look, int tone)[] looks, int w, int h)
        {
            (this.w, this.h) = (w, h); lock (Gpu.Lock)
            {
                all = looks.Select(l => { var v = new Verse { W = w, H = h, S = 1, Tone = l.tone, Look = l.look }; v.Song(line); v.seed = l.look == "Poster" ? 3 : 1; return v; }).ToArray();
                made = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)); read = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
                using var s = made.QueryInterface<IDXGISurface>(); to = Gpu.Dc.CreateBitmapFromDxgiSurface(s, new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw));
            }
        }
        public void Draw(int which, double t, float a, WriteableBitmap on)
        {
            lock (Gpu.Lock)
            {
                var dc = Gpu.Dc; dc.Target = to; dc.BeginDraw(); try { dc.Transform = Matrix3x2.Identity; dc.Clear(new Color4(0, 0, 0, 0)); all[which].Draw(t, a); } finally { dc.EndDraw(); dc.Target = null; }
                Gpu.Ctx.CopyResource(read, made); var m = Gpu.Ctx.Map(read, 0, MapMode.Read); try { on.WritePixels(new System.Windows.Int32Rect(0, 0, w, h), m.DataPointer, (int)m.RowPitch * h, (int)m.RowPitch); } finally { Gpu.Ctx.Unmap(read, 0); }
            }
        }
        public void Dispose() { lock (Gpu.Lock) { foreach (var v in all) v.Forget(); to.Dispose(); read.Dispose(); made.Dispose(); } }
    }

    // ---------- a picture of it, for Settings ----------

    static readonly List<(double, string)> sample = new() { (0, "Turn the music up"), (1.75, "and dance all night") };
    public static BitmapSource Still(string look, int w, int h, int tone)
    {
        lock (Gpu.Lock)
        {
            var v = new Verse { W = 1920, H = 1080, S = 1, Tone = tone, Look = look }; v.Song(sample); v.seed = look == "Poster" ? 3 : 1; using var t = Gpu.Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, 1920, 1080, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget)); using var s = t.QueryInterface<IDXGISurface>(); var dc = Gpu.Dc;
            using var to = dc.CreateBitmapFromDxgiSurface(s, new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw)); dc.Target = to; dc.BeginDraw(); dc.Transform = Matrix3x2.Identity; dc.Clear(new Color4(0, 0, 0, 0)); v.Draw(look switch { "Rush" => .75, "Sketch" => 1.45, _ => 1.6 }); dc.EndDraw(); dc.Target = null;
            var px = Gpu.ReadBack(t, 1920, 1080); v.Forget(); var b = BitmapSource.Create(1920, 1080, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null, px, 1920 * 4); var small = new CachedBitmap(new TransformedBitmap(b, new System.Windows.Media.ScaleTransform(w / 1920.0, h / 1080.0)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); small.Freeze(); return small;
        }
    }
}

/// <summary>The words of the song on the desktop itself: above the wallpaper and the icons, behind every window. Clicks go straight through it.</summary>
public sealed class Singer : Surface
{
    public static readonly List<Singer> All_ = new(); public static bool Always; /* for the test script: sing under a window too */ static bool On => Config.I.Lyrics && Array.IndexOf(Verse.Looks, Config.I.LyricLook) >= 0 || Config.I.Lyrics && Config.I.LyricLook == "Mix";
    protected override bool Behind => true; public override bool UsesBackdrop => false; readonly Verse v; readonly Spring here = new(0, 90, 18); double pos; long asked, stopped; bool covered; long looked;
    public Singer(Display d, int n) : base("Flipside Lyrics", d.Mon.L, d.Mon.T, d.Mon.W, d.Mon.H, true, d) { v = new Verse { Screen = n }; }
    protected override bool ClosesSoftly => true; protected override bool Closed => here.V < .03f; protected override void BeginClose() => here.To = 0; protected override void AfterClose() { lock (Gpu.Lock) v.Forget(); }
    /// <summary>These are part of the desktop, like the wallpaper, so screenshots and recordings always have them, and the glass shows them.</summary>
    public override void ApplyAffinity(bool on) => base.ApplyAffinity(false);
    public override void Show() { if (Visible) return; pos = Media.Where().at; asked = Clock.Now; here.To = 1; base.Show(); if (!Film.On) Widget.Sink(Hwnd, true); }

    /// <summary>A few times a second: is there anything to sing, and can it be seen?</summary>
    public static void Look(HashSet<Display> filled, bool calm)
    {
        if (On) Lyrics.Check(); bool song = On && calm && !Lean.Away && Lyrics.Now == Lyrics.Step.Timed && Media.Any && Media.Where().len > 0 && !Live.Saving(); if (song) for (int i = 0; i < Gpu.Displays.Count; i++) if ((i == 0 || Config.I.LyricScreens) && All_.All(s => s.D != Gpu.Displays[i])) All_.Add(new Singer(Gpu.Displays[i], i));
        foreach (var s in All_) s.Check(song && (s.D.Main || Config.I.LyricScreens), filled?.Contains(s.D) == true);
    }
    void Check(bool song, bool full)
    {
        full &= !Always; if (song && !Film.On && !Always && Clock.Now - looked > 480) { looked = Clock.Now; covered = full || Live.Buried(D.Mon); } if (Media.Playing) stopped = 0; else if (stopped == 0) stopped = Clock.Now;
        if (!song || covered || full || stopped != 0 && Clock.Now - stopped > 4000) { if (full) HideNow(); else Hide(); return; }
        if (!Visible) { if (stopped == 0) Show(); return; } if (!Film.On) { Widget.Sink(Hwnd, false); if (Math.Abs(Media.Where().at - pos) > .4) Dirty = true; } if (Media.Playing && !Animating && v.Idle(pos) < .5) Dirty = true;
    }
    protected override void Draw(float dt)
    {
        if (Film.On || Media.Playing) pos += Film.On ? 0 : dt; if (Film.On || Clock.Now - asked > 240) { asked = Clock.Now; double at = Media.Where().at, off = at - pos; pos = Math.Abs(off) > .30 || Film.On || !Media.Playing ? at : pos + off * .12; } // players only say where they are now and then, and not to the millisecond
        Ease(here, dt); (v.W, v.H, v.S) = (W / S, H / S, S); v.Look = Config.I.LyricLook; v.Tone = Config.I.MusicColour >= 0 ? Config.I.MusicColour : Media.Tone; v.Song(Lyrics.Lines); double t = pos + .14; if (v.Idle(t) > 0) v.Bright = Bright(); else if (!bright) { bright = true; v.Bright = Bright(); }
        inked = true; if (v.Any) v.Draw(t, here.V); double rest = v.Idle(t); if (Film.On || Media.Playing && rest <= 0) Animating = true; else if (Media.Playing && rest < 50 && !waiting) { waiting = true; Ui.After((int)(rest * 1000), () => { waiting = false; if (Media.Playing) { pos = Media.Where().at; asked = Clock.Now; } Dirty = true; }); }
    }
    bool waiting, bright; bool Bright() => D.Brightness(X + W / 4, Y + H / 3, W / 2, H / 3) > .60f;
    /// <summary>For the test bench: puts one out, or takes it away.</summary>
    public static void Bench() { if (!On) { foreach (var s in All_) s.HideNow(); return; } if (All_.Count == 0) All_.Add(new Singer(Gpu.Main, 0)); All_[0].Show(); All_[0].here.Snap(1); All_[0].Dirty = true; }
}
