using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using DevEnv.Core;
using DevEnv.Core.ArpGuard.Services;
using DevEnv.Core.Input;
using DevEnv.Core.LavaEnv.Services;
using DevEnv.Core.NetworkRepair.Services;
using DevEnv.Core.Services;
using DevEnv.Core.Updates;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.SigXor;
using DevEnv.Host.SigXor.Diagnostics;
using DevEnv.Host.Themes;
using DevEnv.Host.WebShell;
using DevEnv.Host.Windows;
using Forms = System.Windows.Forms;

namespace DevEnv.Host;

/// <summary>
/// WinForms 宿主消息循环：探针分发、托盘、全局热键、单实例与 SigXor 装配。
/// 关闭主窗只是隐藏（进托盘），只有显式退出或自更新才真正结束进程。
/// 主界面是 <see cref="WebShellWindow"/>（单个 WebView2 承载 Vue SPA），不再依赖 WPF。
/// </summary>
public partial class HostApplication : Forms.ApplicationContext
{
    private const int HwndMessage = -3;

    /// <summary>进程内唯一的宿主实例；bridge 通过它读取 SigXor 模块。</summary>
    public static HostApplication? Current { get; private set; }

    /// <summary>仅用于 RegisterHotKey 的消息窗口，不承载任何功能页面。</summary>
    private MessageWindow? _hotkeyHost;
    private TrayIconHost? _tray;
    private GlobalHotkeys? _hotkeys;
    private SigXorHost? _sigXor;
    private bool _exiting;
    private bool _idleScheduled;

    /// <summary>WebUI bridge 读取 SigXor 设置 / 服务状态用的模块入口。</summary>
    internal SigXorHost? SigXorModule => _sigXor;

    public HostApplication(string[] args)
    {
        Current = this;

        Forms.Application.ThreadException += OnThreadException;
        // 后台线程异常不走消息循环，这里也落盘一份。
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            WriteCrashLog(e.ExceptionObject as Exception, "AppDomain");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            WriteCrashLog(e.Exception, "Task");
            e.SetObserved();
        };

        // SigXor 模块自检探针：独立进程跑完检查即退出，不建窗口。
        int checkIndex = IndexOfArg(args, SigXorDiagnostics.Argument);
        if (checkIndex >= 0)
        {
            string reportPath = NextArg(args, checkIndex);
            RunSigXorDiagnostics(reportPath);
            return;
        }

        int smokeIndex = IndexOfArg(args, SigXorSmokeProbe.Argument);
        if (smokeIndex >= 0)
        {
            string reportPath = NextArg(args, smokeIndex);
            Finish(SigXorSmokeProbe.Run(
                string.IsNullOrWhiteSpace(reportPath) ? [] : [reportPath]));
            return;
        }

        int themeIndex = IndexOfArg(args, SigXorThemeProbe.Argument);
        if (themeIndex >= 0)
        {
            string reportPath = NextArg(args, themeIndex);
            Finish(SigXorThemeProbe.Run(
                string.IsNullOrWhiteSpace(reportPath) ? [] : [reportPath]));
            return;
        }

        // Vue 单页壳自检：窗口 / Bridge / 菜单 / 设置 / 主题 / RPC 往返
        int webUiCheckIndex = IndexOfArg(args, WebShellProbe.Argument);
        if (webUiCheckIndex >= 0)
        {
            RunWebShellProbeAsync(NextArg(args, webUiCheckIndex));
            return;
        }

        // Vue 壳完整自检：额外初始化 SigXor，验证真实设置与服务状态
        int webUiFullCheckIndex = IndexOfArg(args, WebShellProbe.FullArgument);
        if (webUiFullCheckIndex >= 0)
        {
            RunWebShellFullProbeAsync(NextArg(args, webUiFullCheckIndex));
            return;
        }

