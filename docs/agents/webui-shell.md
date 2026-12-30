# Vue 单页壳（主窗口）参考

> AGENTS.md 的参考文档，覆盖主窗口壳、菜单与路由、工具页迁移与前端自检。
> 通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 入口与窗口

- 入口：二次启动或 `Ctrl+Alt+D` → `WebShellHost.Open()` → `SigxorToolbox/WebShell/WebShellWindow.xaml` / `.xaml.cs`（WPF `Window`）。
- 主界面是单个 WPF `WebView2` 控件（`Microsoft.Web.WebView2.Wpf.WebView2`）承载的 Vue SPA，使用 **系统标题栏**（`WindowStyle="SingleBorderWindow"`、`ResizeMode="CanResize"`）：程序图标、标题、最小化 / 最大化 / 关闭、拖动与边缘缩放全部由系统标题栏承担，系统标题栏文字由 SPA 写入 `document.title`（格式 `燧岚工具箱 · 页面标题`，路由 `afterEach` 更新），`WebShellWindow` 监听 `DocumentTitleChanged` 同步到 `Title`。`MenuBar.vue` 只负责顶部菜单（菜单项与设置 / 帮助，不绘制品牌标识），**不要**再往菜单栏加窗口按钮或恢复无边框自绘标题栏（`FramelessWindowFrame` 已删除）；
- 默认 960 × 680 DIP，首次显示经 `CursorScreen` 居中到鼠标所在显示器工作区，主界面非置顶，失焦不自动收起，按 Win 键最小化到任务栏，关闭窗口即退出程序（不常驻托盘、不在后台运行）。
- AI 助手已独立为 SigxorAssistant，熔岩剪贴板已独立为 SigxorClipboard，熔岩翻译与语音输入已独立为单独项目，文件快速预览已独立为 SigxorPreview，编码工具箱已独立为 SigEncrypt，截屏（截图 OCR 取色）已独立为 SigCapture，都不再出现在顶部菜单或工具目录；SigxorToolbox 不再有独立窗口。
- **不要再恢复任何独立启动器、工具窗、设置窗或关于窗**；宿主壳一律 WPF，不得新增 WinForms 窗体或控件（设计规范 `UI-14`）。

## 顶部菜单与工具目录

- 首页 `#/` 是系统监控仪表盘（`webui/src/pages/HomePage.vue`）：CPU / 内存 / 系统盘 / 网络四张指标卡、每核负载、提交内存、磁盘读写、GPU、进程亮点、系统计数与运行信息；60 次采样趋势线，显示项与刷新间隔可在右侧抽屉调整。采样走 `SigxorToolbox.Core/SystemMonitor`，界面只用 `monitor.stream.start` / `monitor.stream.stop` 开关宿主推送并监听 `monitor.snapshot` 事件，不再逐秒轮询 bridge；离开首页或窗口隐藏立即停止推送，详见 [system-monitor.md](system-monitor.md)。
- 顶部菜单在 `webui/src/components/chrome/MenuBar.vue`：按 `catalog.get` 的 `inMenu` 分组渲染「实用工具」（13，含文件与图像 / 监控 / 系统维护分类）「系统工具」（Windows 管理程序）两个 Windows 风格一级下拉菜单，一级菜单展开分类列表，悬停 / 点击分类再展开二级子菜单，点击工具项执行动作（路由 / 系统程序 / 工具占位）；页面级工具目录（`pages/ToolCatalogPage.vue`）已移除，`/catalog` 与旧 `/catalog/:group` 路由重定向到首页。紧随其后是「开发环境」「熔岩环境」两个一级菜单（点击直接进入对应工作区路由），「设置」「帮助」排在熔岩环境之后。内容区、13 个工具、设置、关于都是 SPA 路由。
- 工具目录：C# 侧 `SigxorToolbox/Infrastructure/ToolCatalog.cs` 的 `Groups`（只有 `utility`，`ShowInMenu` 为 true）供 bridge 的 `catalog.get` 使用，「系统工具」分组由 `WebShellBridge.BuildSystemGroup` 追加且 `inMenu=true`；前端菜单与懒加载路由在 `webui/src`。开发环境 / 熔岩环境固定为 `#/devenv` / `#/lava`。
- **新增工具**要同时更新：`ToolCatalog.Groups`（顶部菜单与分类子菜单）、`WebShellBridge.MigratedToolRoutes`（id → 路由）、Vue 路由与页面，并在 `--webui-full-check` 里补一条工具页检查。`catalog.get` 对已迁移项返回 `action="route"` + `route`，`MenuBar` 直接 `router.push`。
- **不要再恢复 `ToolWindowHost`、`ToolWindow`、独立工具窗或本地原生内容区**。工具页与 bridge 的映射见 `webui/src/tools/` 与 `WebShellBridge.MigratedToolRoutes`。

