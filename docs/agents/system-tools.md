# 工具路由与系统维护参考

> AGENTS.md 的参考文档，覆盖 13 个工具的路由约定，以及右键菜单、断网修复两个系统工具的实现约束。
> 通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 工具路由

- 13 个工具全部是 SPA 路由（`#/tools/<id>`），按路由懒加载；设置、关于同样是路由。顶部菜单把工具拆成「实用工具」（13，含文件与图像、监控、系统维护分类）/「系统工具」（Windows 管理程序）两个 Windows 风格一级下拉菜单，分类作为二级子菜单。「监控」分类（网络 / 进程 / 服务监控、端口管理、网络测速）与系统小工具都并入「实用工具」的「系统维护」分类下；不再有页面级工具目录。
- **不要再恢复 `ToolWindowHost`、独立工具窗或本地原生内容区**。工具页与 bridge 的映射见 `webui/src/tools/` 与 `WebShellBridge.MigratedToolRoutes`。
- 新增工具：在 `ToolCatalog`（菜单目录）、`WebShellBridge.MigratedToolRoutes`（id → 路由）与 `webui/src/router` 增加条目，并新建 Vue 页面；`--webui-full-check` 会自动检查所有已迁移工具页。
- `HostCallbacks.OnShowDevelopmentWindow` / `OnShowMonitorWindow` 仅作兼容：分别打开 `#/devenv` 与 `#/tools/network`。

## 右键菜单管理

右键菜单管理分「已有菜单」「自定义项」两页。

- 已有菜单读取 HKCR 的 `*` / `Directory` / `Directory\Background` / `DesktopBackground` / `AllFilesystemObjects` 下 `shell` 与 `shellex\ContextMenuHandlers`。
- 命令项通过 HKCU 影子键写 `LegacyDisable` 禁用；COM 扩展通过 `HKCU\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` 写 CLSID 禁用，均不需要管理员。
- 删除前用 `reg export` 备份到 `文档\FNSoftware\SigxorToolbox\ContextMenu\backups\`；HKLM 项走提权子进程。
- 自定义项作用域是文件 / 文件夹 / 文件夹空白处 / 桌面，分别对应 `*` / `Directory` / `Directory\Background` / `DesktopBackground`；不要把桌面写成 `Directory\Background`。

## 断网修复（`net-repair`）

- 入口在工具目录的「系统维护」页签。
- 诊断（网卡 / 网关 / 外网 / DNS / 代理 / Hosts / 劫持）只读；修复按需提权：普通权限下由 `SigxorToolbox.exe --network-repair-apply <请求文件>` 子进程执行 `netsh` / `powershell` / `sc.exe` 并回写 JSON 结果，主程序不整体提权。
- Hosts 清理先备份到 `文档\FNSoftware\SigxorToolbox\NetworkRepair\hosts\`，历史在 `history.json`。
- Winsock / TCP-IP 重置需要在结果里标记「重启后生效」。
- 自检由 `--webui-full-check` 覆盖（适配器、历史与自动诊断）。

