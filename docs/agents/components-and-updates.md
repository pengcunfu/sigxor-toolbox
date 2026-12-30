# 自更新与安装程序参考

> AGENTS.md 的参考文档，覆盖自研更新器、NSIS 安装程序与发布瘦身。
> 通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 可选组件

SigxorToolbox 当前没有可选组件：OCR（截屏）已随 SigCapture 独立，语音输入已独立为单独项目，文件快速预览已独立为 SigxorPreview。`SigxorToolbox.Core/Components` 与 `components.json` 组件包已删除，发布流程不再产出组件 zip；更新包校验与安全解压工具保留在 `SigxorToolbox.Core/Updates/PackageFiles.cs`。

## 自更新

- **不再使用 Velopack**。发布物是便携 `SigxorToolbox-<ver>-win-x64.zip` 与 NSIS 安装程序 `SigxorToolbox-Setup-<ver>-win-x64.exe`。
- **zip 内只有 `SigxorToolbox.exe` + `NOTICE`**，解压即用：图标、熔岩配置模板、`Resources/tools/7zr.exe` 与 `LICENSE` 都作为 `bundled/...` 嵌入资源编译进 exe，由 `SigxorToolbox.Core/BundledResources` 在首次使用时解压到 `文档\FNSoftware\SigxorToolbox\AppData\BundledResources\{内容指纹}`（同指纹目录直接复用，旧指纹目录隔 1 小时清理）。窗口图标、系统工具 PNG、软件目录与进程定义、config / mirrors 模板、7z 解压都从这里取路径；不要改回往发布目录写 `Resources/`。
- 自研更新器在 `SigxorToolbox.Core/Updates/`，流程是：`latest.json` → 下载 zip + SHA256 → 解压暂存 → 启动 `SigxorToolbox.exe --updater apply --payload <staging> --pid <pid> --to <ver>` → 旧进程退出后备份 exe（旧包若有 `Resources/` 也一并备份），覆盖载荷、启动新版；新版启动成功写 `.update_ok`，30~45 秒看门狗未见标记或进程提前退出则恢复 `.bak` 并重启旧版，升级成功后删除旧 `Resources/` 残留。日志在 `文档\FNSoftware\SigxorToolbox\AppData\updater.log`。
- `UpdateService.CanUpdate` 只在便携目录可写、不是 `SigxorToolbox.dll` 开发构建、也不是旧 Velopack `current\` 布局时为 true；否则关于页提示手动下载。旧 Velopack 用户需要一次性下载便携 zip 迁移。

## Windows 安装程序（NSIS）

- `scripts/installer.nsi` 生成 `SigxorToolbox-Setup-<ver>-win-x64.exe`；CI 发布时与便携 zip、`latest.json` 一起上传，本地打包默认只保留安装程序。
- 固定安装到 `%LOCALAPPDATA%\Programs\SigxorToolbox`（`RequestExecutionLevel user`，无需管理员，内置自更新可直接替换文件）；开始菜单目录为无空格的 `SigxorToolbox`，只创建「燧岚工具箱.lnk」一个启动快捷方式，不创建卸载快捷方式（卸载走 Windows「设置 > 应用」），桌面快捷方式为可选组件且默认不勾选；写入 HKCU 卸载信息。
- 安装 / 卸载前用 taskkill 关闭运行实例（含旧标识 `SigxorDevEnv`、更早的 `DevEnv` 与旧显示名「燧岚开发盒子」的 exe）；安装与卸载清理旧标识 `SigxorDevEnv` / `DevEnv`、旧英文别名「Sigxor Dev Env」与旧显示名遗留的开始菜单目录、快捷方式、桌面快捷方式、旧安装目录 `%LOCALAPPDATA%\Programs\SigxorDevEnv`、旧 Run 值与旧卸载键（`BRAND-08`）；安装入口检测 x64 与 .NET 10 Desktop Runtime（缺失时可打开下载页）；卸载默认保留 `文档\FNSoftware\SigxorToolbox`、旧数据目录 `文档\FNSoftware\SigxorDevEnv` / `DevEnv` / `DevBox` 与 `文档\FNSoftware\SigXor`，用户选择时才删除当前数据目录。
- `scripts/package-release.ps1` 默认只构建安装程序（自动查找 `NSIS_DIR`、`D:\App\Package\NSIS3.11`、Program Files 下的 makensis，也可传 `-NsisDir`）；中间发布 / 暂存目录位于 `%TEMP%` 并自动清理，输出目录只留最终产物。CI 传 `-AllAssets` 时额外生成便携 zip、`latest.json` 与 SHA256；缺 NSIS 时用 Chocolatey 安装。
- `.nsi` 含中文，必须以 UTF-8 BOM 保存。

## 发布瘦身

`SigxorToolbox.csproj` 不再引用 RapidOcrNet / CommunityToolkit.Mvvm，发布目录保持精简（`SigxorToolbox.exe` + `NOTICE`）。不要为了“完整性”把已独立模块的依赖加回基础包。
