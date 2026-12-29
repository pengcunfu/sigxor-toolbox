# SigXor 模块（截图 OCR 取色）

> AGENTS.md 的参考文档，覆盖 SigXor 模块的目录、基础设施、快捷键、截图 / OCR / 取色与自检。
> 修改该模块前先读本文；通用硬性约定见 [AGENTS.md](../../AGENTS.md)。
>
> 文件快速预览已独立为单独项目 `..\SigXorQuickLook`（显示名「燧岚快速预览」），DevEnv 不再提供预览浮窗、预览内容视图、预览设置与 `#/preview` 路由，旧数据目录 `文档\FNSoftware\SigXor` 保持原样供其首次启动导入设置。

## 目录与命名空间

| 位置 | 内容 |
|------|------|
| `DevEnv.Core/SigXor/` | 纯逻辑：编码检测（`EncodingService`，文本工具复用）、文件类型识别（`FileEntry` / `FileTypeDetector` / `FileSystemService`，供 `files.list` 等使用）、快捷键与屏幕几何。命名空间 `DevEnv.Core.SigXor.*` |
| `DevEnv/SigXor/` | WinForms 界面与系统能力：截图 / OCR / 取色（不再依赖 WPF）。命名空间 `DevEnv.Host.SigXor.*` |
| `DevEnv/SigXor/SigXorHost.cs` | **模块装配入口**。原 SigXor 的 `App` 已改造为此类：不再继承 `Application`、不再自带托盘 / 单实例 / 独立入口（这些统一由 `DevEnv.Host.HostApplication` 提供），只保留模块自己的接线与生命周期 |
| `DevEnv/SigXor/Toolkit/Capture/` | 选区窗、截图预览窗、工具条、屏幕捕获与截图服务（全部 WinForms / GDI+） |
| `DevEnv/SigXor/Toolkit/Ocr/` | OCR 引擎、模型管理与识别结果窗 |
| `DevEnv/SigXor/Services/` | 多屏几何（`ScreenService`）、原生窗口定位（`WindowPlacement`）、设置与更新服务 |

## 基础设施与宿主接线

- **不要再引入第二套基础设施**。托盘、单实例、自启动、更新、异常日志一律用 DevEnv 现有的（`TrayIconHost`、`SingleInstance`、`AutostartHelper`、`CoreServices.Update` + `DevEnv.Core/Updates`）。SigXor 自带的 `TrayIconService` / `SingleInstanceService` / `Updater` / `App` / `Program` 是未接线的遗留代码，**已删除**，不要接回去；模块的更新窗口只能包装 `CoreServices.Update`。
- 模块要暴露能力给宿主，走 `DevEnv.Core.HostCallbacks`（`OnOpenScreenshot` / `OnOpenSigXorSettings` / `OnOpenSigXorUpdate`），不要在 Core 里直接碰 UI。
- SigXor 的数据目录仍是 `文档\FNSoftware\SigXor`（与 DevEnv 的 `文档\FNSoftware\DevEnv` 并存），旧版 SigXor 配置与模型在首次启动时自动迁移。
- **开机自启只有一个开关**：DevEnv「设置 → 常规」里的 `SelfStarting`（data.json）是唯一事实来源，落盘到注册表 `HKCU\...\Run`。SigXor 的设置页里**不再有**同名勾选框（已并入宿主设置对话框），需要改自启就去宿主的「常规」页签。
- **设置全部在 Vue 设置页**：`webui/src/pages/SettingsPage.vue` 的平铺三页签「常规」「快捷键」「服务与模型」，数据经 bridge 的 `settings.*` / `sigxor.settings.*` / `sigxor.service.*` / `sigxor.component.*` / `sigxor.model.*` 读写。旧设置窗与三个设置视图已删除，不要再恢复。**「关于与帮助」是 SPA 的 `#/about` 路由**，从顶部菜单「帮助」进入。主窗口顶部菜单与状态栏都在 Vue 里（`MenuBar.vue` / `StatusBar.vue`），不要再造 WinForms 菜单 / 设置框。
- **语音输入已独立为单独项目**：DevEnv 不再提供 `#/tools/voice-input` 工具页、语音设置、`sigxor.voice.*` bridge 接口与语音引擎组件；`Toolkit/Voice`、`Toolkit/Input`、`SpeechModelManager`、`VoiceOverlayWindow` 已删除，不要再恢复设置里的语音页签或 `ServiceTab` 的语音卡片。
- **快捷键统一在「设置 → 快捷键」**：显示主窗口由 `GlobalHotkeys` 通过 `RegisterHotKey` 注册（`data.json` 的 `Config.ShowWindowHotkey`，默认 `Ctrl+Alt+D`）；截屏组合在「设置 → 快捷键」页修改。全局组合键录制走宿主 `HotkeyCaptureService`（临时低级键盘钩子，录制期间 `HotkeyCaptureState` 会挂起 `GlobalHotkeys`，见 [webui-shell.md](webui-shell.md)）；常规页保存走 `SettingsService.SaveGeneral`，快捷键页走 `SaveHotkeys`，两者不得互相覆盖。AI 助手已独立为 SigXorAI，熔岩剪贴板已独立为 SigXorClipboard，熔岩翻译与语音输入已独立为单独项目，文件快速预览已独立为 SigXorQuickLook，不再由 DevEnv 注册热键或提供菜单入口。

