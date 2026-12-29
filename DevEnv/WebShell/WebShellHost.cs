using System.IO;
using DevEnv.Host.Infrastructure;
using Forms = System.Windows.Forms;

namespace DevEnv.Host.WebShell;

/// <summary>
/// Vue 主窗口宿主：单实例、单 WebView2。热键、二次启动、DEVENV_START_PAGE
/// 都从这里打开；用户关闭主窗口时触发 <see cref="MainWindowClosed"/> 退出进程。
/// </summary>
public static class WebShellHost
{
    private static readonly TimeSpan StartMenuDismissDelay = TimeSpan.FromMilliseconds(120);

    private static WebShellWindow? _window;
    private static Forms.Timer? _pendingOpenTimer;
    private static bool _enabled;

    /// <summary>用户关闭主窗口（不是退出流程调用 <see cref="Close"/>）。宿主据此退出进程。</summary>
    public static event Action? MainWindowClosed;

    /// <summary>主界面是否已启用 Vue 壳。2.0 起由 App 启动时固定启用。</summary>
    public static bool IsEnabled => _enabled;

    public static WebShellWindow? Window => _window;

    public static void Enable() => _enabled = true;

    /// <summary>启动后在后台把窗口与 SPA 预热好；失败由调用方记录，不阻塞启动。</summary>
    public static async Task PrewarmAsync(TimeSpan? timeout = null)
    {
        WebShellWindow window = EnsureWindow();
        window.Prewarm();
        await window.InitializeAsync().ConfigureAwait(true);
        await window.WaitUntilReadyAsync(timeout ?? TimeSpan.FromSeconds(20)).ConfigureAwait(true);
    }

    /// <summary>打开（或前置）主窗口。开始菜单在前台时先让它收起，避免压在 SPA 上面。</summary>
    public static void Open(string? route = null)
    {
        if (ShellStartMenu.DismissIfOpen())
        {
            ScheduleOpen(route);
            return;
        }

        OpenCore(route);
    }

    private static void ScheduleOpen(string? route)
    {
        CancelPendingOpen();
        var timer = new Forms.Timer
        {
            Interval = (int)StartMenuDismissDelay.TotalMilliseconds,
        };
        _pendingOpenTimer = timer;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
            if (!ReferenceEquals(_pendingOpenTimer, timer))
                return;
            _pendingOpenTimer = null;
            OpenCore(route);
        };
        timer.Start();
    }

    private static void CancelPendingOpen()
    {
        if (_pendingOpenTimer is null)
            return;
        _pendingOpenTimer.Stop();
        _pendingOpenTimer.Dispose();
        _pendingOpenTimer = null;
    }

    private static void OpenCore(string? route)
    {
        CancelPendingOpen();
        WebShellWindow window = EnsureWindow();
        if (!string.IsNullOrWhiteSpace(route))
            window.SetRoute(route);
        window.ShowAndActivate();
    }

    /// <summary>退出流程调用：关闭并释放 WebView2。</summary>
    public static void Close()
    {
        CancelPendingOpen();
        WebShellWindow? window = _window;
        _window = null;
        if (window is null)
            return;

        try
        {
            window.Close();
        }
        catch
        {
            // 已在退出路径
        }
    }

    /// <summary>为图标服务预留：登记一个允许 files.local 读取的文件。</summary>
    public static void AuthorizeFile(string path) => EnsureWindow().FileServer?.Authorize(path);

    /// <summary>把 DEVENV_START_PAGE 的旧页面 id 映射成 SPA 路由。</summary>
    public static string RouteForStartPage(string? pageId)
    {
        if (string.IsNullOrWhiteSpace(pageId))
            return "/";

        string id = pageId.Trim().TrimStart('/');
        if (id.Equals("devenv", StringComparison.OrdinalIgnoreCase)
            || id.Equals("lava", StringComparison.OrdinalIgnoreCase))
            return "/" + id.ToLowerInvariant();
        if (id.Equals("settings", StringComparison.OrdinalIgnoreCase))
            return "/settings";
        if (id.Equals("about", StringComparison.OrdinalIgnoreCase))
            return "/about";
        if (id.Equals("tools", StringComparison.OrdinalIgnoreCase)
            || id.Equals("builtin", StringComparison.OrdinalIgnoreCase)
            || id.Equals("utility", StringComparison.OrdinalIgnoreCase)
            || id.Equals("maintenance", StringComparison.OrdinalIgnoreCase)
            || id.Equals("system", StringComparison.OrdinalIgnoreCase))
            return "/";
        if (ToolCatalog.IsTool(id))
            return "/tools/" + id;
        return "/";
    }

    private static WebShellWindow EnsureWindow()
    {
        if (_window is not null)
            return _window;

        var window = new WebShellWindow();
        window.FormClosed += (_, _) =>
        {
            // 窗口真被关闭后不能复用：清掉引用，下次 Show 会重建窗口。
            if (!ReferenceEquals(_window, window))
                return;
            _window = null;
            MainWindowClosed?.Invoke();
        };
        _window = window;

        return window;
    }
}
