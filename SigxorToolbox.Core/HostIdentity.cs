namespace SigxorToolbox.Core;

/// <summary>
/// 宿主程序集与可执行文件标识，均为 SigxorToolbox；只用于定位当前进程的输出文件。
/// 产品显示名（燧岚工具箱）由程序集 Product 决定，不要在这里取。
/// 用户数据目录由 <see cref="AppPaths.AppDirectoryName"/>（SigxorToolbox）决定。
/// </summary>
public static class HostIdentity
{
    /// <summary>程序集名 / 进程名 / 可执行文件名（不含扩展名）。</summary>
    public const string Name = "SigxorToolbox";

    public const string ExecutableFileName = Name + ".exe";

    public const string AssemblyFileName = Name + ".dll";
}
