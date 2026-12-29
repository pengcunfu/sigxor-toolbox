namespace DevEnv.Host.SigXor;

public sealed class CaptureSettings
{
    public bool Enabled { get; set; } = true;
    public string Modifier { get; set; } = "alt";
    public bool AllowBareBacktick { get; set; }
}

public sealed class UiSettings
{
    public bool ShowNotifications { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
    public bool SilentStart { get; set; } = true;
}
