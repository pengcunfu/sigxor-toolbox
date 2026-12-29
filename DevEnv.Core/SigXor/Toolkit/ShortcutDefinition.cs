namespace DevEnv.Core.SigXor.Toolkit;

public static class ShortcutDefinition
{
    public const string CaptureAlt = "alt";
    public const string CaptureCtrl = "ctrl";
    public const string CaptureCtrlShift = "ctrl+shift";
    public const string CaptureWin = "win";

    /// <summary>
    /// 把低级键盘钩子可能上报的通用修饰键码（VK_SHIFT / VK_CONTROL / VK_MENU）修正为
    /// 左右专用码。部分输入栈（远程桌面、键盘驱动、输入法）只给通用码，扩展键标志
    /// <c>LLKHF_EXTENDED</c> 可以区分右侧。
    /// </summary>
    public static int NormalizeModifierKey(int virtualKey, bool extended) => virtualKey switch
    {
        0x10 => extended ? 0xA1 : 0xA0,
        0x11 => extended ? 0xA3 : 0xA2,
        0x12 => extended ? 0xA5 : 0xA4,
        _ => virtualKey,
    };

    public static string NormalizeCaptureModifier(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "ctrl" or "control" => CaptureCtrl,
            "ctrl+shift" or "control+shift" => CaptureCtrlShift,
            "win" or "windows" or "meta" => CaptureWin,
            _ => CaptureAlt,
        };

    public static string FormatCaptureModifier(
        string? modifier,
        bool allowBareBacktick = false)
    {
        if (allowBareBacktick) return "`";

        return NormalizeCaptureModifier(modifier) switch
        {
            CaptureCtrl => "Ctrl + `",
            CaptureCtrlShift => "Ctrl + Shift + `",
            CaptureWin => "Win + `",
            _ => "Alt + `",
        };
    }

    public static bool IsCaptureModifier(string? value, string expected) =>
        NormalizeCaptureModifier(value) == NormalizeCaptureModifier(expected);
}
