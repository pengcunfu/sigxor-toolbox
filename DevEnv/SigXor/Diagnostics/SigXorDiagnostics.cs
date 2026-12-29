using System;
using System.IO;

namespace DevEnv.Host.SigXor.Diagnostics;

/// <summary>
/// SigXor 模块自检入口：一次跑完窗口加载与主题切换两组探针。
///
/// 用法：
///   DevEnv.exe --sigxor-smoke [报告路径]        窗口 / 视图能否加载
///   DevEnv.exe --sigxor-theme-smoke [报告路径]  深浅主题切换是否生效
///   DevEnv.exe --sigxor-check [报告路径]        以上全部
/// </summary>
public static class SigXorDiagnostics
{
    public const string Argument = "--sigxor-check";

    public static int Run(string[] args)
    {
        ProbeOutput.Section("=== 1/2 窗口与视图加载 ===");
        int failures = SigXorSmokeProbe.Run([]);

        ProbeOutput.Section("=== 2/2 主题切换 ===");
        failures += SigXorThemeProbe.Run([]);

        ProbeOutput.Blank();
        ProbeOutput.Line(failures == 0 ? "全部通过" : $"共 {failures} 项失败");

        string text = ProbeOutput.Flush();
        try
        {
            File.WriteAllText(
                args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]) ? args[0] : "sigxor-check.txt",
                text);
        }
        catch
        {
            // 报告写不出去不影响退出码
        }

        return failures == 0 ? 0 : 1;
    }
}
