using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using DevEnv.Core;
using DevEnv.Core.Services;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.SigXor.Services;
using DevEnv.Host.WebView;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Forms = System.Windows.Forms;

namespace DevEnv.Host.WebShell;

/// <summary>
/// 产品主窗口（Vue 壳）：系统标题栏 + 一个 WebView2。工具窗、设置与关于都在 SPA 内路由；
/// 截图 / OCR / 取色浮层保持原生 WinForms 窗口。
/// </summary>
public sealed class WebShellWindow : Forms.Form
{
    public const string AppHost = "devenv.local";
    public const string AppOrigin = "https://devenv.local";

    private readonly WebView2 _browser = new();
    private readonly Panel _browserHost = new();
    private readonly Panel _placeholder = new();
    private readonly Label _placeholderTitle = new();
    private readonly Label _placeholderHint = new();
    private readonly ProgressBar _placeholderProgress = new();
    private readonly Panel _failurePanel = new();
    private readonly Label _failureTitle = new();
    private readonly Label _failureDetail = new();
    private readonly FlowLayoutPanel _failureButtons = new();

    private Task? _initializeTask;
    private WebShellBridge? _bridge;
    private WebResourceServer? _resources;
    private WinKeyDismissHook? _winKeyHook;
    private bool _initialized;
    private bool _environmentHeld;
    private bool _allowClose;
    private bool _prewarmed;
    private bool _prewarmOffscreen;
    private string? _pendingRoute;
    private string? _lastFailure;

    public WebShellWindow()
    {
        AutoScaleMode = Forms.AutoScaleMode.None;
        Text = "燧岚工具箱";
        StartPosition = Forms.FormStartPosition.Manual;
        FormBorderStyle = Forms.FormBorderStyle.Sizable;
        BackColor = System.Drawing.Color.FromArgb(0xF3, 0xF4, 0xF6);
        DoubleBuffered = true;

        Icon = LoadWindowIcon();
        Width = (int)LauncherGeometry.Width;
        Height = (int)LauncherGeometry.Height;
        CursorScreen.Center(this);
        double scale = Width / LauncherGeometry.Width;
        MinimumSize = new System.Drawing.Size(
            CursorScreen.PhysicalSize(760, scale),
            CursorScreen.PhysicalSize(520, scale));

        _browser.Dock = Forms.DockStyle.Fill;
        _browserHost.Dock = Forms.DockStyle.Fill;
        _browserHost.Controls.Add(_browser);

        BuildPlaceholder();
        BuildFailurePanel();

        Controls.Add(_browserHost);
        Controls.Add(_placeholder);
        Controls.Add(_failurePanel);
        _placeholder.BringToFront();
        _browser.Visible = true;
        _placeholder.Visible = true;
        _failurePanel.Visible = false;
    }

    public event EventHandler? BridgeReady;

    internal WebShellBridge? Bridge => _bridge;

    internal WebResourceServer? FileServer => _resources;

    public bool IsBridgeReady => _bridge?.IsReady == true;

    public string? LastFailure => _lastFailure;

    /// <summary>WebView2 控件本身是否可见（不是 CoreWebView2 surface 是否可截图）。</summary>
    public bool IsBrowserVisible => _browser.Visible;

    /// <summary>预热期间不抢焦点（窗口显示在屏幕外）。</summary>
    protected override bool ShowWithoutActivation => _prewarmOffscreen;

    /// <summary>初始化 WebView2、映射 SPA 资源并导航。可重复调用。</summary>
    public Task InitializeAsync() => _initializeTask ??= InitializeCoreAsync();

    public async Task WaitUntilReadyAsync(TimeSpan timeout)
    {
        await InitializeAsync().ConfigureAwait(true);
        if (_bridge is null)
            throw new InvalidOperationException(_lastFailure ?? "WebView2 尚未初始化");
        await _bridge.Ready.WaitAsync(timeout).ConfigureAwait(true);
    }