## WiFi 密码查看器

WxImage / WxMusic / WxVideo 三个媒体工具已移除（2.3.x），图片、音频、视频的查看与播放由独立项目 SigxorPreview（燧岚快速预览）承担；JSON 格式化器、WxNote 记事本、文本对比也已移除（2.3.25），文件哈希计算器已移除（2.3.27），编码工具箱已独立为 SigEncrypt（2.3.37），颜色工具已迁移到 sigxor.top（2.3.38），图像格式转换已独立为 SigConvert（2.3.39），截屏已独立为 SigCapture（2.3.41）。WiFi 密码查看器仍是 SPA 路由（`#/tools/wifi-password`），界面在 `webui/src/tools/`，逻辑在 `SigxorToolbox.Core`（WiFi 扫描 `Wifi/`、文本读写 `TextTools/`）与 bridge 的 `text.read` / `files.writeText`（WiFi 密码导出复用）；音频视频文件通过 `files.local` 的 Range 响应交给 HTML5 `<audio>/<video>`。

不再有内嵌 C++ exe、`BundledTools` 或 `scripts/build-bundled-tools.ps1`；旧 `WiFiPasswordViewer/` 与 `WxMedia/` 目录已在迁移完成后删除。新增 / 删除这类工具要同时改 `ToolCatalog.UtilityDefinitions`、`WebShellBridge.MigratedToolRoutes`、Vue 路由与页面，并补 `--webui-full-check` 工具页检查。

## 窗口与启动行为

- **多屏跟鼠标**：主窗口等在**首次显示**时经 `CursorScreen` 居中到鼠标所在显示器工作区，不要用 `SystemParameters.WorkArea`（只描述主屏）或 `CenterScreen`。已可见的窗口不要强行挪位置；有可见 Owner 的模态框继续 `CenterOwner`。
- **启动时预热**：`App` 在 `DispatcherPriority.ApplicationIdle` 首次空闲时调 `WebShellHost.PrewarmAsync()`，预热时临时设 `ShowActivated=false`、`ShowInTaskbar=false` 把窗口移到虚拟屏外且不抢激活，**保持可见**直到 SPA 握手完成；`ShowAndActivate` 再恢复 `ShowActivated` / `ShowInTaskbar`、把窗口挪回光标所在屏居中并 `Activate()` + `WindowPlacement.ForceForeground`。不能预热后 `Hide()` 再 `Show()`（DWM / WebView2 会先露出旧帧或白屏，表现为启动闪一下）。**不要**给主窗口加失活自动隐藏。

## 快捷方式数据与开始菜单同步

- `data.json` 的 `LauncherLayout`、`NativeAtomList` / `FolderAtomList` / `WebAtomList` 仍保留，供旧数据兼容与开始菜单 / 快速访问同步使用，但界面已经全部移除，不要再恢复排序、分组、框选或添加按钮。
- `ShortcutService.EnsureStartMenuShortcuts` 仍可能在首次真实启动时后台补建受管开始菜单快捷方式。
- `StartMenuService` / `QuickAccessService` 的读写与对账逻辑保留在 `SigxorToolbox.Core`，不再有原生界面入口；Shell COM 必须在 STA 线程调用，读不到列表时跳过本次对账、绝不据此删数据。

## SIGXORTOOLBOX_START_PAGE 调试路由

`SIGXORTOOLBOX_START_PAGE` 经 `WebShellHost.RouteForStartPage` 转到 SPA：

- `devenv` / `lava` 进入工作区；
- `network|processes|services|ports|speed|net-repair|hosts|file-tools|disk-cleaner|startup|context-menu|regex|batch-rename|sysinfo` 进入对应工具路由；
- `settings` / `about` 进入对应页面；
- `tools|builtin|utility|maintenance|system` 打开首页（旧工具目录参数保留兼容，前端 `/catalog` 与 `/catalog/:group` 路由也重定向到首页）。

