using System.Runtime.InteropServices;
using System.Text;

namespace Flipside;

[StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
[StructLayout(LayoutKind.Sequential)]
public struct RECT
{
    public int L, T, R, B;
    public RECT(int l, int t, int r, int b) { L = l; T = t; R = r; B = b; }
    public int W => R - L; public int H => B - T;
    public bool Hits(RECT o) => L < o.R && R > o.L && T < o.B && B > o.T;
}
[StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct WNDCLASSEX
{
    public int cbSize; public uint style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra;
    public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm;
}
[StructLayout(LayoutKind.Sequential)] public struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }
[StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage; public uint uEdge; public RECT rc; public IntPtr lParam; }
[StructLayout(LayoutKind.Sequential)] public struct TRACKMOUSEEVENT { public int cbSize; public uint dwFlags; public IntPtr hwndTrack; public uint dwHoverTime; }
[StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
[StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
[StructLayout(LayoutKind.Sequential)] public struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
[StructLayout(LayoutKind.Sequential)] public struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
[StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPels, biYPels, biClrUsed, biClrImportant; }
[StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
[StructLayout(LayoutKind.Explicit, Size = 40)] public struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT ki; }
[StructLayout(LayoutKind.Sequential, Pack = 4)] public struct PROPERTYKEY { public Guid fmtid; public uint pid; }
[StructLayout(LayoutKind.Sequential)] public struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p, p2; }
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct SHQUERYRBINFO { public int cbSize; public long i64Size, i64NumItems; }

[ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm); }

[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IPropertyStore
{
    [PreserveSig] int GetCount(out uint c);
    [PreserveSig] int GetAt(uint i, out PROPERTYKEY k);
    [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v);
    [PreserveSig] int SetValue(ref PROPERTYKEY k, ref PROPVARIANT v);
    [PreserveSig] int Commit();
}

[ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IShellLinkW
{
    void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int cch, IntPtr fd, uint flags);
    void GetIDList(out IntPtr ppidl); void SetIDList(IntPtr pidl);
    void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
    void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
    void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
    void GetHotkey(out short w); void SetHotkey(short w); void GetShowCmd(out int i); void SetShowCmd(int i);
    void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch, out int i); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
    void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint r); void Resolve(IntPtr h, uint f); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
}
[ComImport, Guid("0000010b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IPersistFile { void GetClassID(out Guid g); [PreserveSig] int IsDirty(); void Load([MarshalAs(UnmanagedType.LPWStr)] string f, uint m); void Save([MarshalAs(UnmanagedType.LPWStr)] string f, bool r); void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string f); void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string f); }
[ComImport, Guid("00021401-0000-0000-C000-000000000046")] public class ShellLink { }

public static class N
{
    public delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObj, int idChild, uint thread, uint time);

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassEx(ref WNDCLASSEX c);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32")] public static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint r);
    [DllImport("user32")] public static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32")] public static extern uint MsgWaitForMultipleObjectsEx(uint n, IntPtr[] h, uint ms, uint mask, uint flags);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32")] public static extern bool ShowWindowAsync(IntPtr h, int c);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
    [DllImport("user32")] public static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
    [DllImport("gdi32")] public static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32")] public static extern int CombineRgn(IntPtr d, IntPtr a, IntPtr b, int mode);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr h);
    [DllImport("user32")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32")] public static extern short GetKeyState(int k);
    [DllImport("user32")] public static extern IntPtr LoadCursor(IntPtr i, IntPtr n);
    [DllImport("user32")] public static extern IntPtr SetCursor(IntPtr c);
    [DllImport("user32")] public static extern IntPtr SetCapture(IntPtr h);
    [DllImport("user32")] public static extern bool ReleaseCapture();
    [DllImport("user32")] public static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT t);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32")] public static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32")] public static extern IntPtr SetFocus(IntPtr h);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32")] public static extern IntPtr GetWindow(IntPtr h, uint c);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] public static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32")] public static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string n);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, string l, uint f, uint ms, out IntPtr r);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool SendNotifyMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
    [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, WinEventProc p, uint pid, uint tid, uint f);
    [DllImport("user32")] public static extern uint SendInput(uint n, INPUT[] i, int cb);
    [DllImport("user32")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32")] public static extern IntPtr MonitorFromPoint(POINT p, uint f);
    [DllImport("user32")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct MONITORINFOEX { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; }
    [DllImport("user32", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoEx(IntPtr m, ref MONITORINFOEX i);
    delegate bool MonProc(IntPtr m, IntPtr dc, IntPtr r, IntPtr l); [DllImport("user32")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonProc p, IntPtr l);
    /// <summary>Every screen Windows shows the desktop on right now, by name.</summary>
    public static Dictionary<string, RECT> Screens()
    {
        var all = new Dictionary<string, RECT>(); MonProc each = (m, _, _, _) => { var i = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() }; if (GetMonitorInfoEx(m, ref i)) all[i.Name] = i.rcMonitor; return true; };
        EnumDisplayMonitors(0, 0, each, 0); GC.KeepAlive(each); return all;
    }
    [DllImport("user32")] public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32")] public static extern bool LockWorkStation();
    [DllImport("user32")] public static extern bool GetIconInfo(IntPtr h, out ICONINFO i);
    [DllImport("user32")] public static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr br, int flags);
    [DllImport("user32")] public static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint m, uint a, IntPtr p);
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr h);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint u, out IntPtr bits, IntPtr s, uint o);
    [DllImport("gdi32")] public static extern int GetObject(IntPtr h, int c, out BITMAP b);
    [DllImport("gdi32")] public static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint s, uint n, byte[] bits, ref BITMAPINFOHEADER bi, uint u);
    [DllImport("dwmapi")] public static extern int DwmFlush();
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int cb);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT v, int cb);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int cb);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string n);
    [DllImport("kernel32")] public static extern IntPtr CreateEvent(IntPtr a, bool manual, bool init, string n);
    [DllImport("kernel32")] public static extern bool SetEvent(IntPtr h);
    [DllImport("kernel32")] public static extern IntPtr OpenProcess(uint a, bool i, uint pid);
    [DllImport("kernel32")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr h, uint f, StringBuilder s, ref int n);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern int GetApplicationUserModelId(IntPtr h, ref int n, StringBuilder s);
    [DllImport("shell32")] public static extern IntPtr SHAppBarMessage(uint m, ref APPBARDATA d);
    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)] public static extern void SHCreateItemFromParsingName(string p, IntPtr b, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory o);
    [DllImport("shell32", PreserveSig = true)] public static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore s);
    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = true)] public static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr b, int flags, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore s);
    [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO i);
    [DllImport("shell32", CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBin(IntPtr h, string root, uint f);
    [DllImport("ole32")] public static extern int PropVariantClear(ref PROPVARIANT v);
    [DllImport("powrprof")] public static extern bool SetSuspendState(bool hib, bool force, bool wake);
    [DllImport("winmm")] public static extern uint timeBeginPeriod(uint p);

    public static readonly IntPtr TOPMOST = new(-1);
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_SHOW = 0x40, SWP_HIDE = 0x80;

    public static string Text(IntPtr h) { int n = GetWindowTextLength(h); if (n <= 0) return ""; var s = new StringBuilder(n + 2); GetWindowText(h, s, n + 1); return s.ToString(); }
    public static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
    public static bool Cloaked(IntPtr h) => DwmGetWindowAttribute(h, 14, out int c, 4) == 0 && c != 0;
    public static RECT Frame(IntPtr h) { if (DwmGetWindowAttribute(h, 9, out RECT r, 16) != 0) GetWindowRect(h, out r); return r; }

    /// <summary>Presses a key chord, e.g. Keys(0x11, 0x43) for Ctrl+C.</summary>
    public static void Keys(params int[] vk)
    {
        var l = new List<INPUT>();
        foreach (var k in vk) l.Add(Key(k, false));
        foreach (var k in vk.Reverse()) l.Add(Key(k, true));
        SendInput((uint)l.Count, l.ToArray(), 40);
        static INPUT Key(int k, bool up) => new()
        {
            type = 1,
            ki = new KEYBDINPUT { wVk = (ushort)k, dwFlags = (up ? 2u : 0) | (k is 0x5B or 0x5C or >= 0x21 and <= 0x2E ? 1u : 0) }
        };
    }

    /// <summary>Whether this window belongs to a program that runs as administrator, such as Task Manager or the Registry Editor. Windows ignores most of what others ask of those.</summary>
    public static bool Higher(IntPtr h)
    {
        GetWindowThreadProcessId(h, out uint pid); var p = OpenProcess(0x400, false, pid); if (p != 0) { CloseHandle(p); return false; } p = OpenProcess(0x1000, false, pid); if (p != 0) CloseHandle(p); return p != 0;
    }
    /// <summary>Minimises (6), maximises (3) or restores (9) a window. A program that runs as administrator only listens when it's asked the way its own title bar does.</summary>
    public static void Set(IntPtr h, int how) { if (Higher(h)) PostMessage(h, 0x112, how == 6 ? 0xF020 : how == 3 ? 0xF030 : 0xF120, 0); else ShowWindowAsync(h, how); }
    public static void Close(IntPtr h) { if (Higher(h)) PostMessage(h, 0x112, 0xF060, 0); else PostMessage(h, 0x10, 0, 0); }

    public static void Focus(IntPtr h)
    {
        if (h == IntPtr.Zero) return;
        if (IsIconic(h)) Set(h, 9);
        if (!SetForegroundWindow(h) || GetForegroundWindow() != h)
        {
            // Windows only hands over focus to a process that owns the last input; a harmless key-up claims it.
            var up = new INPUT { type = 1, ki = new KEYBDINPUT { wVk = 0xE8, dwFlags = 2 } };
            SendInput(1, new[] { up }, 40);
            SetForegroundWindow(h);
        }
    }

    public static void Open(string file, string args = null)
    {
        Task.Run(() =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, args ?? "") { UseShellExecute = true }); }
            catch (Exception e) { Log.Write("open " + file + ": " + e.Message); }
        });
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SHELLEXECUTEINFO { public int cbSize; public uint fMask; public IntPtr hwnd; public string lpVerb, lpFile, lpParameters, lpDirectory; public int nShow; public IntPtr hInstApp, lpIDList; public string lpClass; public IntPtr hkeyClass; public uint dwHotKey; public IntPtr hIcon, hProcess; }
    [DllImport("shell32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO i);
    /// <summary>Opens something as administrator, after Windows has asked. Says on the main thread whether it was started. "No" is just an answer, so it isn't written down as a mistake.</summary>
    public static void OpenAsAdmin(string file, IntPtr asker, Action<bool> then)
    {
        // Flipside's panels never take the focus, and when a program in the background asks, Windows only flashes a button on the taskbar. So step to the front first, and give the focus back afterwards.
        var was = GetForegroundWindow(); Focus(asker); void Back() { if (was != 0 && GetForegroundWindow() == asker) SetForegroundWindow(was); }
        var t = new System.Threading.Thread(() =>
        {
            var i = new SHELLEXECUTEINFO { cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(), fMask = 0x100 | 0x400, hwnd = asker, lpVerb = "runas", lpFile = file, nShow = 1 }; // wait for the answer, and no error boxes
            bool ok = ShellExecuteEx(ref i); int e = Marshal.GetLastWin32Error(); if (!ok && e != 1223) Log.Write("open as administrator " + file + ": " + new System.ComponentModel.Win32Exception(e).Message); // 1223: said no
            Ui.Post(() => { if (ok) Ui.After(1500, Back); else Back(); then(ok); }); // a new window gets a moment to come to the front by itself
        }) { IsBackground = true, Name = "administrator" }; t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start();
    }
}

public static class Log
{
    static readonly object L = new();
    static readonly string File = Path.Combine(Config.Dir, "flipside.log");
    public static void Write(string s)
    {
        lock (L) try
            {
                if (System.IO.File.Exists(File) && new FileInfo(File).Length > 400_000) System.IO.File.Delete(File);
                System.IO.File.AppendAllText(File, $"{DateTime.Now:HH:mm:ss.fff} {s}\r\n");
            }
            catch { }
    }
}
