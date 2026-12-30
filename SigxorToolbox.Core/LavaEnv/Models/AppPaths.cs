using System;
using System.IO;

namespace SigxorToolbox.Core.LavaEnv.Models
{
  public static class LavaPaths
  {
    /// <summary>软件提供商目录名（位于用户「文档」下）。</summary>
    public const string VendorFolderName = "FNSoftware";

    /// <summary>本程序数据目录名。</summary>
    public const string AppFolderName = "SigxorToolbox";

    /// <summary>
    /// 用户数据根目录：文档\FNSoftware\SigxorToolbox
    /// （例如 C:\Users\&lt;user&gt;\Documents\FNSoftware\SigxorToolbox）
    /// 复用 <see cref="SigxorToolbox.Core.AppPaths.UserDataDirectory"/>，确保首次访问时先完成旧数据只读导入。
    /// </summary>
    public static string Root { get; } = SigxorToolbox.Core.AppPaths.UserDataDirectory;

    public static string ConfigFile => Path.Combine(Root, "config.json");
    /// <summary>可外部编辑的镜像源清单；不存在时从内置模板复制。</summary>
    public static string MirrorsConfigFile => Path.Combine(Root, "mirrors_config.json");
    public static string DownloadHistoryFile => Path.Combine(Root, "download_history.json");
    public static string ProcessesStateFile => Path.Combine(Root, "processes_state.json");
    public static string CacheDir => Path.Combine(Root, "cache");
    public static string AppsDir => Path.Combine(Root, "apps");

    public static void EnsureDirectories()
    {
      Directory.CreateDirectory(Root);
      Directory.CreateDirectory(CacheDir);
      Directory.CreateDirectory(AppsDir);
    }
  }
}
