using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using SigxorToolbox.Core;
using SigxorToolbox.Core.Input;
using SigxorToolbox.Core.LavaEnv.Services;
using SigxorToolbox.Core.NetworkRepair.Services;
using SigxorToolbox.Core.Services;
using SigxorToolbox.Core.Updates;
using SigxorToolbox.Host.Infrastructure;
using SigxorToolbox.Host.Themes;
using SigxorToolbox.Host.WebShell;
using SigxorToolbox.Host.Windows;
using Microsoft.Win32;

namespace SigxorToolbox.Host;

/// <summary>
/// WPF 宿主应用：探针分发、全局热键与单实例。
/// 不常驻托盘也不在后台运行：关闭主窗口即退出进程。
/// 主界面是 <see cref="WebShellWindow"/>（单个 WebView2 承载 Vue SPA），宿主壳一律 WPF。
/// </summary>
public partial class App : System.Windows.Application
{
    private const int HwndMessage = -3;

    /// <summary>仅用于 RegisterHotKey 的消息窗口，不承载任何功能页面。</summary>
    private HwndSource? _hotkeySource;
    private HwndSourceHook? _hotkeyHook;
    private GlobalHotkeys? _hotkeys;
    private bool _exiting;

    public App()
    {
        UiDispatcher.Initialize();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnUnhandledException;
        // 后台线程异常不走 Dispatcher，这里也落盘一份。
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            WriteCrashLog(args.ExceptionObject as Exception, "AppDomain");
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteCrashLog(args.Exception, "Task");
            args.SetObserved();
        };

        string[] args = e.Args;

        // Vue 单页壳自检：窗口 / Bridge / 菜单 / 设置 / 主题 / RPC 往返
        int webUiCheckIndex = IndexOfArg(args, WebShellProbe.Argument);
        if (webUiCheckIndex >= 0)
        {
            RunWebShellProbeAsync(NextArg(args, webUiCheckIndex));
            return;
        }

        // Vue 壳完整自检：额外验证工具页、RPC 与设置保存往返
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
            "--sigxor-check", "--sigxor-smoke", "--sigxor-theme-smoke",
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
        int applyIndex = IndexOfArg(args, ContextMenuService.ElevatedArgument);
        if (applyIndex >= 0 && applyIndex + 1 < args.Length)
        {
            ContextMenuService.ExecuteElevatedRequest(args[applyIndex + 1]);
            Finish(0);
            return;
        }

        // 断网修复提权子进程：执行修复步骤、回写结果后退出（绕过单实例）
        int netRepairIndex = IndexOfArg(args, NetworkRepairElevation.Argument);
        if (netRepairIndex >= 0 && netRepairIndex + 1 < args.Length)
        {
            Finish(NetworkRepairElevation.ExecuteElevatedRequest(args[netRepairIndex + 1]));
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
                    MessageBox.Show(
                        "Hosts 文件编辑器需要管理员权限，已取消提权，编辑器不会打开。",
                        "需要管理员权限",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
                Finish(0);
                return;
            }

            var hostsWindow = new HostsEditWindow();
            hostsWindow.Closed += (_, _) => Shutdown();
            CursorScreen.Center(hostsWindow);
            hostsWindow.Show();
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

        // 不驻留托盘也不在后台运行：主窗口在首个空闲时预热并直接显示，
        // 关闭主窗口即退出进程；热键挂在专用隐藏 HWND 上，仅在运行期间可用。
        if (!DevMode.IsEnabled)
            SingleInstance.StartActivateListener(ShowMainWindow);
        if (DevMode.ShouldRegisterHotkeys())
        {
            EnsureHotkeyHost();
            StartupTrace.Mark("hotkey host");
        }

        WebShellHost.MainWindowClosed += () => UiDispatcher.Post(ExitApp);

        var startPage = Environment.GetEnvironmentVariable("SIGXORTOOLBOX_START_PAGE");

        // 启动后的首个空闲时刻预热主窗口（屏幕外完成布局与首帧渲染），
        // 之后 Ctrl+Alt+D / 二次启动唤起时只是把窗口摆出来，不再临时创建、不会闪。
        Dispatcher.BeginInvoke(
            new Action(() =>
            {
                _ = PrewarmAndOpenWebShellAsync(startPage);

                // 开始菜单目录 SigxorToolbox 内只保留「燧岚工具箱.lnk」一个启动快捷方式
                // （BRAND-05，英文搜索别名已废弃）；调试运行（dotnet.exe）会自动跳过。
                try { CoreServices.StartMenu.EnsureSelfShortcuts("燧岚工具箱"); } catch { /* 后台同步失败不影响启动 */ }
            }),
            DispatcherPriority.ApplicationIdle);

        StartupTrace.Mark("startup complete");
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
                StartupTrace.Mark("updated to v" + UpdateStartupHooks.UpdatedTo);
                return;
            }

