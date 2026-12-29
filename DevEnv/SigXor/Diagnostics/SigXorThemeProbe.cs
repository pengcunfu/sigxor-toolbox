using System;
using System.IO;
using DevEnv.Host.Themes;

namespace DevEnv.Host.SigXor.Diagnostics;

/// <summary>
/// 主题探针：验证宿主主题状态切换（浅色 / 深色）与 ThemeChanged 事件。
/// 原生窗口配色固定，界面主题由 Vue SPA 渲染；这里只验证宿主状态与事件链路。
/// 用法：DevEnv.exe --sigxor-theme-smoke [报告路径]
/// </summary>
public static class SigXorThemeProbe
{
    public const string Argument = "--sigxor-theme-smoke";

    public static int Run(string[] args)
    {
        var report = new System.Text.StringBuilder();
        int failures = 0;

        void Check(string name, bool ok, string detail)
        {
            if (!ok) failures++;
            report.AppendLine($"{(ok ? "OK    " : "FAIL  ")}{name}: {detail}");
        }

        bool original = ThemeManager.IsDark;
        bool? lastEvent = null;
        Action<bool> handler = dark => lastEvent = dark;
        ThemeManager.ThemeChanged += handler;
        try
        {
            ThemeManager.Apply(true);
            Check("深色主题状态生效", ThemeManager.IsDark, $"IsDark={ThemeManager.IsDark}");
            Check("深色主题事件下发", lastEvent == true, $"事件值={lastEvent}");

            ThemeManager.Apply(false);
            Check("浅色主题状态生效", !ThemeManager.IsDark, $"IsDark={ThemeManager.IsDark}");
            Check("浅色主题事件下发", lastEvent == false, $"事件值={lastEvent}");
        }
        finally
        {
            ThemeManager.ThemeChanged -= handler;
            ThemeManager.Apply(original);
        }

        string text = report.ToString();
        ProbeOutput.Line(text);
        ProbeOutput.Line($"失败 {failures} 项");

        if (args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]))
        {
            try { File.WriteAllText(args[0], ProbeOutput.Flush()); } catch { }
        }

        return failures == 0 ? 0 : 1;
    }
}