        // 旧界面探针已随界面删除；保留参数兼容，避免旧脚本误启动主界面。
        string[] retiredProbes =
        [
            "--shortcuts-check", "--windows-check", "--settings-check",
            "--network-repair-check", "--arp-guard-check",
        ];
        int retiredIndex = Array.FindIndex(
            args, a => retiredProbes.Contains(a, StringComparer.OrdinalIgnoreCase));
        if (retiredIndex >= 0)
        {
            string report = NextArg(args, retiredIndex);
            if (!string.IsNullOrWhiteSpace(report) && !report.StartsWith("--", StringComparison.Ordinal))
            {
                try
                {
                    File.WriteAllText(report, "该探针已随旧界面删除，请使用 --webui-full-check。");
                }
                catch
                {
                    // 报告写不出去时仍正常退出
                }
            }
            Finish(0);
            return;
        }

        // 右键菜单管理提权子进程：执行完立即退出（绕过单实例）
        var applyIndex = IndexOfArg(args, ContextMenuService.ElevatedArgument);
        if (applyIndex >= 0 && applyIndex + 1 < args.Length)
        {
            ContextMenuService.ExecuteElevatedRequest(args[applyIndex + 1]);
            Finish(0);
            return;
        }

        // 断网修复提权子进程：执行修复步骤、回写结果后退出（绕过单实例）
        var netRepairIndex = IndexOfArg(args, NetworkRepairElevation.Argument);
        if (netRepairIndex >= 0 && netRepairIndex + 1 < args.Length)
        {
            Finish(NetworkRepairElevation.ExecuteElevatedRequest(args[netRepairIndex + 1]));
            return;
        }

        // ARP 防护提权子进程：写 / 删静态 ARP 条目后退出（绕过单实例）
        var arpGuardIndex = IndexOfArg(args, ArpGuardService.ElevatedArgument);
        if (arpGuardIndex >= 0 && arpGuardIndex + 1 < args.Length)
        {
            Finish(ArpGuardService.ExecuteElevatedRequest(args[arpGuardIndex + 1]));
            return;
        }

        // 管理员编辑 Hosts：绕过单实例，独立小窗。
        // 直接以普通权限运行 --edit-hosts 时先自我提权，保证编辑器启动即具备写权限。
        if (args.Any(a => string.Equals(a, ElevationHelper.EditHostsArgument, StringComparison.OrdinalIgnoreCase)))
        {
            if (!ElevationHelper.IsAdministrator())
            {
                if (!ElevationHelper.TryRunElevated(ElevationHelper.EditHostsArgument))
                {
                    Forms.MessageBox.Show(
                        "Hosts 文件编辑器需要管理员权限，已取消提权，编辑器不会打开。",
                        "需要管理员权限",
                        Forms.MessageBoxButtons.OK,
                        Forms.MessageBoxIcon.Warning);
                }
                Finish(0);
                return;
            }

            var hostsForm = new HostsEditForm();
            hostsForm.FormClosed += (_, _) => ExitThread();
            CursorScreen.Center(hostsForm);
            hostsForm.Show();
            return;
        }

        // 单实例只约束正式实例；开发模式（make run）不抢互斥锁，可与正式版并存
        if (!DevMode.IsEnabled && !SingleInstance.TryStartAsPrimary())
        {
            Finish(0);
            return;
        }

