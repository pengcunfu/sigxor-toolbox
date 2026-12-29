# 主窗口、性能诊断与 WinForms 约定参考

> AGENTS.md 的参考文档，覆盖主窗口的显示 / 开始菜单互斥、性能诊断与 WinForms 约定。
> 通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 主窗口与开始菜单

- **与开始菜单互斥**：开始菜单是置顶窗口，主窗口显示时会抢前台。老版本 Windows 由 `StartMenuExperienceHost` 承载，**新版 Windows 11（实测 build 26200）改由 `SearchHost` 承载**，窗口类仍是 `Windows.UI.Core.CoreWindow`、标题「搜索」；`ShellStartMenu` 两种宿主都要认。
- 打开主窗口前 `WebShellHost.Open` 经 `ShellStartMenu.DismissIfOpen()` 给开始菜单发 Esc（开始菜单在前台时直接发，否则先 `SetForegroundWindow`），并延迟约 120ms 再显示。
- 主窗口可见期间 `WinKeyDismissHook` 监听真实 Win 键按下（只监听不拦截，开始菜单照常弹出），先把自己的窗口收起，避免开始菜单被压在主窗口下面。Win 钩子只在可见期间安装，隐藏后卸载。
- 主窗口**不设 Owner**：从最小化 / 二次启动唤起时只允许出现主窗口本身，不把别的窗口一起拉出来。
- 启动行为：`HostApplication` 在 `Application.Idle` 首次触发时预热主窗口并**直接显示主界面**；带 `DEVENV_START_PAGE` 调试路由时只打开目标路由。`Ctrl+Alt+D` / 二次启动仍可唤出或还原主窗口。
- **不常驻托盘、不在后台运行**：没有托盘图标；用户关闭主窗口（标题栏关闭按钮）时 `WebShellHost.MainWindowClosed` 通知宿主走 `ExitApp` 退出进程；Win 键按下时主窗口最小化到任务栏，不隐藏成无窗口的后台进程。全局热键只在主窗口运行期间有效。
- **单实例与开发模式**：正式实例（Release）由 `DevEnv/Infrastructure/SingleInstance.cs` 的互斥锁保证单实例，二次启动唤醒已有主实例；开发模式（`make run` / Debug / `DEVENV_DEV=1`，见 `DevEnv/Infrastructure/DevMode.cs`）跳过单实例，可与正式版并存。全局热键统一经 `DevMode.ShouldRegisterHotkeys()` 判断：正式实例总是注册；开发模式只在没有正式实例运行（`SingleInstance.IsPrimaryRunning()` 为 false）时注册 `RegisterHotKey`，与正式版并存时跳过以免两边同时响应。新增全局热键入口时要同样判断 `DevMode.ShouldRegisterHotkeys()`。
- 设置只在 SPA 设置页；**不要**再加托盘菜单或「启动器…」「启动语音服务」「停止语音服务」。截屏已独立为 SigCapture。

## 性能与诊断

- **启动追踪**：`DEVENV_STARTUP_TRACE=1` 会把各启动阶段耗时、工作集 / 私有内存写入 `文档\FNSoftware\DevEnv\AppData\startup.log`（每次启动覆盖）。排查启动或内存问题先用它拿基线，不要靠肉眼猜。
- **全局热键宿主是消息窗口**：`EnsureHotkeyHost` 用 `NativeWindow` + `HWND_MESSAGE`（`CreateParams.Parent = -3`），不要改回隐藏的 WinForms `Form`；后者会多一次窗口创建与消息循环开销。
- **全局热键跟随宿主生命周期**：主窗句柄就绪后注册，窗口关闭时释放；句柄重建时需 `Rebind` 补注册。热键挂在 `HostApplication` 启动时创建的**隐藏 HWND**（`_hotkeyHost`）上，不依赖任何窗口。
- **注入按键**：`DEVENV_ALLOW_INJECTED_HOTKEYS=1` 只用于自动化验证热键链路；默认忽略 `LLKHF_INJECTED`，避免程序自己注入文字时再次触发热键。

## WinForms 界面约定

- **宿主不依赖 WPF / XAML**。`DevEnv.csproj` 只开 `UseWindowsForms`；WebView2 包自带的 `Microsoft.Web.WebView2.Wpf.dll` 引用由 `RemoveWebView2WpfReference` target 从编译与输出中移除。原生窗口一律是 WinForms `Form`（`WebShellWindow`、Hosts 编辑器），不要再引入 XAML、WPF 控件或主题资源字典。
- **UI 线程调度统一走 `UiDispatcher`**：后台线程（低级键盘钩子回调、更新下载进度、单实例唤醒、WebView2 事件续延）回 UI 一律 `UiDispatcher.Post(...)`，同步等待用 `UiDispatcher.Send(...)`，判断用 `UiDispatcher.CheckAccess()`；不要直接跨线程碰控件。`UiDispatcher` 在 `Program.Main` 启动消息循环前初始化，底层是 WinForms 同步上下文。
- **入口与退出**：`Program.Main` 用 `Application.Run(new HostApplication(args))` 运行消息循环；探针在 `HostApplication` 构造阶段分发，跑完用 `Finish(exitCode)`（`ExitThread` + `Environment.Exit`）。`ExitApp` 先释放热键 / 主窗，再退出进程；关闭主窗口与自更新都走 `ExitApp`。UI 未处理异常经 `Application.ThreadException` 写 `文档\FNSoftware\DevEnv\AppData\crash.log`。
- **主窗口**：`WebShellWindow : Form` 使用系统标题栏（`FormBorderStyle.Sizable`），`AutoScaleMode.None`，尺寸按 `LauncherGeometry`（DIP）× 屏幕缩放换算为物理像素，由 `CursorScreen` 居中；关闭窗口即退出程序（不再取消关闭后 `Hide()`）。预热时通过 `WindowPlacement.SetToolWindow` 挂 `WS_EX_TOOLWINDOW` 隐藏任务栏入口（不要改 `ShowInTaskbar`，会重建句柄并破坏 WebView2）。
- **颜色**：Vue 界面颜色走 `webui/src/styles/tokens.css` / `theme.css` 的 CSS 变量；`ThemeManager` 只保存 `DarkMode` 状态并触发 `ThemeChanged` 供 bridge 推送 `theme.changed`。原生浮层使用固定功能性配色（深色工具条等），Hosts 编辑器与更新窗使用系统色，不随主题切换。
- **坐标与 DPI**：进程在 `Program.Main` 调用 `Application.SetHighDpiMode(HighDpiMode.PerMonitorV2)`；原生浮窗的坐标按物理像素运算（`ScreenService` / `PixelRect`），绘制尺寸以 `DeviceDpi / 96` 或屏幕缩放比例换算，不要直接套用 DIP 数值。
- 不透明窗口不要设置带 alpha 的 `BackColor`；需要圆角用 `Region` 裁剪。