    /// <summary>
    /// 在内存里完成一次布局与首帧。屏幕外保持可见直到首次打开（<see cref="ShowAndActivate"/>），
    /// 这样 WebView2 持续推进绘制，首次显示只是把已有内容的窗口挪到屏幕内，不会先闪旧帧或白屏。
    /// </summary>
    public void Prewarm()
    {
        if (_prewarmed || Visible)
            return;

        _prewarmed = true;
        _prewarmOffscreen = true;
        try
        {
            var virtualScreen = Forms.SystemInformation.VirtualScreen;
            Location = new System.Drawing.Point(
                virtualScreen.Left - Width - 200,
                virtualScreen.Top - Height - 200);
            // 创建句柄后立刻挂 WS_EX_TOOLWINDOW：预热期间不出现在任务栏 / Alt+Tab。
            _ = Handle;
            WindowPlacement.SetToolWindow(Handle, true);
            Show();
            Update();
        }
        catch
        {
            _prewarmOffscreen = false;
            try { Hide(); } catch { /* ignore */ }
        }
    }

    private void EndPrewarmOffscreen(bool hide)
    {
        if (!_prewarmOffscreen)
            return;

        _prewarmOffscreen = false;
        if (IsHandleCreated)
            WindowPlacement.SetToolWindow(Handle, false);
        if (hide)
            Hide();
    }

    public void ShowAndActivate()
    {
        if (_prewarmOffscreen)
        {
            // 预热窗口一直在屏幕外可见且内容已就绪：恢复任务栏显示，挪到光标所在屏居中。
            EndPrewarmOffscreen(hide: false);
            CursorScreen.Center(this);
        }
        else if (!Visible)
        {
            CursorScreen.CenterIfHidden(this);
        }

        if (WindowState == Forms.FormWindowState.Minimized)
            WindowState = Forms.FormWindowState.Normal;

        Show();
        Activate();
        try
        {
            WindowPlacement.ForceForeground(Handle);
        }
        catch
        {
            // 抢前台失败时保持普通激活即可
        }

        // WebView2 在隐藏预热后重新显示时偶尔不重绘，主动触发一次绘制。
        if (IsHandleCreated)
        {
            BeginInvoke(new Action(() =>
            {
                Invalidate(true);
                _browser.Invalidate();
                Update();
            }));
        }
    }

    /// <summary>切换 SPA 路由（#/settings 等）。桥接未就绪时先记住，ready 后再执行。</summary>
    public void SetRoute(string? route)
    {
        if (string.IsNullOrWhiteSpace(route))
            return;

        string normalized = route.StartsWith('/') ? route : "/" + route;

        _pendingRoute = normalized;

        if (_bridge?.IsReady == true)
        {
            ExecuteSetRoute(normalized);
            _pendingRoute = null;
        }
        else if (_initialized && _browser.CoreWebView2 is not null)
        {
            // 页面已经加载但 handshake 尚未完成：先改 hash，SPA 会自己切路由
            string json = JsonSerializer.Serialize(normalized);
            _ = _browser.CoreWebView2.ExecuteScriptAsync($"location.hash = {json};");
        }
    }

    public async Task<string> ExecuteScriptAsync(string script)
    {
        await InitializeAsync().ConfigureAwait(true);
        CoreWebView2 core = _browser.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 尚未初始化");
        return await core.ExecuteScriptAsync(script).ConfigureAwait(true);
    }

    /// <summary>自检用：把 WebView2 当前画面保存为 PNG。</summary>
    public async Task CapturePreviewAsync(string filePath)
    {
        await InitializeAsync().ConfigureAwait(true);
        CoreWebView2 core = _browser.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 尚未初始化");
        await using FileStream stream = File.Create(filePath);
        await core.CapturePreviewAsync(
            CoreWebView2CapturePreviewImageFormat.Png, stream).ConfigureAwait(true);
    }

    /// <summary>退出流程放行关闭；平时关闭只隐藏到托盘。</summary>
    public void PrepareForExit() => _allowClose = true;

    /// <summary>启动失败时把原生错误面板显示出来，避免 WebView2 未就绪时只剩白窗。</summary>
    public void ShowStartupFailure(string title, string detail) => ShowFailure(title, detail);