        StartHost();
    }

    private void StartHost()
    {
        CoreServices.Initialize();
        StartupTrace.Mark("CoreServices.Initialize");
        AutostartHelper.MigrateLegacyNames();
        ThemeManager.ApplyFromSettings();
        WireHostCallbacks();
        StartupTrace.Mark("theme + host callbacks");

        WebShellHost.Enable();
        StartupTrace.Mark("webui mode");

        // ARP 防护：按设置开启后台监控（只读 ARP 表；写静态条目需要提权）
        CoreServices.ArpGuard.StartIfAutoStart();
        StartupTrace.Mark("ARP guard");

        // 启动时不显示任何窗口，只驻留托盘。主窗口在首个空闲时预热并显示；
        // 热键挂在专用隐藏 HWND 上。
        if (!DevMode.IsEnabled)
            SingleInstance.StartActivateListener(ShowMainWindow);
        if (DevMode.ShouldRegisterHotkeys())
        {
            EnsureHotkeyHost();
            StartupTrace.Mark("hotkey host");
        }

        _tray = new TrayIconHost("燧岚工具箱", LoadAppIcon());
        StartupTrace.Mark("tray icon");
        // 单击托盘 / 「显示主窗口」= 打开主窗口
        _tray.MainWindowRequested += () => UiDispatcher.Post(ShowMainWindow);
        _tray.ExitRequested += ExitApp;

        // SigXor 模块：区域截图 OCR 取色
        _sigXor = new SigXorHost();
        _sigXor.NotificationRequested += (_, message) =>
            UiDispatcher.Post(() => _tray?.ShowBalloon(message, Forms.ToolTipIcon.Info));
        _sigXor.Initialize();
        StartupTrace.Mark("SigXor.Initialize");

        _tray.ScreenshotRequested += () => UiDispatcher.Post(() => _sigXor?.StartCapture());

        var startPage = Environment.GetEnvironmentVariable("DEVENV_START_PAGE");

        // 启动后的首个空闲时刻预热主窗口（屏幕外完成布局与首帧渲染），
        // 之后托盘 / Ctrl+Alt+D 唤起时只是把窗口摆出来，不再临时创建、不会闪。
        Forms.Application.Idle += OnFirstIdle;
        _pendingStartPage = startPage;

        StartupTrace.Mark("startup complete");
    }

    private string? _pendingStartPage;

    private void OnFirstIdle(object? sender, EventArgs e)
    {
        if (_idleScheduled)
            return;
        _idleScheduled = true;
        Forms.Application.Idle -= OnFirstIdle;

        _ = PrewarmAndOpenWebShellAsync(_pendingStartPage);

        // 开始菜单同时保留「燧岚工具箱」与「DevEnv」两个入口，
        // 按显示名或程序名搜索都能命中；调试运行（dotnet.exe）会自动跳过。
        try { CoreServices.StartMenu.EnsureSelfShortcuts("燧岚工具箱"); } catch { /* 后台同步失败不影响启动 */ }
    }

    /// <summary>
    /// Vue 主窗口预热 / 首次显示。只有 SPA 完成 app.ready 握手后才写 .update_ok，
    /// 这样坏界面不会让看门狗误判升级成功。
    /// </summary>
    private async Task PrewarmAndOpenWebShellAsync(string? startPage)
    {
        StartupTrace.Mark("webui prewarm begin");
        bool ready = false;
        string? startupFailure = null;
        try
        {
            await WebShellHost.PrewarmAsync();
            ready = true;
            StartupTrace.Mark("webui ready");
        }
        catch (Exception ex)
        {
            startupFailure = ex.Message;
            StartupTrace.Mark("webui prewarm failed: " + ex.GetType().Name);
            WriteCrashLog(ex, "PrewarmAndOpenWebShell");
        }

        try
        {
            if (string.IsNullOrWhiteSpace(startPage))
                WebShellHost.Open();
            else
                WebShellHost.Open(WebShellHost.RouteForStartPage(startPage));

            if (!ready && !string.IsNullOrWhiteSpace(startupFailure))
            {
                WebShellHost.Window?.ShowStartupFailure(
                    "Vue 界面启动失败",
                    $"{startupFailure}\n\n请检查系统组件、日志目录与 crash.log。");
            }

            StartupTrace.Mark("webui open requested");
            StartupTrace.MarkDelayed("stable +2s", TimeSpan.FromSeconds(2));
            StartupTrace.MarkDelayed("stable +6s", TimeSpan.FromSeconds(6));

            // 只有 SPA 真正握手成功才确认更新，坏界面交给看门狗回滚。
            if (ready)
                CompleteStartupForUpdate();
        }
        catch (Exception ex)
        {
            WriteCrashLog(ex, "PrewarmAndOpenWebShell.Open");
        }
    }

    /// <summary>
    /// 更新器重启后的收尾：新版启动成功时写 <c>.update_ok</c> 让看门狗确认，并提示更新/回滚结果。
    /// 普通启动则清掉上次残留的标记。
    /// </summary>
    private void CompleteStartupForUpdate()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(UpdateStartupHooks.UpdatedTo))
            {
                File.WriteAllText(UpdatePaths.MarkerPath, DateTime.UtcNow.ToString("O"));
                _tray?.ShowBalloon($"已更新到 v{UpdateStartupHooks.UpdatedTo}", Forms.ToolTipIcon.Info);
                return;
            }

            if (UpdateStartupHooks.ManualRollback)
            {
                _tray?.ShowBalloon("已手动回滚到上一版本", Forms.ToolTipIcon.Info);
                return;
            }

            if (!string.IsNullOrWhiteSpace(UpdateStartupHooks.RolledBackTo))
            {
                _tray?.ShowBalloon(
                    $"更新失败，已回滚到 v{UpdateStartupHooks.RolledBackTo}",
                    Forms.ToolTipIcon.Warning);
                return;
            }

            if (File.Exists(UpdatePaths.MarkerPath))
                File.Delete(UpdatePaths.MarkerPath);
        }
        catch
        {
            // 标记写入失败只影响看门狗判定，不影响正常启动。
        }
    }

    #region 全局异常与探针

    private static int IndexOfArg(string[] args, string name) =>
        Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

    private static string NextArg(string[] args, int index) =>
        index + 1 < args.Length ? args[index + 1] : "";

    /// <summary>结束消息循环并以指定退出码结束进程（探针 / 早期退出路径）。</summary>
    private void Finish(int exitCode)
    {
        try { ExitThread(); } catch { /* 消息循环尚未启动 */ }
        Environment.Exit(exitCode);
    }

    private void RunSigXorDiagnostics(string reportPath)
    {
        int exitCode = 1;
        try
        {
            exitCode = SigXorDiagnostics.Run(
                string.IsNullOrWhiteSpace(reportPath) ? [] : [reportPath]);
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(reportPath, $"FATAL {ex}"); } catch { }
        }

        Finish(exitCode);
    }

    /// <summary>Vue 壳自检：初始化 Core 后跑窗口 / Bridge / 路由 / 主题检查，写完报告退出。</summary>
    private async void RunWebShellProbeAsync(string reportPath)
    {
        int exitCode = 1;
        try
        {
            CoreServices.Initialize();
            ThemeManager.ApplyFromSettings();
            WebShellHost.Enable();
            exitCode = await WebShellProbe.RunAsync(
                string.IsNullOrWhiteSpace(reportPath) ? [] : [reportPath]);
        }
        catch (Exception ex)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(reportPath))
                    File.WriteAllText(reportPath, $"FATAL {ex}");
            }
            catch
            {
                // 报告写不出去时仍以非零退出码结束
            }
        }

        Finish(exitCode);
    }

    /// <summary>Vue 壳完整自检：初始化 SigXor 后验证真实设置、服务状态与 WebView2。</summary>
    private async void RunWebShellFullProbeAsync(string reportPath)
    {
        int exitCode = 1;
        SigXorHost? sigXor = null;
        try
        {
            CoreServices.Initialize();
            ThemeManager.ApplyFromSettings();
            WebShellHost.Enable();
            WireHostCallbacks();

            // 允许 SendInput 注入按键，完整自检用它验证快捷键录制
            Environment.SetEnvironmentVariable("DEVENV_ALLOW_INJECTED_HOTKEYS", "1");
            sigXor = new SigXorHost();
            _sigXor = sigXor;
            sigXor.Initialize(silent: true);

            exitCode = await WebShellProbe.RunAsync(
                string.IsNullOrWhiteSpace(reportPath) ? [] : [reportPath],
                expectSigXor: true);
        }
        catch (Exception ex)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(reportPath))
                    File.WriteAllText(reportPath, $"FATAL {ex}");
            }
            catch
            {
                // 报告写不出去时仍以非零退出码结束
            }
        }
        finally
        {
            try { sigXor?.Dispose(); } catch { /* 退出路径 */ }
            if (ReferenceEquals(_sigXor, sigXor))
                _sigXor = null;
        }

        Finish(exitCode);
    }

    /// <summary>UI 线程未处理异常落盘到 文档\FNSoftware\DevEnv\AppData\crash.log。</summary>
    private static void OnThreadException(object sender, System.Threading.ThreadExceptionEventArgs e) =>
        WriteCrashLog(e.Exception, "UI");

    private static void WriteCrashLog(Exception? exception, string source)
    {
        try
        {
            var dir = DevEnv.Core.AppPaths.LocalDataDirectory;
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, "crash.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{source}]{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // 记录失败就算了
        }
    }

    #endregion

    #region 主窗与托盘

    /// <summary>
    /// 创建仅用于 RegisterHotKey 的消息窗口（HWND_MESSAGE），
    /// 省掉展示窗体 / 布局，启动更快且不占窗口资源。
    /// </summary>
    private void EnsureHotkeyHost()
    {
        if (_hotkeyHost is not null)
            return;

        _hotkeyHost = new MessageWindow("DevEnvHotkeyHost", (msg, wParam) =>
        {
            _hotkeys?.HandleMessage(msg, wParam);
        });
        EnsureHotkeys(_hotkeyHost.Handle);
    }

    /// <summary>托盘「显示主窗口」/ 单击托盘 / Ctrl+Alt+D / 二次启动：打开产品主窗口。</summary>
    private void ShowMainWindow() => WebShellHost.Open();

    /// <summary>
    /// 按 id 打开 SPA 路由。
    /// <c>DEVENV_START_PAGE</c> 与 <see cref="HostCallbacks.OnActivateTab"/> 共用。
    /// </summary>
    private void OpenFeatureOrLauncher(string? pageId)
    {
        if (string.IsNullOrWhiteSpace(pageId))
            return;

        WebShellHost.Open(WebShellHost.RouteForStartPage(pageId));
    }

    private void ExitApp()
    {
        if (_exiting)
            return;
        _exiting = true;

        // 更新器会等本进程退出后才替换 exe；任何清理步骤出错都不能拦住退出。
        try
        {
            try { CoreServices.ArpGuard.Dispose(); } catch { /* 已在退出路径 */ }
            if (_tray is not null)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _tray = null;
            }

            _hotkeys?.Dispose();
            _hotkeys = null;
            try { _hotkeyHost?.Dispose(); } catch { /* 已在退出路径 */ }
            _hotkeyHost = null;

            WebShellHost.Close();
            try { _sigXor?.Dispose(); } catch { /* 已在退出路径 */ }
        }
        catch (Exception ex)
        {
            WriteCrashLog(ex, "ExitApp");
        }
        finally
        {
            try { ExitThread(); } catch { /* 消息循环尚未启动 */ }
            // 个别 COM / 浏览器子进程会让清理滞留；更新器和用户都要求进程确实退出。
            Environment.Exit(0);
        }
    }

    private static System.Drawing.Icon? LoadAppIcon()
    {
        // Debug 构建用蓝底变体，托盘 / 窗口图标与正式版肉眼可区分
#if DEBUG
        var resourceName = "icon-debug.ico";
#else
        var resourceName = "icon.ico";
#endif
        var path = BundledResources.GetPath(resourceName);
        try
        {
            return File.Exists(path) ? new System.Drawing.Icon(path) : null;
        }
        catch
        {
            return null;
        }
    }

    #endregion

    #region 全局热键

    private void EnsureHotkeys(IntPtr hwnd)
    {
        if (_hotkeys is null)
        {
            _hotkeys = new GlobalHotkeys(hwnd);
            _hotkeys.ShowWindowPressed += ShowMainWindow;
        }
        else
        {
            _hotkeys.Rebind(hwnd);
        }

        ApplyGlobalHotkeys();
    }

    /// <summary>读取 data.json 并注册全局热键。录制快捷键结束后也走这里恢复注册。</summary>
    private void ApplyGlobalHotkeys(bool notify = true)
    {
        string show = "Ctrl+Alt+D";
        try
        {
            var cfg = CoreServices.Settings.GetConfig();
            if (!string.IsNullOrWhiteSpace(cfg.ShowWindowHotkey))
                show = cfg.ShowWindowHotkey;
        }
        catch
        {
            // 配置损坏时使用默认值
        }

        if (_hotkeys is not null)
        {
            if (!_hotkeys.ApplyShowWindowHotkey(show) && notify)
                ShowHotkeyFailure(show, "显示主窗口");
        }
    }

    private void ShowHotkeyFailure(string hotkey, string action)
    {
        UiDispatcher.Post(() =>
            _tray?.ShowBalloon($"快捷键 {hotkey}（{action}）注册失败，可能已被其它程序占用或格式无效。",
                Forms.ToolTipIcon.Warning));
    }

    /// <summary>录制快捷键期间挂起全局热键；结束后恢复。</summary>
    private void OnHotkeyCaptureChanged(bool capturing)
    {
        void Apply()
        {
            if (capturing)
            {
                _hotkeys?.Suspend();
                return;
            }

            _hotkeys?.Resume();
            ApplyGlobalHotkeys(notify: false);
        }

        if (UiDispatcher.CheckAccess())
            Apply();
        else
            UiDispatcher.Post(Apply);
    }

    #endregion

    #region 宿主回调（核心层 → UI 的唯一接缝）

    private void WireHostCallbacks()
    {
        HostCallbacks.OnTrayIconChanged += visible =>
            UiDispatcher.Post(() =>
            {
                if (_tray is not null)
                    _tray.Visible = visible;
            });
        HostCallbacks.OnGlobalHotkeysChanged += () =>
            UiDispatcher.Post(() => ApplyGlobalHotkeys());
        HotkeyCaptureState.Changed += OnHotkeyCaptureChanged;
        HostCallbacks.OnExitApp += () => UiDispatcher.Post(ExitApp);
        // 更新时也要走完整的退出路径：先释放托盘 / 钩子 / 窗口，更新器才能拿到 exe 锁。
        HostCallbacks.OnBeforeExitForUpdate += () => UiDispatcher.Post(ExitApp);
        HostCallbacks.SetClipboardText += text =>
            UiDispatcher.Post(() =>
            {
                try { Forms.Clipboard.SetText(text); } catch { /* 被占用 */ }
            });
        HostCallbacks.RestartElevated += asAdmin => UiDispatcher.Post(() => RestartProcess(asAdmin));
        HostCallbacks.OnArpThreatDetected += item => UiDispatcher.Post(() =>
            _tray?.ShowBalloon($"ARP 防护：{item.Message}", Forms.ToolTipIcon.Warning));
        HostCallbacks.PickExecutable = () =>
        {
            using var dlg = new Forms.OpenFileDialog { Filter = "可执行文件 (*.exe)|*.exe", Multiselect = false };
            return dlg.ShowDialog() == Forms.DialogResult.OK ? dlg.FileName : null;
        };
        HostCallbacks.PickFolder = () =>
        {
            using var dlg = new Forms.FolderBrowserDialog();
            return dlg.ShowDialog() == Forms.DialogResult.OK ? dlg.SelectedPath : null;
        };
        HostCallbacks.PickFiles = filter =>
        {
            using var dlg = new Forms.OpenFileDialog
            {
                Filter = string.IsNullOrWhiteSpace(filter) ? "所有文件|*.*" : filter,
                Multiselect = true,
            };
            return dlg.ShowDialog() == Forms.DialogResult.OK ? dlg.FileNames : null;
        };
        HostCallbacks.SaveFile = (suggested, filter) =>
        {
            using var dlg = new Forms.SaveFileDialog
            {
                FileName = suggested,
                Filter = string.IsNullOrWhiteSpace(filter) ? "所有文件|*.*" : filter,
            };
            return dlg.ShowDialog() == Forms.DialogResult.OK ? dlg.FileName : null;
        };
        HostCallbacks.OnActivateTab += tab => UiDispatcher.Post(() =>
        {
            var tool = tab?.StartsWith("tools/", StringComparison.OrdinalIgnoreCase) == true
                ? tab["tools/".Length..]
                : tab;
            OpenFeatureOrLauncher(tool);
        });
        HostCallbacks.OnShowMainWindow += () => UiDispatcher.Post(ShowMainWindow);
        // 兼容旧回调：开发环境与熔岩环境已并入主窗口，监控仍打开对应独立工具
        HostCallbacks.OnShowDevelopmentWindow += () =>
            UiDispatcher.Post(() => OpenFeatureOrLauncher("devenv"));
        HostCallbacks.OnShowMonitorWindow += () =>
            UiDispatcher.Post(() => OpenFeatureOrLauncher("network"));

        // SigXor 模块接线：核心层与工具目录通过 HostCallbacks 触发模块能力
        HostCallbacks.OnOpenScreenshot += () => UiDispatcher.Post(() => _sigXor?.StartCapture());
        HostCallbacks.OnOpenSigXorSettings += section => UiDispatcher.Post(() => OpenSigXorSettingsTab(section));
        HostCallbacks.OnOpenSigXorUpdate += () => UiDispatcher.Post(() => _sigXor?.OpenUpdateWindow());
    }

    private void OpenSigXorSettingsTab(SettingsSection section)
    {
        string tab = section switch
        {
            SettingsSection.Hotkeys => "hotkeys",
            SettingsSection.Service => "service",
            _ => "general",
        };
        WebShellHost.Open("/settings?tab=" + tab);
    }

    private static void RestartProcess(bool asAdmin)
    {
        var processPath = Environment.ProcessPath;
        string fileName;
        string arguments;
        // `dotnet run`: ProcessPath is dotnet.exe → relaunch the app assembly under BaseDirectory.
        // Published single-file: ProcessPath is DevEnv.exe（Assembly.Location 在单文件下为空）。
        if (processPath is not null
            && Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var dll = Path.Combine(AppContext.BaseDirectory, HostIdentity.AssemblyFileName);
            if (!File.Exists(dll))
                return;
            fileName = processPath;
            arguments = $"\"{dll}\"";
        }
        else
        {
            fileName = processPath ?? string.Empty;
            arguments = string.Empty;
        }

        if (string.IsNullOrEmpty(fileName))
            return;

        try
        {
            if (asAdmin)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = Environment.CurrentDirectory,
                });
            }
            else
            {
                // explorer 降权重启：去掉管理员令牌
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = string.IsNullOrEmpty(arguments) ? $"\"{fileName}\"" : $"\"{fileName}\" {arguments}",
                    UseShellExecute = true,
                });
            }

            if (Current is HostApplication running)
                running.ExitApp();
        }
        catch (Win32Exception)
        {
            // UAC 已取消
        }
        catch (Exception ex)
        {
            Forms.MessageBox.Show(
                $"无法重启: {ex.Message}", "燧岚工具箱",
                Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning);
        }
    }

    #endregion

    /// <summary>仅用于 RegisterHotKey 的 HWND_MESSAGE 窗口。</summary>
    private sealed class MessageWindow : NativeWindow, IDisposable
    {
        private readonly Action<int, IntPtr> _onMessage;

        public MessageWindow(string caption, Action<int, IntPtr> onMessage)
        {
            _onMessage = onMessage;
            var parameters = new CreateParams
            {
                Caption = caption,
                Parent = new IntPtr(HwndMessage),
                Style = 0,
                ExStyle = 0,
                X = 0,
                Y = 0,
                Width = 0,
                Height = 0,
            };
            CreateHandle(parameters);
        }

        protected override void WndProc(ref Message m)
        {
            _onMessage(m.Msg, m.WParam);
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
                DestroyHandle();
        }
    }
}
