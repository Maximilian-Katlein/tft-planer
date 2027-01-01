using System.Runtime.InteropServices;

namespace TFTPlaner;

internal static class NativeWin32
{
    public const int WM_HOTKEY = 0x0312;
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_NOREPEAT = 0x4000;

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_LAYERED = 0x00080000;

    private const int DWMWA_CLOAKED = 14;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder text, int max);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);

    [DllImport("user32.dll")]
    private static extern bool GetWindowDisplayAffinity(IntPtr hWnd, out uint affinity);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out int value, int size);

    public static bool IsCloaked(IntPtr hWnd) =>
        DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;

    public static bool IsExcludedFromCapture(IntPtr hWnd) =>
        GetWindowDisplayAffinity(hWnd, out uint affinity) && affinity == WDA_EXCLUDEFROMCAPTURE;

    public static string ClassName(IntPtr hWnd)
    {
        var sb = new System.Text.StringBuilder(256);
        return GetClassName(hWnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    public static System.Drawing.Rectangle ClientBounds(IntPtr hWnd)
    {
        var origin = new POINT();
        if (!GetClientRect(hWnd, out var r) || !ClientToScreen(hWnd, ref origin)) return System.Drawing.Rectangle.Empty;
        return new System.Drawing.Rectangle(origin.X, origin.Y, r.Right - r.Left, r.Bottom - r.Top);
    }

    public static System.Drawing.Rectangle OuterBounds(IntPtr hWnd) =>
        GetWindowRect(hWnd, out var r) ? System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : System.Drawing.Rectangle.Empty;

    public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    public const uint VK_LEFT = 0x25;
    public const uint VK_UP = 0x26;
    public const uint VK_RIGHT = 0x27;
    public const uint VK_DOWN = 0x28;
    public const uint VK_A = 0x41;
    public const uint VK_B = 0x42;
    public const uint VK_F = 0x46;
    public const uint VK_H = 0x48;
    public const uint VK_L = 0x4C;
    public const uint VK_P = 0x50;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;

    public delegate void WinEventProc(IntPtr hook, uint ereignis, IntPtr hWnd, int objekt, int kind, uint thread, uint zeit);

    [DllImport("user32.dll")]
    public static extern IntPtr SetWinEventHook(uint von, uint bis, IntPtr modul, WinEventProc rueckruf, uint prozess, uint thread, uint art);

    [DllImport("user32.dll")]
    public static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out System.Drawing.Point punkt);

    public static System.Drawing.Point? Klickpunkt() => (GetAsyncKeyState(1) & 0x8000) != 0 && GetCursorPos(out var p) ? p : null;

    public static bool RechteTaste() => (GetAsyncKeyState(2) & 0x8000) != 0;

    public static System.Drawing.Point? Zeiger() => GetCursorPos(out var p) ? p : null;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    public static long GetExStyle(IntPtr hWnd) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, GWL_EXSTYLE).ToInt64() : GetWindowLong32(hWnd, GWL_EXSTYLE);

    public static void SetExStyle(IntPtr hWnd, long style)
    {
        if (IntPtr.Size == 8)
            SetWindowLongPtr64(hWnd, GWL_EXSTYLE, new IntPtr(style));
        else
            SetWindowLong32(hWnd, GWL_EXSTYLE, (int)style);
    }

    public static void ApplyOverlayFlags(IntPtr hWnd, bool clickThrough)
    {
        long style = GetExStyle(hWnd);
        style |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
        if (clickThrough)
            style |= WS_EX_TRANSPARENT;
        else
            style &= ~WS_EX_TRANSPARENT;
        SetExStyle(hWnd, style);
    }

    public static void ExcludeFromScreenCapture(IntPtr hWnd)
    {
        try
        {
            SetWindowDisplayAffinity(hWnd, WDA_EXCLUDEFROMCAPTURE);
        }
        catch { }
    }
}
