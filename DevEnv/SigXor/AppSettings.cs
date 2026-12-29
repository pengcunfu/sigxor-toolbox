namespace DevEnv.Host.SigXor;

/// <summary>应用设置（持久化到 Documents/FNSoftware/SigXor/settings.json）。</summary>
public sealed class AppSettings
{
    public bool AutoStartEnabled { get; set; } = true;
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public bool TrayHintShown { get; set; }

    public CaptureSettings Capture { get; set; } = new();
    public UiSettings Ui { get; set; } = new();
    public bool SigXorMigrated { get; set; }
}