## 全局键盘钩子

- SigXor 用自己的 `GlobalHotkeyService`（`WH_KEYBOARD_LL`，处理截屏组合键），与 DevEnv 的 `RegisterHotKey` 体系**并存但不冲突**（前者管截图，后者管显示主窗口）。
- 多个 SigXor 功能共用一个钩子时靠 `GlobalHotkeyRouter` 的**优先级**排序（当前截图 300）。
- 快捷键录制期间 `HotkeyCaptureState.IsCapturing` 为 true，路由直接放行按键，避免录制时触发截图。
- 钩子分发前用 `ShortcutDefinition.NormalizeModifierKey` 把通用 `VK_MENU` / `VK_CONTROL` / `VK_SHIFT` 按 `LLKHF_EXTENDED` 修正成左右专用码。

## 自检探针

改动模块后跑：

```bash
DevEnv\bin\Release\net10.0-windows\DevEnv.exe --sigxor-check %TEMP%\sigxor.txt
```

两组探针：窗口 / 视图能否加载（`--sigxor-smoke`）、主题状态切换与 `ThemeChanged` 事件是否生效（`--sigxor-theme-smoke`，原生窗口配色固定，主题由 Vue SPA 渲染）。设置页的三个页签由 `--webui-check` 覆盖；旧的 `--settings-check` 与预览探针 `--sigxor-preview-smoke` 已删除。

## 截图浮层

- 原生浮层已全部改为 **WinForms + GDI+**，不依赖 WPF / XAML：选区 `RegionSelectorWindow`、预览/取色 `ScreenshotPreviewWindow`、工具条 `ScreenshotToolbarWindow`、OCR 结果 `OcrResultWindow`、更新窗 `UpdateWindow`。
- 选区遮罩 `RegionSelectorWindow` 是普通无边框不透明窗体（`FormBorderStyle.None`、`TopMost`、按物理像素铺满虚拟桌面）+ 双击缓冲 GDI+ 绘制：截图底图 1:1 绘制，选区外用四个半透明黑矩形压暗，选区边框、尺寸标签与顶部提示直接自绘，不依赖窗口透明；拖选时鼠标移动直接 `Invalidate()` 重绘。
- 截图数据用 `System.Drawing.Bitmap`（`ScreenCaptureService` 经 BitBlt 抓虚拟桌面、`Clone` 裁剪、`Forms.Clipboard.SetImage` 写剪贴板、PNG 保存）。
- 选区确认时先显示预览窗与工具条再关闭选区窗，避免中间露出未遮罩桌面；预览窗与工具条在选区窗显示后利用空闲时间只构造不显示（预建），等确认时直接 `ShowAt`。
- 预览窗按 1:1 显示选区，可拖动（`DragPositionChanged` 驱动工具条与 OCR 结果窗跟随）；取色模式下保持预览可见，GDI+ 自绘放大镜卡片、色块、HEX/RGB 文案，鼠标读取全局光标坐标采样像素（`LockBits` 取 15×15 邻域），`Shift` 切换 HEX/RGB、方向键 / WASD 微调、`C`/左键复制、右键 / `Esc` 退出。
- 工具条 `ScreenshotToolbarWindow` 是深色圆角胶囊 + 线性图标（GDI+ 自绘，按钮点击区域由布局计算），支持拖动与瞬时提示文案；它和选区 / 取色 / OCR 浮窗的配色都是固定功能性颜色，不随主题切换。旧的 WPF 主题脚本 `theme-sigxor-xaml*.ps1` 已随 XAML 一并删除。

## 合并上游 SigXor 版本

上游 SigXor 为 WPF 实现，本仓库的截图 / OCR 浮层已改为 WinForms 重写；`scripts/merge-sigxor.ps1` / `rewrite-sigxor-namespace.ps1` / `verify-sigxor-merge.ps1` 仅作历史参考，直接搬运会带回 WPF XAML，合并逻辑改动时需要手工移植到 WinForms 版本。
