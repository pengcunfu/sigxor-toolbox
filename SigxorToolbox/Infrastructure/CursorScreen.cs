using System.Runtime.InteropServices;
using System.Windows;
using SigxorToolbox.Core.Services;

namespace SigxorToolbox.Host.Infrastructure;

/// <summary>
/// 把 WPF 窗口放到鼠标所在显示器的工作区中心（DIP）。
/// 多屏时 <see cref="SystemParameters.WorkArea"/> 只描述主屏，热键 / 二次启动唤起必须跟光标走。
/// 屏幕几何全部走 Win32，不依赖 WinForms 的 Screen。
/// </summary>
public static class CursorScreen
{
    private const uint MonitorDefaultToNearest = 2;
    private const int MdtEffectiveDpi = 0;

    /// <summary>鼠标所在屏的工作区（DIP，已扣任务栏）。</summary>
    public static LauncherGeometry.Bounds GetWorkAreaDip()
    {
        var area = GetWorkAreaPhysical();
        double scale = GetScaleForPoint(
            (int)(area.Left + area.Width / 2),
            (int)(area.Top + area.Height / 2));
        if (scale <= 0)
            scale = 1.0;
        return new LauncherGeometry.Bounds(
            area.Left / scale,
            area.Top / scale,
            area.Width / scale,
            area.Height / scale);
    }

    /// <summary>鼠标所在屏的工作区（物理像素，已扣任务栏）。</summary>
    public static LauncherGeometry.Bounds GetWorkAreaPhysical()
    {
        if (!GetCursorPos(out NativePoint point))
            return new LauncherGeometry.Bounds(0, 0, 1920, 1080);

        IntPtr monitor = MonitorFromPoint(point, MonitorDefaultToNearest);
        if (monitor != IntPtr.Zero)
        {
            var info = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                return new LauncherGeometry.Bounds(
                    info.Work.Left,
                    info.Work.Top,
                    info.Work.Right - info.Work.Left,
                    info.Work.Bottom - info.Work.Top);
            }
        }

        return new LauncherGeometry.Bounds(0, 0, 1920, 1080);
    }

    /// <summary>
    /// 把窗口摆到鼠标所在屏居中。仅在即将显示（或尚未可见）时调用；
    /// 已可见窗口不要挪，避免用户拖到别处后又被拽回去。
    /// </summary>
    /// <param name="window">目标窗口。</param>
    /// <param name="widthDip">宽度（DIP）；null 时用窗口当前宽度或 <see cref="LauncherGeometry.Width"/>。</param>
    /// <param name="heightDip">高度（DIP）；null 时用窗口当前高度或 <see cref="LauncherGeometry.Height"/>。</param>
    public static void Center(Window window, double? widthDip = null, double? heightDip = null)
    {
        ArgumentNullException.ThrowIfNull(window);

        double width = ResolveSize(widthDip ?? window.Width, window.ActualWidth, LauncherGeometry.Width);
        double height = ResolveSize(heightDip ?? window.Height, window.ActualHeight, LauncherGeometry.Height);
        var area = GetWorkAreaDip();

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;

        window.Width = width;
        window.Height = height;
        window.Left = Math.Round(area.Left + (area.Width - width) / 2);
        window.Top = Math.Round(area.Top + (area.Height - height) / 2);
    }

    /// <summary>窗口尚未显示时再居中到光标屏；已显示则不动。</summary>
    public static void CenterIfHidden(Window window, double? widthDip = null, double? heightDip = null)
    {
        if (window.IsVisible && window.WindowState != WindowState.Minimized)
            return;
        Center(window, widthDip, heightDip);
    }

    private static double ResolveSize(double preferred, double actual, double fallback)
    {
        if (!double.IsNaN(preferred) && !double.IsInfinity(preferred) && preferred > 0)
            return preferred;
        if (!double.IsNaN(actual) && !double.IsInfinity(actual) && actual > 0)
            return actual;
        return fallback;
    }

    /// <summary>光标所在位置的显示器缩放比例（1.0 = 96 DPI）。</summary>
    public static double GetScaleForPoint(int x, int y)
    {
        try
        {
            IntPtr monitor = MonitorFromPoint(new NativePoint(x, y), MonitorDefaultToNearest);
            if (monitor == IntPtr.Zero)
                return 1.0;
            if (GetDpiForMonitor(monitor, MdtEffectiveDpi, out uint dpiX, out _) != 0 || dpiX == 0)
                return 1.0;
            return dpiX / 96.0;
        }
        catch
        {
            return 1.0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;

        public NativePoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int CbSize;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint pt, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);
}
