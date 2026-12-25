namespace Flipside;

/// <summary>The few things that are different on Windows 10: its fonts, its square windows and how it shares a picture of a window.</summary>
public static class Win
{
    /// <summary>True on Windows 10. Setting FLIPSIDE_AS_WINDOWS10=1 makes Windows 11 take the same paths, to test them.</summary>
    public static readonly bool Ten = Environment.OSVersion.Version.Build < 22000 || Environment.GetEnvironmentVariable("FLIPSIDE_AS_WINDOWS10") == "1";
    /// <summary>Version 2004 is the oldest one that can leave Flipside out of the picture its glass looks through.</summary>
    public static readonly bool TooOld = Environment.OSVersion.Version.Build < 19041;
    public static readonly string Text = Ten ? "Segoe UI" : "Segoe UI Variable Text", Icons = Ten ? "Segoe MDL2 Assets" : "Segoe Fluent Icons", Code = Ten ? "Consolas" : "Cascadia Mono";
    /// <summary>How round the corners of other programs' windows are.</summary>
    public static readonly float Corner = Ten ? 0 : 8;
}