            if (UpdateStartupHooks.ManualRollback)
            {
                MessageBox.Show(
                    "已手动回滚到上一版本。", "燧岚工具箱",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!string.IsNullOrWhiteSpace(UpdateStartupHooks.RolledBackTo))
            {
                MessageBox.Show(
                    $"更新失败，已回滚到 v{UpdateStartupHooks.RolledBackTo}。", "燧岚工具箱",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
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
        try { Shutdown(exitCode); } catch { /* 消息循环尚未启动 */ }
        Environment.Exit(exitCode);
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

    /// <summary>Vue 壳完整自检：验证工具页、RPC 往返与设置保存。</summary>
    private async void RunWebShellFullProbeAsync(string reportPath)
    {
        int exitCode = 1;
        try
        {
            CoreServices.Initialize();
            ThemeManager.ApplyFromSettings();
            WebShellHost.Enable();
            WireHostCallbacks();

            // 允许 SendInput 注入按键，完整自检用它验证快捷键录制
            Environment.SetEnvironmentVariable("SIGXORTOOLBOX_ALLOW_INJECTED_HOTKEYS", "1");

            exitCode = await WebShellProbe.RunAsync(
                string.IsNullOrWhiteSpace(reportPath) ? [] : [reportPath],
                extended: true);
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

    /// <summary>UI 线程未处理异常落盘到 文档\FNSoftware\SigxorToolbox\AppData\crash.log。</summary>
    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog(e.Exception, "Dispatcher");
        e.Handled = true;
    }

    private static void WriteCrashLog(Exception? exception, string source)
    {
        try
        {
            var dir = SigxorToolbox.Core.AppPaths.LocalDataDirectory;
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

    #region 主窗

    /// <summary>
    /// 创建仅用于 RegisterHotKey 的消息窗口（HWND_MESSAGE）。
    /// 用 HwndSource 而不是隐藏的 WPF Window：注册热键只需要一个 HWND，
    /// 省掉窗口模板 / 布局 / 合成器初始化，启动更快且不占窗口资源。
    /// </summary>
    private void EnsureHotkeyHost()
    {
        if (_hotkeySource is not null)
            return;

        _hotkeySource = new HwndSource(new HwndSourceParameters("SigxorToolboxHotkeyHost")
        {
            ParentWindow = new IntPtr(HwndMessage),
            WindowStyle = 0,
            Width = 0,
            Height = 0,
        });
        EnsureHotkeys(_hotkeySource);
    }

    /// <summary>Ctrl+Alt+D / 二次启动：显示并激活产品主窗口。</summary>
    private void ShowMainWindow() => WebShellHost.Open();

    /// <summary>
    /// 按 id 打开 SPA 路由。
    /// <c>SIGXORTOOLBOX_START_PAGE</c> 与 <see cref="HostCallbacks.OnActivateTab"/> 共用。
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
            if (_hotkeyHook is not null && _hotkeySource is not null)
                _hotkeySource.RemoveHook(_hotkeyHook);
            _hotkeyHook = null;
            _hotkeys?.Dispose();
            _hotkeys = null;
            try { _hotkeySource?.Dispose(); } catch { /* 已在退出路径 */ }
            _hotkeySource = null;

            WebShellHost.Close();
        }
        catch (Exception ex)
        {
            WriteCrashLog(ex, "ExitApp");
        }
        finally
        {
            try { Shutdown(); } catch { /* 消息循环尚未启动 */ }
            // 个别 COM / 浏览器子进程会让清理滞留；更新器和用户都要求进程确实退出。
            Environment.Exit(0);
        }
    }

    #endregion

    #region 全局热键

    private void EnsureHotkeys(HwndSource source)
    {
        var hwnd = source.Handle;
        if (_hotkeys is null)
        {
            _hotkeys = new GlobalHotkeys(hwnd);
            _hotkeys.ShowWindowPressed += ShowMainWindow;
        }
        else
        {
            _hotkeys.Rebind(hwnd);
        }

        _hotkeyHook ??= (IntPtr _, int msg, IntPtr wParam, IntPtr _, ref bool handled) =>
        {
            if (_hotkeys!.HandleMessage(msg, wParam))
                handled = true;
            return IntPtr.Zero;
        };
        source.AddHook(_hotkeyHook);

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
            MessageBox.Show(
                $"快捷键 {hotkey}（{action}）注册失败，可能已被其它程序占用或格式无效。",
                "燧岚工具箱",
                MessageBoxButton.OK,
                MessageBoxImage.Warning));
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
        HostCallbacks.OnGlobalHotkeysChanged += () =>
            UiDispatcher.Post(() => ApplyGlobalHotkeys());
        HotkeyCaptureState.Changed += OnHotkeyCaptureChanged;
        HostCallbacks.OnExitApp += () => UiDispatcher.Post(ExitApp);
        // 更新时也要走完整的退出路径：先释放热键 / 窗口，更新器才能拿到 exe 锁。
        HostCallbacks.OnBeforeExitForUpdate += () => UiDispatcher.Post(ExitApp);
        HostCallbacks.SetClipboardText += text =>
            UiDispatcher.Post(() =>
            {
                try { System.Windows.Clipboard.SetText(text); } catch { /* 被占用 */ }
            });
        HostCallbacks.RestartElevated += asAdmin => UiDispatcher.Post(() => RestartProcess(asAdmin));
        HostCallbacks.PickExecutable = () =>
        {
            var dlg = new OpenFileDialog { Filter = "可执行文件 (*.exe)|*.exe", Multiselect = false };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        };
        HostCallbacks.PickFolder = () =>
        {
            var dlg = new OpenFolderDialog();
            return dlg.ShowDialog() == true ? dlg.FolderName : null;
        };
        HostCallbacks.PickFiles = filter =>
        {
            var dlg = new OpenFileDialog
            {
                Filter = string.IsNullOrWhiteSpace(filter) ? "所有文件|*.*" : filter,
                Multiselect = true,
            };
            return dlg.ShowDialog() == true ? dlg.FileNames : null;
        };
        HostCallbacks.SaveFile = (suggested, filter) =>
        {
            var dlg = new SaveFileDialog
            {
                FileName = suggested,
                Filter = string.IsNullOrWhiteSpace(filter) ? "所有文件|*.*" : filter,
            };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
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

    }

    private static void RestartProcess(bool asAdmin)
    {
        var processPath = Environment.ProcessPath;
        string fileName;
        string arguments;
        // `dotnet run`: ProcessPath is dotnet.exe → relaunch the app assembly under BaseDirectory.
        // Published single-file: ProcessPath is SigxorToolbox.exe（Assembly.Location 在单文件下为空）。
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

            if (System.Windows.Application.Current is App running)
                running.ExitApp();
        }
        catch (Win32Exception)
        {
            // UAC 已取消
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"无法重启: {ex.Message}", "燧岚工具箱",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    #endregion
}
