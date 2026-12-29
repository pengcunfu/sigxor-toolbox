using DevEnv.Core;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using DevEnv.Core.SigXor.Toolkit;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.SigXor.Services;
using DevEnv.Host.SigXor.ViewModels;
using DevEnv.Host.SigXor.Toolkit.Capture;

namespace DevEnv.Host.SigXor;

/// <summary>
/// SigXor 模块装配入口。
///
/// 原 SigXor 独立应用的 <c>App</c> 已改造为此类：
/// - 不再继承 <see cref="Application"/>、不再自带托盘 / 单实例 / 独立入口
///   （这些统一由 <c>DevEnv.Host.App</c> 与 <c>TrayIconHost</c> 提供）；
/// - 只保留模块自己的接线与生命周期，把窗口与服务的创建交给宿主调用。
///
/// 生命周期：宿主在 <c>App.OnStartup</c> 调 <see cref="Initialize"/>，
/// 在退出时调 <see cref="Dispose"/>。
/// </summary>
public sealed class SigXorHost : IDisposable
{
    private readonly SettingsService _settings = new();
    private readonly Dispatcher _dispatcher;

    private GlobalHotkeyRouter? _hotkeyRouter;
    private GlobalHotkeyService? _hotkeys;
    private DispatcherTimer? _hotkeyWatchdog;
    private WpfScreenService? _screens;
    private ScreenshotService? _screenshotService;

    private UpdateWindow? _updateWindow;
    private bool _disposed;

    public SigXorHost(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>模块已初始化完成（热键钩子、后台服务就位）。</summary>
    public bool IsInitialized { get; private set; }

    /// <summary>当前快捷键说明（供「服务与模型」页展示）。</summary>
    public string CurrentShortcutHint
    {
        get
        {
            var settings = _settings.Current;
            return $"截屏：{ShortcutDefinition.FormatCaptureModifier(settings.Capture.Modifier, settings.Capture.AllowBareBacktick)}。";
        }
    }

    /// <summary>WebUI bridge 读取设置：返回与 settings.json 同结构的深拷贝。</summary>
    public AppSettings GetSettingsSnapshot() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(_settings.Current)) ?? new AppSettings();

    /// <summary>
    /// WebUI bridge 保存设置。只覆盖设置页管理的字段，未知字段保持原值。
    /// </summary>
    public void ApplySettings(AppSettings incoming)
    {
        if (incoming is null)
            throw new ArgumentNullException(nameof(incoming));

        incoming.Capture ??= new CaptureSettings();
        incoming.Ui ??= new UiSettings();

        var settings = _settings.Current;

        settings.CheckUpdatesOnStartup = incoming.CheckUpdatesOnStartup;
        settings.Capture.Enabled = incoming.Capture.Enabled;
        settings.Capture.Modifier = ShortcutDefinition.NormalizeCaptureModifier(incoming.Capture.Modifier);
        settings.Capture.AllowBareBacktick = incoming.Capture.AllowBareBacktick;
        settings.Ui.ShowNotifications = incoming.Ui.ShowNotifications;

        _settings.Save();
        ReinstallHotkeyHook();
    }

    /// <summary>保存快捷键后重新挂一次低级钩子，确保新的单键绑定立即生效。</summary>
    public void ReinstallHotkeyHook()
    {
        if (DevMode.ShouldRegisterHotkeys())
            _hotkeys?.Reinstall();
    }

    /// <summary>模块产生的通知（气泡提示），由宿主转发到托盘。</summary>
    public event Action<string, string>? NotificationRequested;

