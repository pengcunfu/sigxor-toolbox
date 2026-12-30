using Microsoft.Win32;

namespace SigxorToolbox.Core;

public static class AutostartHelper
{
    public const string AppName = "SigxorToolbox";

    /// <summary>旧程序名留下的注册表项，启动时清理，避免重复开机启动或残留失效路径。</summary>
    private static readonly string[] LegacyNames = ["SigxorDevEnv", "DevEnv", "燧岚开发盒子"];
    private const string KeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

    public static void Set(bool enable)
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, true);
        if (key is null)
            return;

        if (enable)
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath))
                return;
            key.SetValue(AppName, $"\"{exePath}\"");
        }
        else
        {
            key.DeleteValue(AppName, false);
        }

        foreach (var legacy in LegacyNames)
            key.DeleteValue(legacy, false);
    }

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, false);
        if (key is null)
            return false;

        return key.GetValue(AppName) != null
            || LegacyNames.Any(name => key.GetValue(name) != null);
    }

    /// <summary>
    /// 清理旧程序名（旧标识 SigxorDevEnv、更早的 DevEnv 与旧显示名「燧岚开发盒子」）的 Run 项；
    /// 旧值指向的 exe 路径已随改名失效，不再迁移到新值（BRAND-08）。
    /// </summary>
    public static void MigrateLegacyNames()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, true);
        if (key is null)
            return;

        foreach (var legacy in LegacyNames)
            key.DeleteValue(legacy, false);
    }
}
