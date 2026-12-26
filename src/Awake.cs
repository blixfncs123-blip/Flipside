using System.Runtime.InteropServices;

namespace Flipside;

/// <summary>Keep Awake: asks Windows not to sleep or turn the screen off until it's switched off again, Flipside is quit or the PC restarts.</summary>
public static class Awake
{
    [DllImport("kernel32")] static extern uint SetThreadExecutionState(uint f);
    public static bool On { get; private set; }
    /// <summary>When this PC was turned on. Flipside restarting by itself keeps Keep Awake on, turning the PC on again doesn't.</summary>
    static long Boot => (DateTime.UtcNow.Ticks - Environment.TickCount64 * TimeSpan.TicksPerMillisecond) / TimeSpan.TicksPerSecond;
    public static void Start() { if (Config.I.AwakeSince == 0) return; if (Math.Abs(Config.I.AwakeSince - Boot) < 120) Set(true); else { Config.I.AwakeSince = 0; Config.Save(); } }
    public static void Toggle() => Set(!On);
    /// <summary>Windows ties the request to the thread that made it, so it's always made on the main one.</summary>
    public static void Set(bool on)
    {
        if (Environment.CurrentManagedThreadId != App.UiThread) { Ui.Post(() => Set(on)); return; }
        if (Film.On) { On = on; return; }
        if (SetThreadExecutionState(on ? 0x80000003u : 0x80000000u) == 0) { Log.Write("keep awake: Windows said no"); on = false; }
        On = on; long since = on ? Boot : 0; if (Config.I.AwakeSince != since) { Config.I.AwakeSince = since; Config.Save(); }
        App.RedrawAll();
    }
}