    private async Task InitializeCoreAsync()
    {
        try
        {
            try
            {
                string? version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (string.IsNullOrWhiteSpace(version))
                    throw new InvalidOperationException(
                        "缺少必要的系统组件。请点击「安装组件」，安装后重新启动。");
            }
            catch (Exception ex)
            {
                ShowFailure(
                    "缺少系统组件",
                    $"{ex.Message}\n\n请点击「安装组件」下载并安装必要的运行时后重试。");
                throw;
            }

            // 确保 WebView2 控件句柄已创建（WinForms 控件需要真实 HWND 才能初始化）。
            if (!IsHandleCreated)
                CreateHandle();
            if (!_browser.IsHandleCreated)
                _browser.CreateControl();

            CoreWebView2Environment environment = await WebView2EnvironmentFactory.GetSharedAsync()
                .ConfigureAwait(true);
            Task ensureTask = _browser.EnsureCoreWebView2Async(environment);
            Task completed = await Task.WhenAny(ensureTask, Task.Delay(TimeSpan.FromSeconds(8)))
                .ConfigureAwait(true);
            if (!ReferenceEquals(completed, ensureTask))
            {
                throw new TimeoutException(
                    "界面初始化超时（8 秒）。可能有另一个 DevEnv 实例正在运行，"
                    + "或系统组件异常。请结束所有 DevEnv 进程后重试。");
            }
            await ensureTask.ConfigureAwait(true);

            CoreWebView2 core = _browser.CoreWebView2
                ?? throw new InvalidOperationException("界面核心未就绪");
            WebView2EnvironmentFactory.AddRef();
            _environmentHeld = true;

            ConfigureCore(core);

            _resources = new WebResourceServer(environment);
            _resources.Attach(core);

            _bridge = new WebShellBridge(core, this);
            _bridge.Attach();
            _ = _bridge.Ready.ContinueWith(
                _ => UiDispatcher.Post(OnBridgeReady),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                TaskScheduler.Default);

            // 开发模式（DEVENV_WEBUI_URL 指向 Vite dev server）直接加载开发服务器，
            // 不解压嵌入的 webui/dist，也不再要求先构建 webui。
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DEVENV_WEBUI_URL")))
            {
                core.SetVirtualHostNameToFolderMapping(
                    AppHost,
                    WebUiAssets.Root,
                    CoreWebView2HostResourceAccessKind.Allow);
            }

            _initialized = true;
            _placeholder.Visible = false;
            _browser.Visible = true;
            core.Navigate(BuildUrl(_pendingRoute));
        }
        catch (Exception ex)
        {
            ShowFailure("Vue 界面启动失败", ex);
            throw;
        }
    }

    private void ConfigureCore(CoreWebView2 core)
    {
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached
            || string.Equals(Environment.GetEnvironmentVariable("DEVENV_WEBUI_DEVTOOLS"), "1", StringComparison.Ordinal);
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        core.Settings.IsPinchZoomEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = true;

        core.NavigationStarting += OnNavigationStarting;
        core.NavigationCompleted += OnNavigationCompleted;
        core.DocumentTitleChanged += OnDocumentTitleChanged;
        core.NewWindowRequested += OnNewWindowRequested;
        core.ProcessFailed += OnProcessFailed;
        core.DownloadStarting += (_, e) => e.Cancel = true;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(e.Uri)
            || string.Equals(e.Uri, "about:blank", StringComparison.OrdinalIgnoreCase))
            return;

        if (IsAppUri(e.Uri))
            return;

