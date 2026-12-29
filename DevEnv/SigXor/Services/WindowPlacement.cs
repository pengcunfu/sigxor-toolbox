using System.Runtime.InteropServices;
using DevEnv.Core.SigXor.Toolkit;

namespace DevEnv.Host.SigXor.Services;

/// <summary>原生窗口定位与前台辅助（纯 Win32 P/Invoke，不依赖 WPF）。</summary>
public static class WindowPlacement
{
    private const int GwlExStyle = -20;
    private const long WsExNoActivate = 0x08000000L;
    private const long WsExToolWindow = 0x00000080L;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpFrameChanged = 0x0020;
    private static readonly IntPtr HwndTopmost = new(-1);

    /// <summary>按物理像素设置窗口位置 / 尺寸（屏幕坐标系）。</summary>
    public static void SetPhysicalBounds(IntPtr hwnd, PixelRect bounds, bool activate = false)
    {
        if (hwnd == IntPtr.Zero)
            return;

        uint flags = SwpShowWindow | (activate ? 0 : SwpNoActivate);
        SetWindowPos(hwnd, HwndTopmost, bounds.X, bounds.Y, bounds.Width, bounds.Height, flags);
    }

    public static void SetNoActivate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;

        long style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        style |= WsExNoActivate | WsExToolWindow;
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(style));
    }

    /// <summary>切换 WS_EX_TOOLWINDOW：临时把窗口从任务栏 / Alt+Tab 隐藏，不重建句柄。</summary>
    public static void SetToolWindow(IntPtr hwnd, bool enabled)
    {
        if (hwnd == IntPtr.Zero)
            return;

        long style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        long updated = enabled ? (style | WsExToolWindow) : (style & ~WsExToolWindow);
        if (updated == style)
            return;

        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(updated));
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            SwpFrameChanged | SwpNoZOrder | SwpNoActivate | 0x0001 | 0x0002); // NOSIZE | NOMOVE
    }

    /// <summary>
    /// 强制把窗口拉到前台。从托盘 / 全局热键唤起时，后台进程直接 Activate 常被
    /// Windows 焦点规则拒绝通过。
    /// </summary>
    public static void ForceForeground(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;

        IntPtr foreground = GetForegroundWindow();
        uint foregroundThread = foreground != IntPtr.Zero
            ? GetWindowThreadProcessId(foreground, out _)
            : 0;
        uint targetThread = GetWindowThreadProcessId(hwnd, out _);
        uint currentThread = GetCurrentThreadId();

        bool attachedFg = false;
        bool attachedCur = false;
        try
        {
            if (foregroundThread != 0 && foregroundThread != targetThread)
                attachedFg = AttachThreadInput(foregroundThread, targetThread, true);
            if (currentThread != targetThread)
                attachedCur = AttachThreadInput(currentThread, targetThread, true);

            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attachedCur)
                AttachThreadInput(currentThread, targetThread, false);
            if (attachedFg)
                AttachThreadInput(foregroundThread, targetThread, false);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
}