    /// <summary>
    /// 初始化模块：迁移旧配置、装配热键路由与截图服务。
    /// </summary>
    /// <param name="silent">静默启动（开机自启时不弹气泡、不检查更新）。</param>
    public void Initialize(bool silent = false)
    {
        if (IsInitialized) return;

        AppPaths.EnsureCreated();
        if (SigXorSettingsMigrator.TryMigrate(_settings.Current))
            _settings.Save();

        // 全局键盘钩子：截图快捷键（优先级 300）。
        _hotkeyRouter = new GlobalHotkeyRouter();
        _hotkeys = new GlobalHotkeyService
        {
            KeyDown = _hotkeyRouter.HandleKeyDown,
            KeyUp = _hotkeyRouter.HandleKeyUp,
        };
        _screens = new WpfScreenService();

        _screenshotService = new ScreenshotService(_settings, _hotkeyRouter, _screens, _dispatcher);
        _screenshotService.NotificationRequested += (title, message) => NotificationRequested?.Invoke(title, message);

        // 开发模式在没有正式实例运行时仍注册低级键盘钩子（截图），
        // 只有与正式版并存时才跳过，避免两个实例同时响应。
        if (DevMode.ShouldRegisterHotkeys())
        {
            _hotkeys.Install();
            StartHotkeyWatchdog();
        }

        if (!silent)
            CheckForUpdatesOnStartup();

        IsInitialized = true;
    }

    /// <summary>
    /// 低级键盘钩子看门狗。Windows 在钩子回调超过 LowLevelHooksTimeout 后会静默卸载
    /// WH_KEYBOARD_LL，且没有 API 能查询状态；定时重挂一次代价可以忽略，
    /// 大约 15 秒内自动恢复。
    /// </summary>
    private void StartHotkeyWatchdog()
    {
        _hotkeyWatchdog = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(15),
        };
        _hotkeyWatchdog.Tick += (_, _) => _hotkeys?.Reinstall();
        _hotkeyWatchdog.Start();
    }

    /// <summary>开始区域截图（拖动选区 → 工具条 → OCR / 取色 / 保存）。</summary>
    public void StartCapture() => _screenshotService?.StartCapture();

    /// <summary>打开设置：SPA 设置页对应页签。</summary>
    public void OpenSettings(SettingsSection section = SettingsSection.General)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Invoke(() => OpenSettings(section));
            return;
        }

        string tab = section switch
        {
            SettingsSection.Hotkeys => "hotkeys",
            SettingsSection.Service => "service",
            _ => "general",
        };
        DevEnv.Host.WebShell.WebShellHost.Open("/settings?tab=" + tab);
    }

    /// <summary>打开更新窗口（单实例复用，关闭后重建）。</summary>
    public void OpenUpdateWindow()
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Invoke(OpenUpdateWindow);
            return;
        }

        if (_updateWindow is not null)
        {
            try
            {
                _updateWindow.Show();
                _updateWindow.Activate();
                _updateWindow.WindowState = WindowState.Normal;
                return;
            }
            catch (ArgumentException)
            {
                try { _updateWindow.Close(); } catch { }
                _updateWindow = null;
            }
        }

        var updater = new UpdateService();
        _updateWindow = new UpdateWindow(new UpdateViewModel(updater));
        _updateWindow.Closed += (_, _) => _updateWindow = null;
        Host.Infrastructure.CursorScreen.Center(_updateWindow);
        _updateWindow.Show();
        _updateWindow.Activate();
    }

    /// <summary>启动时后台静默检查更新（受设置开关控制）；发现新版本用气泡轻提示。</summary>
    private async void CheckForUpdatesOnStartup()
    {
        try
        {
            if (!_settings.Current.CheckUpdatesOnStartup) return;

            var updater = new UpdateService();
            if (!updater.IsUpdateCapable) return; // 调试构建 / 非安装态：跳过

            bool hasUpdate = await updater.CheckForUpdatesAsync();
            if (!hasUpdate) return; // 已是最新

            NotificationRequested?.Invoke("燧岚工具箱有可用更新",
                $"新版本 v{updater.PendingVersion} 已发布（当前 v{updater.CurrentVersion}），点击此提示可查看。");
        }
        catch
        {
            // 离线 / GitHub 限流 / 网络异常：静默失败，不打扰用户
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _updateWindow?.Close(); } catch { }
        try { _hotkeyWatchdog?.Stop(); _hotkeyWatchdog = null; } catch { }
        try { _screenshotService?.Dispose(); } catch { }
        try { _hotkeys?.Dispose(); } catch { }
    }
}