旧壳探针 `--shortcuts-check` / `--windows-check` / `--settings-check` 已删除；参数仍被识别但只写一条“请使用 --webui-full-check”的报告并退出。

## 前端构建、嵌入与 bridge

- `webui/` 是 Vue 3 + Vite + TypeScript + Pinia + Element Plus 单页；`make build` 会先构建它，`SigxorToolbox.csproj` 把 `webui/dist` 以 `LogicalName="webui/..."` 嵌入 exe，运行时由 `SigxorToolbox/WebShell/WebUiAssets.cs` 按内容指纹解压到 `文档\FNSoftware\SigxorToolbox\AppData\WebShell\WebUI\{hash}`。日常 `make run` 不构建 webui：`scripts/run-dev.ps1` 启动 `webui/` 的 Vite 开发服务器（`npm run dev`），通过 `SIGXORTOOLBOX_WEBUI_URL` 让宿主加载它并跳过嵌入资源映射，前端改动热更新；`SIGXORTOOLBOX_WEBUI_URL` 同时被 `WebShellWindow.BuildUrl` / `IsAppUri` 与 `WebShellBridge.IsTrustedOrigin` 认可为可信来源。
- 默认入口：从 2.0 起只有 Vue 单页壳，`--legacy-shell` / `SIGXORTOOLBOX_SHELL=legacy` 或 `--webui` / `SIGXORTOOLBOX_SHELL=web` 都不再切换壳。单页通过 `SigxorToolbox/WebShell/WebShellBridge.cs` 的 WebMessage JSON-RPC 调用 `SigxorToolbox.Core`，不恢复 HTTP API。
- 整个进程只有一个常驻 WebView2：主窗口承载 SPA；翻译站点目录与独立翻译窗已随熔岩翻译独立项目迁出，SigxorToolbox 不再加载外站。
- 设置两页签已迁到 Vue：`SettingsPage.vue` + `GeneralTab` / `HotkeysTab`；快捷键用宿主 `HotkeyCaptureService`（临时 `WH_KEYBOARD_LL`，录制期间 `HotkeyCaptureState` 挂起全局热键）。截屏设置与 OCR 模型管理已随 SigCapture 迁出。
- 页签统一用 `components/ui/WindowsTabs.vue`（Windows 10 风格：选中项深色文字 + 蓝色下划线，悬停浅灰底，底部 1px 基线）。设置页、熔岩环境与各工具页都通过它渲染 `el-tab-pane`；**新页面不要再直接写 `el-tabs`**，也不要复制这套外观 CSS。

## 迁移状态（P2–P5）

- P2–P3 已迁移全部工具（表单 / 文件工具 + 进程 / 服务 / 网络 / 端口 / 测速 / 断网修复 + WiFi 密码查看器），页面在 `webui/src/tools/`，按路由懒加载。原 WxMedia 三件套（图片 / 音乐 / 视频）已移除，文件预览已独立为 SigxorPreview；JSON 格式化器、WxNote 记事本、文本对比与文件哈希计算器已删除，编码工具箱已独立为 SigEncrypt，ARP 防护已独立为 SigARP，截屏已独立为 SigCapture。
- P3 已迁移开发环境（`#/devenv`，`SigxorToolboxWorkspace.vue`）与熔岩环境（`#/lava`，`LavaWorkspace.vue`）；原 P4 剪贴板已独立为 SigxorClipboard，SigxorToolbox 不再提供 `#/clipboard` 路由、`Ctrl+Space` 热键或 `clipboard.*` 历史接口（`clipboard.setText` 仅保留给页面内复制按钮）。
- `files.local` 的 206 响应必须用限长流（`RangeReadStream`），WebView2 会读完整个传入的 Stream，不认 `Content-Length`。

## 自检

```bash
SigxorToolbox.exe --webui-check %TEMP%\webui.txt
SigxorToolbox.exe --webui-full-check %TEMP%\webui-full.txt
```

- `--webui-check` 覆盖窗口 / Bridge / 菜单与二级下拉子菜单 / 设置三页签 / 关于页 / 主题 / RPC / `files.local` Range / JS 未捕获错误。
- `--webui-full-check` 会额外验证设置保存往返，用 `SendInput` 注入 `Ctrl+Alt+F10` 验证快捷键录制，并检查全部工具页、开发 / 熔岩工作区，还有 `files.list` 文件夹列表、监控快照、断网适配器 / 历史、系统工具图标地址。
