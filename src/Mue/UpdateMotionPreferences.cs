using System.Runtime.InteropServices;

namespace Mue;

/// <summary>Préférence système, relue avant chaque animation (Windows et macOS).</summary>
public static class UpdateMotionPreferences
{
    public static bool ReduceMotion
    {
        get
        {
            if (OperatingSystem.IsWindows()) return SystemParametersInfo(0x1042, 0, out var enabled, 0) && !enabled;
            if (OperatingSystem.IsMacOS())
            {
                // NSWorkspace.accessibilityDisplayShouldReduceMotion ; AppKit est déjà chargé par l'hôte UI.
                var workspace = Send(GetClass("NSWorkspace"), Selector("sharedWorkspace"));
                return workspace != IntPtr.Zero && SendBool(workspace, Selector("accessibilityDisplayShouldReduceMotion"));
            }
            return false;
        }
    }
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint param, [MarshalAs(UnmanagedType.Bool)] out bool value, uint flags);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_getClass")]
    private static extern IntPtr GetClass(string name);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "sel_registerName")]
    private static extern IntPtr Selector(string name);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr target, IntPtr selector);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SendBool(IntPtr target, IntPtr selector);
}
