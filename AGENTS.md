# AGENTS.md

给在本仓库工作的 AI 编码助手（Claude Code / Cursor / Codex 等）的说明，人类贡献者同样适用。
写代码前先读本页，完整细节在 `docs/agents/`；与 `Makefile`、`scripts/verify-version.ps1` 冲突时以脚本实际校验为准。

## 项目

**SigxorToolbox**（显示名「燧岚工具箱」）：.NET 10 + WPF 薄宿主 + Vue 3 单页界面，主窗口由一个 WebView2 承载 SPA。解决方案是 `SigxorToolbox.sln`。

- `SigxorToolbox/`：WPF 薄宿主（热键、Hosts 编辑器、自更新），宿主壳一律 WPF，不启用 WinForms。程序集 / 进程 / 产物名是 `SigxorToolbox`
- `SigxorToolbox.Core/`：服务层，持久化与各模块业务编排，界面进程内直调，无 HTTP
- `SigxorToolbox.Tests/`：xunit 单元测试，只引用 `SigxorToolbox.Core`
- `webui/`：Vue 3 + Vite + TypeScript + Pinia + Element Plus 单页，构建产物嵌入 exe
- `website/`：官网与文档站（Vue 3 + Vite + markdown-it）→ Cloudflare Pages `devenv-docs`
- `docs/`：子项目说明与 `docs/agents/` 参考文档，纯 Markdown，不是文档站
- `scripts/`：发布与版本校验脚本

新功能放在 `SigxorToolbox.Core/<模块>/{Models,Services}` + `webui/src/tools/<模块>`，命名空间与目录一致；不恢复独立工程 / `Program.cs` / `sln`，宿主入口统一是 `SigxorToolbox/Program.cs`。

## 参考文档

| 文档 | 内容 |
|------|------|
| `docs/agents/webui-shell.md` | 主窗口壳、菜单、工具目录、SPA 路由、bridge |
| `docs/agents/main-window.md` | 主窗口显示 / 开始菜单、性能诊断、WPF 约定 |
| `docs/agents/system-monitor.md` | 首页系统监控、原生采样、GPU / PDH 与设置持久化 |
| `docs/agents/system-tools.md` | 工具路由、右键菜单、断网修复 |
| `docs/agents/components-and-updates.md` | 自更新、NSIS 安装程序、发布瘦身 |
| `docs/agents/build-and-release.md` | 命令详解、版本号、测试、发布、发版后同步官网 |

## 常用命令

```bash
make run         # Debug 增量编译并启动，界面走 Vite 开发服务器（npm run dev，热更新，不每次构建 webui）
make build       # Release 全量构建整个解决方案
make webui       # 只构建 Vue 单页
make test        # 单元测试（Release）
make verify      # 校验 VERSION / csproj / CHANGELOG 一致
make package     # 便携 zip + 安装程序 + 组件 zip + latest.json
make bump-version # 只递增版本号并同步 VERSION / csproj / CHANGELOG
make deploy-web  # 构建并部署官网（本机执行，不走 CI）
```

`make build` / `make run` 会先停掉同一配置输出目录下运行中的 `SigxorToolbox.exe`（更新器助手进程除外）：`make run` 只停 `bin\Debug` 的实例，`make build` 只停 `bin\Release` 的实例，两者互不影响、可同时运行。`SIGXORTOOLBOX_START_PAGE=lava make run` 可直接打开工作区或工具路由。发布固定用 `--no-self-contained`，其余命令与发布流程见[参考文档](docs/agents/build-and-release.md)。

## 硬性约定

