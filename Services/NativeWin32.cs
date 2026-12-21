using System.Runtime.InteropServices;

namespace StageShield.Services;

internal static class NativeWin32
{
    internal const int SwHide = 0;
    internal const int SwShow = 5;
    internal const int SwMinimize = 6;
    internal const int SwRestore = 9;

    internal const uint AffinityNone = 0;
    internal const uint AffinityExcludeFromCapture = 0x11;

    internal const int WmHotKey = 0x0312;
    internal const uint AbmGetState = 0x04;
    internal const uint AbmSetState = 0x0A;
    internal const int AbsAutoHide = 0x01;

    internal delegate bool EnumWinCallback(IntPtr hwnd, IntPtr param);

    [DllImport("user32.dll")]
    internal static extern bool EnumWindows(EnumWinCallback callback, IntPtr param);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr FindWindow(string? className, string? title);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);

    [DllImport("user32.dll")]
    internal static extern bool ShowWindow(IntPtr hwnd, int cmd);

    [DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    internal static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    internal static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    [DllImport("user32.dll")]
    internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int vk);

    [DllImport("shell32.dll")]
    internal static extern uint SHAppBarMessage(uint msg, ref AppBarData data);

    [DllImport("shell32.dll")]
    internal static extern void SHAddToRecentDocs(uint flags, IntPtr value);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AppBarData
    {
        public int CbSize;
        public IntPtr Hwnd;
        public uint CallbackMsg;
        public uint Edge;
        public Rect Bounds;
        public int LParam;
    }
}
