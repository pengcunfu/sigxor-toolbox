namespace SigxorToolbox.Core;

/// <summary>用户数据路径：文档\FNSoftware\SigxorToolbox（与熔岩模块共用根目录）。</summary>
public static class AppPaths
{
    public const string VendorName = "FNSoftware";
    public const string AppDirectoryName = "SigxorToolbox";
    private const string LocalDataDirectoryName = "AppData";

    /// <summary>
    /// 改名前的旧数据目录名（位于 文档\FNSoftware\ 下，按新到旧排列）：
    /// 上一版标识 SigxorDevEnv，以及更早的 DevEnv 与 DevBox。
    /// 首次启动只读导入，不修改、不删除旧目录（外部项目仍会读取 DevEnv 旧目录）。
    /// </summary>
    public static readonly string[] LegacyAppDirectoryNames = ["SigxorDevEnv", "DevEnv", "DevBox"];

    /// <summary>旧版写在 %LOCALAPPDATA% 下的运行数据目录名（只读导入）。</summary>
    private static readonly string[] LegacyLocalDirectoryNames = ["DevEnv", "SigXor"];

    public static string UserDataDirectory { get; } = ResolveUserDataDirectory();

    /// <summary>程序运行数据（缓存、组件、日志、WebView2 配置），统一放在文档目录下。</summary>
    public static string LocalDataDirectory { get; } = ResolveLocalDataDirectory();

    public static string DataJsonPath => Path.Combine(UserDataDirectory, "data.json");
    /// <summary>开发环境服务等后台进程的输出日志目录。</summary>
    public static string LogsDirectory => Path.Combine(UserDataDirectory, "logs");

    private static string ResolveUserDataDirectory()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var directory = Path.Combine(documents, VendorName, AppDirectoryName);
        Directory.CreateDirectory(directory);
        ImportLegacyUserData(documents, directory);
        return directory;
    }

    private static string ResolveLocalDataDirectory()
    {
        var directory = Path.Combine(UserDataDirectory, LocalDataDirectoryName);
        Directory.CreateDirectory(directory);
        ImportLegacyLocalData(directory);
        return directory;
    }

    /// <summary>
    /// 从旧标识目录与更早的旧目录只读导入用户数据；运行缓存子目录（AppData）可重建，不复制。
    /// </summary>
    private static void ImportLegacyUserData(string documents, string destination)
    {
        foreach (var legacyName in LegacyAppDirectoryNames)
        {
            LegacyDataImporter.ImportDirectoryReadOnly(
                Path.Combine(documents, VendorName, legacyName),
                destination,
                [LocalDataDirectoryName]);
        }
    }

    /// <summary>
    /// 旧版写在 %LOCALAPPDATA%\DevEnv 与 %LOCALAPPDATA%\SigXor 下的运行数据只读导入文档目录。
    /// 不删除旧目录，失败不影响启动。
    /// </summary>
    private static void ImportLegacyLocalData(string destination)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
            return;

        LegacyDataImporter.ImportDirectoryReadOnly(
            Path.Combine(localAppData, LegacyLocalDirectoryNames[0]),
            destination);
        LegacyDataImporter.ImportDirectoryReadOnly(
            Path.Combine(localAppData, LegacyLocalDirectoryNames[1]),
            Path.Combine(destination, LegacyLocalDirectoryNames[1]));
    }
}
