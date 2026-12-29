using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using DevEnv.Host.Themes;

namespace DevEnv.Host.SigXor.Diagnostics;

/// <summary>
/// 主题探针：验证深色 / 浅色切换真的替换了调色板字典。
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

        var app = Application.Current;
        if (app is null)
        {
            report.AppendLine("FAIL  没有 Application 实例");
            ProbeOutput.Line(report.ToString());
            return 1;
        }

        var dicts = app.Resources.MergedDictionaries;
        report.AppendLine($"字典数量: {dicts.Count}");
        foreach (var d in dicts)
            report.AppendLine($"  - {d.Source?.OriginalString ?? "(inline)"}");

        // 调色板必须在最后一位，否则 ThemeManager 替换不到它
        string? last = dicts.Count > 0 ? dicts[^1].Source?.OriginalString : null;
        Check("调色板位于字典末尾",
            last is not null && last.EndsWith("Palette.Light.xaml", StringComparison.OrdinalIgnoreCase),
            $"最后一个字典 = {last ?? "(null)"}");

        // 切到深色，看 AppBackgroundBrush 是否真的变了
        Brush before = TryGetBrush(app, "AppBackgroundBrush");
        ThemeManager.Apply(true);
        Brush dark = TryGetBrush(app, "AppBackgroundBrush");
        ThemeManager.Apply(false);
        Brush light = TryGetBrush(app, "AppBackgroundBrush");

        string Hex(Brush b) => b is SolidColorBrush s ? s.Color.ToString() : b.GetType().Name;
        Check("深色主题切换生效", Hex(dark) != Hex(light), $"深={Hex(dark)} 浅={Hex(light)}");

        Check("深色主题背景是深色",
            dark is SolidColorBrush ds && ds.Color.R < 0x40,
            $"深色背景 = {Hex(dark)}");

        Check("切回浅色恢复", Hex(light) == Hex(before), $"恢复后={Hex(light)} 原始={Hex(before)}");

        // 探针结束后恢复浅色主题
        ThemeManager.Apply(false);

        string text = report.ToString();
        ProbeOutput.Line(text);
        ProbeOutput.Line($"失败 {failures} 项");

        if (args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]))
        {
            try { File.WriteAllText(args[0], ProbeOutput.Flush()); } catch { }
        }

        return failures == 0 ? 0 : 1;
    }

    private static Brush TryGetBrush(Application app, string key) =>
        app.TryFindResource(key) as Brush
        ?? throw new InvalidOperationException($"资源 {key} 不存在");
}