        // 外链一律交给默认浏览器，主 WebView 只承载 SPA。
        e.Cancel = true;
        TryOpenExternal(e.Uri);
    }

    private void OnDocumentTitleChanged(object? sender, object e)
    {
        if (sender is CoreWebView2 core && !string.IsNullOrWhiteSpace(core.DocumentTitle))
            Text = core.DocumentTitle;
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            // 导航成功时清掉上一次失败面板，刷新后界面能正常恢复。
            if (_lastFailure is not null)
            {
                _lastFailure = null;
                _failurePanel.Visible = false;
                _placeholder.Visible = false;
                _browser.Visible = true;
            }
            return;
        }

        // 被新导航顶替时 Chromium 会报 ConnectionAborted / OperationCanceled，属于正常现象。
        if (e.WebErrorStatus is CoreWebView2WebErrorStatus.ConnectionAborted
            or CoreWebView2WebErrorStatus.OperationCanceled)
            return;
        if (_lastFailure is not null)
            return;
        ShowFailure("Vue 界面加载失败", $"WebErrorStatus: {e.WebErrorStatus}");
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        TryOpenExternal(e.Uri);
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        UiDispatcher.Post(() =>
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                ShowFailure("Vue 界面引擎已退出", "WebView2 浏览器进程退出，请关闭后重试。");
        });
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _ = InitializeAsync();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
        {
            _winKeyHook ??= new WinKeyDismissHook();
            _winKeyHook.WindowsKeyPressed -= OnWindowsKeyPressed;
            _winKeyHook.WindowsKeyPressed += OnWindowsKeyPressed;
            _winKeyHook.Install();
        }
        else
        {
            if (_winKeyHook is null)
                return;
            _winKeyHook.WindowsKeyPressed -= OnWindowsKeyPressed;
            _winKeyHook.Uninstall();
        }
    }

    private void OnWindowsKeyPressed()
    {
        // 只收起主窗口，不拦截 Win 键本身；开始菜单照常打开。
        Hide();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_allowClose)
        {
            base.OnFormClosing(e);
            return;
        }
        e.Cancel = true;
        Hide();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _winKeyHook?.Dispose();
        _winKeyHook = null;

        _resources?.Dispose();
        _resources = null;

        _bridge?.Dispose();
        _bridge = null;

        try
        {
            _browser.Dispose();
        }
        catch
        {
            // 进程退出路径
        }

        if (_environmentHeld)
        {
            _environmentHeld = false;
            WebView2EnvironmentFactory.Release();
        }

        base.OnFormClosed(e);
    }

    private void OnBridgeReady()
    {
        BridgeReady?.Invoke(this, EventArgs.Empty);
        if (_pendingRoute is { } route)
        {
            ExecuteSetRoute(route);
            _pendingRoute = null;
        }
    }

    private void ExecuteSetRoute(string route)
    {
        if (_browser.CoreWebView2 is null)
            return;

        string json = JsonSerializer.Serialize(route);
        _ = _browser.CoreWebView2.ExecuteScriptAsync(
            $"window.__devenvSetRoute && window.__devenvSetRoute({json});");
    }

    private static string BuildUrl(string? route)
    {
        string? devUrl = Environment.GetEnvironmentVariable("DEVENV_WEBUI_URL");
        string baseUrl = string.IsNullOrWhiteSpace(devUrl)
            ? AppOrigin + "/index.html"
            : devUrl.TrimEnd('/');

        if (string.IsNullOrWhiteSpace(route))
            return baseUrl;
        return baseUrl + "#" + (route.StartsWith('/') ? route : "/" + route);
    }

    private static bool IsAppUri(string uri)
    {
        if (uri.StartsWith(AppOrigin, StringComparison.OrdinalIgnoreCase))
            return true;

        string? devUrl = Environment.GetEnvironmentVariable("DEVENV_WEBUI_URL");
        return !string.IsNullOrWhiteSpace(devUrl)
            && uri.StartsWith(devUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
    }

    private static void TryOpenExternal(string? uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? target))
            return;
        if (target.Scheme is not ("http" or "https" or "mailto"))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // 默认浏览器打不开时忽略
        }
    }

    private void ShowFailure(string title, object detail)
    {
        string text = detail.ToString() ?? "";
        _lastFailure = $"{title}: {text}";
        WebShellBridge.LogError(_lastFailure, "WebShellWindow");
        try
        {
            _failureTitle.Text = title;
            _failureDetail.Text = text;
            _failurePanel.Visible = true;
            _failurePanel.BringToFront();
            _browser.Visible = false;
            _browserHost.Visible = false;
            _placeholder.Visible = false;
        }
        catch
        {
            // 窗口已销毁
        }
    }

    private void BuildPlaceholder()
    {
        _placeholder.Dock = Forms.DockStyle.Fill;
        _placeholder.BackColor = BackColor;

        _placeholderTitle.AutoSize = true;
        _placeholderTitle.Text = "燧岚工具箱";
        _placeholderTitle.Font = new System.Drawing.Font("Microsoft YaHei UI", 18f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
        _placeholderTitle.ForeColor = System.Drawing.Color.FromArgb(0x1B, 0x1F, 0x2A);

        _placeholderHint.AutoSize = true;
        _placeholderHint.Text = "正在启动 Vue 界面…";
        _placeholderHint.Font = new System.Drawing.Font("Microsoft YaHei UI", 9f, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
        _placeholderHint.ForeColor = System.Drawing.Color.FromArgb(0x6B, 0x72, 0x80);

        _placeholderProgress.Style = Forms.ProgressBarStyle.Marquee;
        _placeholderProgress.Width = 320;
        _placeholderProgress.Height = 4;
        _placeholderProgress.MarqueeAnimationSpeed = 30;

        _placeholder.Controls.Add(_placeholderTitle);
        _placeholder.Controls.Add(_placeholderHint);
        _placeholder.Controls.Add(_placeholderProgress);
        _placeholder.Resize += (_, _) => LayoutPlaceholder();
        LayoutPlaceholder();
    }

    private void LayoutPlaceholder()
    {
        int cx = _placeholder.ClientSize.Width / 2;
        int top = _placeholder.ClientSize.Height / 2 - 70;
        _placeholderTitle.Location = new System.Drawing.Point(cx - _placeholderTitle.Width / 2, top);
        _placeholderHint.Location = new System.Drawing.Point(cx - _placeholderHint.Width / 2, top + _placeholderTitle.Height + 8);
        _placeholderProgress.Location = new System.Drawing.Point(cx - _placeholderProgress.Width / 2, top + _placeholderTitle.Height + 8 + _placeholderHint.Height + 16);
    }

    private void BuildFailurePanel()
    {
        _failurePanel.Dock = Forms.DockStyle.Fill;
        _failurePanel.BackColor = System.Drawing.Color.White;
        _failurePanel.Padding = new Forms.Padding(24);

        var layout = new Forms.TableLayoutPanel
        {
            Dock = Forms.DockStyle.Top,
            ColumnCount = 1,
            AutoSize = true,
            BackColor = System.Drawing.Color.White,
        };
        layout.ColumnStyles.Add(new Forms.ColumnStyle(Forms.SizeType.Percent, 100));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));

        _failureTitle.AutoSize = true;
        _failureTitle.Text = "Vue 界面启动失败";
        _failureTitle.Font = new System.Drawing.Font("Microsoft YaHei UI", 14f, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point);
        _failureTitle.ForeColor = System.Drawing.Color.FromArgb(0xC0, 0x39, 0x2B);
        _failureTitle.Margin = new Forms.Padding(0, 0, 0, 10);

        _failureDetail.AutoSize = true;
        _failureDetail.MaximumSize = new System.Drawing.Size(800, 0);
        _failureDetail.Dock = Forms.DockStyle.Fill;
        _failureDetail.Text = "";
        _failureDetail.ForeColor = System.Drawing.Color.FromArgb(0x4B, 0x55, 0x63);
        _failureDetail.Margin = new Forms.Padding(0, 0, 0, 14);

        _failureButtons.AutoSize = true;
        _failureButtons.FlowDirection = Forms.FlowDirection.LeftToRight;
        _failureButtons.WrapContents = true;
        _failureButtons.Margin = new Forms.Padding(0);

        _failureButtons.Controls.Add(CreateFailureButton("复制错误", (_, _) => CopyFailure()));
        _failureButtons.Controls.Add(CreateFailureButton("打开日志目录", (_, _) => OpenLogFolder()));
        _failureButtons.Controls.Add(CreateFailureButton("安装组件", (_, _) => DownloadWebView2()));
        _failureButtons.Controls.Add(CreateFailureButton("收起窗口", (_, _) => Hide()));

        layout.Controls.Add(_failureTitle, 0, 0);
        layout.Controls.Add(_failureDetail, 0, 1);
        layout.Controls.Add(_failureButtons, 0, 2);
        _failurePanel.Controls.Add(layout);
    }

    private static Forms.Button CreateFailureButton(string text, EventHandler click)
    {
        var button = new Forms.Button
        {
            Text = text,
            AutoSize = true,
            FlatStyle = Forms.FlatStyle.System,
            Margin = new Forms.Padding(0, 0, 8, 0),
            Padding = new Forms.Padding(6, 2, 6, 2),
        };
        button.Click += click;
        return button;
    }

    private void CopyFailure()
    {
        try
        {
            Forms.Clipboard.SetText(_lastFailure ?? "没有错误信息");
        }
        catch
        {
            // 剪贴板被占用
        }
    }

    private static void OpenLogFolder()
    {
        try
        {
            string dir = DevEnv.Core.AppPaths.LocalDataDirectory;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch
        {
            // ignore
        }
    }

    private static void DownloadWebView2()
    {
        try
        {
            Process.Start(new ProcessStartInfo(
                "https://go.microsoft.com/fwlink/p/?LinkId=2124703")
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            // 默认浏览器打不开时忽略
        }
    }

    private static System.Drawing.Icon? LoadWindowIcon()
    {
        try
        {
            string path = BundledResources.GetPath("icon.ico");
            return File.Exists(path) ? new System.Drawing.Icon(path) : null;
        }
        catch
        {
            return null;
        }
    }
}
