using SigxorToolbox.Core.Services;

namespace SigxorToolbox.Host.Themes;

/// <summary>
/// 主题状态：界面的浅色 / 深色实际由 Vue 单页（tokens.css / theme.css）渲染，
/// 宿主只保留 <c>data.json</c> 的 <c>DarkMode</c> 配置并向 SPA 推送 theme.changed 事件。
/// 原生窗口（Hosts 编辑器）使用固定功能性配色，不再订阅主题。
/// </summary>
public static class ThemeManager
{
    /// <summary>主题状态更新时触发，供 bridge 推送给 SPA。</summary>
    public static event Action<bool>? ThemeChanged;

    public static bool IsDark { get; private set; }

    /// <summary>启动时按配置应用一次。</summary>
    public static void ApplyFromSettings() => Apply(CoreServices.Settings.GetConfig().DarkMode);

    public static void Apply(bool dark)
    {
        IsDark = dark;
        ThemeChanged?.Invoke(dark);
    }
}
