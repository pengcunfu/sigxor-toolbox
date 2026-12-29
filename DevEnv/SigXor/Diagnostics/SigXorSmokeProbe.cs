using System;
using System.IO;

namespace DevEnv.Host.SigXor.Diagnostics;

/// <summary>
/// 窗口 / 视图冒烟探针：逐一实例化 SigXor 模块剩余的窗口与视图，捕获加载期异常。
/// 用法：DevEnv.exe --sigxor-smoke [报告路径]
/// </summary>
public static class SigXorSmokeProbe
{
    public const string Argument = "--sigxor-smoke";

    public static int Run(string[] args)
    {
        var report = new System.Text.StringBuilder();
        int failures = 0;

        void Probe(string name, Action action)
        {
            try
            {
                action();
                report.AppendLine($"OK    {name}");
            }
            catch (Exception ex)
            {
                failures++;
                report.AppendLine($"FAIL  {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        var screens = new Services.WpfScreenService();

        Probe("UpdateWindow", () => new UpdateWindow(new ViewModels.UpdateViewModel(new Services.UpdateService())));

        // ---- 工具窗口 ----
        Probe("Toolkit.Capture.RegionSelectorWindow", () =>
            new Toolkit.Capture.RegionSelectorWindow(null!, default, 1.0));
        Probe("Toolkit.Capture.ScreenshotPreviewWindow", () => new Toolkit.Capture.ScreenshotPreviewWindow());
        Probe("Toolkit.Capture.ScreenshotToolbarWindow", () => new Toolkit.Capture.ScreenshotToolbarWindow(screens));
        Probe("Toolkit.Ocr.OcrResultWindow", () => new Toolkit.Ocr.OcrResultWindow(screens));

        string text = report.ToString();
        ProbeOutput.Line(text);
        ProbeOutput.Line($"失败 {failures} 项 / 共 {failures + CountOk(text)} 项");

        if (args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]))
        {
            try { File.WriteAllText(args[0], ProbeOutput.Flush()); } catch { }
        }

        return failures == 0 ? 0 : 1;
    }

    private static int CountOk(string text) =>
        text.Split('\n').Count(l => l.StartsWith("OK ", StringComparison.Ordinal));
}
