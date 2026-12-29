using System.Runtime.InteropServices;
using DevEnv.Core.Services;
using Forms = System.Windows.Forms;

namespace DevEnv.Host.Infrastructure;

/// <summary>
/// 把窗口放到鼠标所在显示器的工作区中心。
/// 多屏时不能只看主屏：热键 / 二次启动唤起时必须跟光标走。
/// </summary>
public static class CursorScreen
{
    private const uint MonitorDefaultToNearest = 2;
    private const int MdtEffectiveDpi = 0;

    /// <summary>鼠标所在屏的工作区（物理像素，已扣任务栏）。</summary>
    public static LauncherGeometry.Bounds GetWorkAreaPhysical()
    {
        GetCursorPos(out var point);
        Forms.Screen screen = Forms.Screen.FromPoint(new System.Drawing.Point(point.X, point.Y))
            ?? Forms.Screen.PrimaryScreen
            ?? Forms.Screen.AllScreens.FirstOrDefault()!;
        var area = screen is null
            ? new System.Drawing.Rectangle(0, 0, 1920, 1080)
            : screen.WorkingArea;
        return new LauncherGeometry.Bounds(area.Left, area.Top, area.Width, area.Height);
    }

    /// <summary>
    /// 把窗体摆到鼠标所在屏居中。仅在即将显示（或尚未可见）时调用；
    /// 已可见窗口不要挪，避免用户拖到别处后又被拽回去。
    /// </summary>
    /// <param name="form">目标窗体。</param>
    /// <param name="widthDip">宽度（DIP）；null 时用 <see cref="LauncherGeometry.Width"/>。</param>
    /// <param name="heightDip">高度（DIP）；null 时用 <see cref="LauncherGeometry.Height"/>。</param>
    public static void Center(Forms.Form form, double? widthDip = null, double? heightDip = null)
    {
        ArgumentNullException.ThrowIfNull(form);

        var area = GetWorkAreaPhysical();
        double scale = GetScaleForPoint((int)(area.Left + area.Width / 2), (int)(area.Top + area.Height / 2));
        if (scale <= 0) scale = 1.0;

        int width = PhysicalSize(widthDip ?? LauncherGeometry.Width, scale);
        int height = PhysicalSize(heightDip ?? LauncherGeometry.Height, scale);
        int left = (int)Math.Round(area.Left + (area.Width - width) / 2.0);
        int top = (int)Math.Round(area.Top + (area.Height - height) / 2.0);

        form.StartPosition = Forms.FormStartPosition.Manual;
        if (form.WindowState == Forms.FormWindowState.Minimized)
            form.WindowState = Forms.FormWindowState.Normal;

        form.Bounds = new System.Drawing.Rectangle(left, top, width, height);
    }

    /// <summary>窗体尚未显示时再居中到光标屏；已显示则不动。</summary>
    public static void CenterIfHidden(Forms.Form form, double? widthDip = null, double? heightDip = null)
    {
        if (form.Visible && form.WindowState != Forms.FormWindowState.Minimized)
            return;
        Center(form, widthDip, heightDip);
    }

    /// <summary>按已经计算好的物理尺寸把窗体居中到光标所在屏（不改变窗体大小）。</summary>
    public static void CenterPhysical(Forms.Form form, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(form);
        var area = GetWorkAreaPhysical();
        int left = (int)Math.Round(area.Left + (area.Width - width) / 2.0);
        int top = (int)Math.Round(area.Top + (area.Height - height) / 2.0);
        form.StartPosition = Forms.FormStartPosition.Manual;
        if (form.WindowState == Forms.FormWindowState.Minimized)
            form.WindowState = Forms.FormWindowState.Normal;
        form.Bounds = new System.Drawing.Rectangle(left, top, width, height);
    }

    public static int PhysicalSize(double dip, double scale)
    {
        int value = (int)Math.Round(dip * scale);
        return Math.Max(1, value);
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

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint pt, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);
}