1. **提交信息用中文**：`类型: 标题` 加详细正文，类型用 `功能:` `修复:` `重构:` `性能:` `文档:` `样式:` `测试:` `杂项:`；**绝不添加 AI 署名**（`Co-Authored-By:`、`Generated with ...`、`Signed-off-by:`），工具默认会加，必须手动去掉。
2. **`Makefile` 保持纯 ASCII**：`LC_ALL=C grep -c '[^ -~\t]' Makefile` 必须为 `0`，中文写进脚本或文档。
3. **版本号三处同改**：`VERSION`、`SigxorToolbox/SigxorToolbox.csproj`（`Version` / `AssemblyVersion` / `FileVersion` / `InformationalVersion`）、`CHANGELOG.md`；改完跑 `make verify`。
4. **构建产物留在各项目目录**（`bin/`、`obj/`），不重定向也不入库；`SigxorToolbox.Core/LavaEnv/Resources/tools/7zr.exe` 是故意入库的例外。不保留 `global.json`，根 `Directory.Build.props` 只放跨项目构建开关。
5. **品牌**：显示名「燧岚工具箱」，程序集 / 进程 / 产物为 `SigxorToolbox`（代码里用 `HostIdentity`，不写字面量）；命名空间 `SigxorToolbox.Host` / `SigxorToolbox.Core`；安装目录 `%LOCALAPPDATA%\Programs\SigxorToolbox`；开始菜单目录统一为无空格的 `SigxorToolbox`，目录内只创建「燧岚工具箱.lnk」一个启动快捷方式，不创建卸载快捷方式与英文搜索别名，桌面快捷方式可选且默认不勾选；安装与卸载清理旧标识 `SigxorDevEnv`、更早的 `DevEnv` 与旧显示名「燧岚开发盒子」遗留的开始菜单目录、快捷方式、安装目录、自启值与卸载项（`BRAND-05`、`BRAND-08`）。调试环境变量前缀 `SIGXORTOOLBOX_`（如 `SIGXORTOOLBOX_START_PAGE`、`SIGXORTOOLBOX_WEBUI_URL`、`SIGXORTOOLBOX_DEV`）。
6. **数据目录**：用户数据在 `文档\FNSoftware\SigxorToolbox\`，缓存与日志在 `AppData\`；不要写 `%LOCALAPPDATA%\SigxorToolbox`。首次启动只读导入改名前的 `文档\FNSoftware\SigxorDevEnv\`，以及更早的 `文档\FNSoftware\DevEnv\` 与 `文档\FNSoftware\DevBox\`（只复制缺失文件，不改动、不删除旧目录；外部项目仍会读取 `DevEnv` 旧目录）。`文档\FNSoftware\SigXor` 是旧截屏模块的遗留目录，保留原样供 SigCapture 首次启动导入。
7. **全局热键跟随宿主生命周期**：主窗句柄就绪后注册，关闭时释放，句柄重建时 `Rebind`。
8. **界面结构**：工具、设置、关于全部走 SPA 路由，不恢复任何独立启动器 / 工具窗 / 设置窗 / 关于窗；宿主壳一律 WPF，不得使用 WinForms（设计规范 `UI-14`），原生窗口只有主窗口 `WebShellWindow` 与 Hosts 编辑器 `HostsEditWindow`；AI 助手已独立为 SigxorAssistant，熔岩剪贴板已独立为 SigxorClipboard，熔岩翻译与语音输入已独立为单独项目，文件快速预览已独立为 SigxorPreview，编码工具箱已独立为 SigEncrypt，截屏（截图 OCR 取色）已独立为 SigCapture。
9. **WPF 细则**：`SigxorToolbox.csproj` 只开 `UseWPF`，不设 `UseWindowsForms`；WebView2 用 WPF 控件（`Microsoft.Web.WebView2.Wpf.WebView2`）；跨线程回 UI 统一用 `UiDispatcher`（`Post` / `Send` / `CheckAccess`，底层为 WPF Dispatcher）；原生窗口按 DIP 定位（`CursorScreen` 走 Win32 屏幕几何），主窗口 `Icon="/Resources/icon.ico"`；颜色：Vue 用 `tokens.css` / `theme.css` 变量，原生窗口的功能性配色集中定义在 `App.xaml` 资源画刷；启动失败与异常写 `AppData\crash.log`。
10. **服务层逻辑改动配测试**：`SigxorToolbox.Tests` 只引用 Core，测纯函数 / 序列化 / 文件路径；格式化断言锁 `InvariantCulture`；一个被测类型一个文件。
11. **文档同步**：模块改动更新 `website/guide/` 与 `CHANGELOG.md`；文档站不用 VitePress；程序发版后按 `website/guide/releases.md` 同步官网并 `make deploy-web`。
