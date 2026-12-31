using System.Runtime.InteropServices;

namespace Flipside;

/// <summary>
/// Opens search when the Windows key is tapped on its own. Shortcuts such as Win+E, Win+D and Win+L keep working,
/// because no key press is ever swallowed: a harmless unused key is added so Windows doesn't also try to open Start.
/// </summary>
public static class WinKey
{
    delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
    [DllImport("user32", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
    [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("user32")] static extern short GetAsyncKeyState(int k);
    [StructLayout(LayoutKind.Sequential)] struct KB { public uint vk, scan, flags, time; public IntPtr extra; }
    static readonly HookProc proc = Hook; static readonly IntPtr Mine = 0x464C4950; const int Mask = 0xE8;
    static bool down, alone, muted; static uint last; static bool started;

    public static void Start()
    {
        if (started) return; started = true;
        // its own thread, so a busy moment in the dock can never slow down typing
        new Thread(() =>
        {
            if (SetWindowsHookEx(13, proc, N.GetModuleHandle(null), 0) == 0) { Log.Write("windows key: hook failed " + Marshal.GetLastWin32Error()); return; }
            while (GetMessage(out _, 0, 0, 0) > 0) { }
        }) { IsBackground = true, Name = "windows key", Priority = ThreadPriority.Highest }.Start();
    }
    static bool Held(int k) => (GetAsyncKeyState(k) & 0x8000) != 0;
    static IntPtr Hook(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && Island.Takes && Marshal.ReadInt32(l) is var v and >= 0xAD and <= 0xAF)
        {
            // the Island shows the volume, so Windows never hears about these keys and doesn't put its own picture on top
            bool on = (int)w is 0x100 or 0x104; if (v == 0xAD) { if (on && !muted) Sound.Step(0); muted = on; } else if (on) Sound.Step(v == 0xAF ? 1 : -1); return 1;
        }
        // Print Screen, or Win+Shift+S: Windows only hears about the key once Flipside can be seen
        if (code >= 0 && ((int)w is 0x100 or 0x104) && Marshal.ReadInt32(l) is var c && (c == 0x2C || c == 0x53 && Held(0x10) && (Held(0x5B) || Held(0x5C)))) Snap.Show();
        if (code >= 0 && Config.I.WinKeySearch)
        {
            var k = Marshal.PtrToStructure<KB>(l); bool press = (int)w is 0x100 or 0x104;
            if (k.extra != Mine)
            {
                if (k.vk is 0x5B or 0x5C)
                {
                    if (press)
                    {
                        if (!down || k.time - last > 1500) { down = true; alone = !Held(0x10) && !Held(0x11) && !Held(0x12); }
                        last = k.time;
                    }
                    else { bool go = down && alone; down = false; if (go) { Tap(); Ui.Post(() => App.Search.Toggle()); } } // sent from in here, the extra key lands just before the release
                }
                else if (press) alone = false;
            }
        }
        return CallNextHookEx(0, code, w, l);
    }
    static void Tap()
    {
        INPUT K(uint f) => new() { type = 1, ki = new KEYBDINPUT { wVk = Mask, dwFlags = f, extra = Mine } }; N.SendInput(2, new[] { K(0), K(2) }, 40);
    }
}
