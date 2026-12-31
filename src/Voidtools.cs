using System.Runtime.InteropServices;
using System.Text;

namespace Flipside;

/// <summary>
/// Finds files through Everything (voidtools.com), a free program that knows the name of every file on the PC. It's asked the way it wants to be asked:
/// one Windows message with the words, one message back with the list. If it isn't open, or doesn't answer in time, the search falls back on Windows' own index.
/// </summary>
public static class Voidtools
{
    public record struct Item(string Path, string Name, bool Folder);
    [DllImport("user32")] static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint remove);
    [DllImport("user32")] static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32")] static extern uint MsgWaitForMultipleObjectsEx(uint n, IntPtr h, uint ms, uint wake, uint flags);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    const string Cls = "FlipsideFinder"; const int Answer = 0x464C; static readonly N.WndProc proc = Proc; static bool registered; static readonly object one = new(); static byte[] got; static uint asked; static long rest;
    /// <summary>The names its window can have. 1.5 adds its own version to it.</summary>
    static readonly string[] Names = { "EVERYTHING_TASKBAR_NOTIFICATION", "EVERYTHING_TASKBAR_NOTIFICATION_(1.5a)", "EVERYTHING_TASKBAR_NOTIFICATION_(1.5b)" };
    static IntPtr Window { get { foreach (var n in Names) if (N.FindWindow(n, null) is var h && h != 0) return h; return 0; } }
    /// <summary>Open, and done reading the disks.</summary>
    public static bool Ready => Window is var h && h != 0 && N.SendMessageTimeout(h, 0x400, 401, 0, 2, 150, out var r) != 0 && r != 0;

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        if (m != 0x4A) return N.DefWindowProc(h, m, w, l);
        var c = Marshal.PtrToStructure<COPYDATASTRUCT>(l); if ((long)c.dwData != Answer + asked || c.cbData < 20) return 0; var b = new byte[c.cbData]; Marshal.Copy(c.lpData, b, 0, b.Length); got = b; return 1;
    }

    /// <summary>The words, each on its own so their order doesn't matter, without the places nobody looks for things in.</summary>
    static string Words(string t, bool begins)
    {
        var w = t.Replace('"', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries); if (w.Length == 0) return null;
        return (begins ? $"startwith:\"{string.Join(' ', w)}\"" : string.Join(' ', w.Select(x => $"\"{x}\""))) + @" !""\AppData\"" !""\node_modules\"" !""\$"" !""\.git\"" !""C:\Windows\"" !""\ProgramData\"" !""*.lnk""";
    }

    /// <summary>What it found: names that begin with the words first, then the newest. Null means it can't be asked right now.</summary>
    public static List<Item> Find(string t, int most = 60)
    {
        lock (one)
        {
            if (Environment.TickCount64 < rest) return null; var to = Ready ? Window : 0; if (to == 0) return null; string all = Words(t, false); if (all == null) return new();
            if (!registered) { registered = true; var wc = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = N.GetModuleHandle(null), lpszClassName = Cls }; N.RegisterClassEx(ref wc); }
            var me = N.CreateWindowEx(0, Cls, "", 0x80000000, 0, 0, 0, 0, 0, 0, N.GetModuleHandle(null), 0); if (me == 0) return null;
            try
            {
                var a = Ask(to, me, Words(t, true), most / 2); if (a == null) return null; var b = Ask(to, me, all, most); if (b == null) return null;
                return a.Concat(b).DistinctBy(i => i.Path, StringComparer.OrdinalIgnoreCase).ToList();
            }
            finally { DestroyWindow(me); }
        }
    }

    static List<Item> Ask(IntPtr to, IntPtr me, string words, int most)
    {
        got = null; asked++; var s = Encoding.Unicode.GetBytes(words + "\0"); var q = new byte[28 + s.Length]; void Put(int at, uint v) => BitConverter.TryWriteBytes(q.AsSpan(at), v);
        Put(0, (uint)(long)me); Put(4, Answer + asked); Put(16, (uint)most); Put(20, 1 | 2); Put(24, 14); s.CopyTo(q, 28); // the name and the folder, newest first
        var p = Marshal.AllocHGlobal(q.Length); var cp = Marshal.AllocHGlobal(Marshal.SizeOf<COPYDATASTRUCT>());
        try
        {
            Marshal.Copy(q, 0, p, q.Length); Marshal.StructureToPtr(new COPYDATASTRUCT { dwData = 18, cbData = q.Length, lpData = p }, cp, false); if (N.SendMessageTimeout(to, 0x4A, me, cp, 2, 400, out var ok) == 0 || ok == 0) return null;
            long until = Environment.TickCount64 + 700; while (got == null) { long left = until - Environment.TickCount64; if (left <= 0) { rest = Environment.TickCount64 + 30_000; Log.Write("Everything didn't answer, Windows' search takes over for a while"); return null; } while (PeekMessage(out var m, 0, 0, 0, 1)) DispatchMessage(ref m); if (got == null) MsgWaitForMultipleObjectsEx(0, 0, (uint)Math.Min(left, 50), 0x4FF, 4); }
            return Read(got);
        }
        finally { Marshal.FreeHGlobal(p); Marshal.FreeHGlobal(cp); }
    }

    /// <summary>Takes the answer apart. Every place in it is checked, because it comes from another program.</summary>
    static List<Item> Read(byte[] b)
    {
        var l = new List<Item>(); int U(int at) => at >= 0 && at <= b.Length - 4 ? BitConverter.ToInt32(b, at) : -1; if (U(12) != 3) return l;
        string S(ref int at) { int n = U(at); if (n < 0 || n > 33000 || at + 4 + (long)n * 2 > b.Length) return null; var s = Encoding.Unicode.GetString(b, at + 4, n * 2); at += 6 + n * 2; return s; }
        for (int i = 0, n = Math.Min(U(4), (b.Length - 20) / 8); i < n; i++) { int f = U(20 + i * 8), at = U(24 + i * 8); if (at < 20) continue; var name = S(ref at); var dir = name == null ? null : S(ref at); if (string.IsNullOrEmpty(name) || dir == null) continue; l.Add(new Item(dir.Length == 0 ? name + "\\" : Path.Combine(dir, name), name, (f & 1) != 0)); }
        return l;
    }
}
