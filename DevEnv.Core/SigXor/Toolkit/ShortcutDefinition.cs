using DevEnv.Core.Input;

namespace DevEnv.Core.SigXor.Toolkit;

public static class ShortcutDefinition
{
    public const string CaptureAlt = "alt";
    public const string CaptureCtrl = "ctrl";
    public const string CaptureCtrlShift = "ctrl+shift";
    public const string CaptureWin = "win";

    public const string PreviewSpace = "Space";
    public const string PreviewEscape = "Esc";

    /// <summary>文件预览打开 / 关闭键的可选单键（不含修饰键）。</summary>
    public static IReadOnlyList<string> PreviewKeyNames { get; } =
    [
        "Space", "Enter", "Tab", "Esc", "`", "F1", "F2", "F3", "F4", "F5", "F6",
        "F7", "F8", "F9", "F10", "F11", "F12", "Insert", "Delete", "Home", "End",
        "PageUp", "PageDown", "Left", "Up", "Right", "Down",
    ];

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

    /// <summary>把预览键规范化成 <see cref="HotkeyParser"/> 的键名；非单键回退到默认值。</summary>
    public static string NormalizePreviewShortcut(string? value, string fallback)
    {
        string candidate = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        if (HotkeyParser.TryParseKey(candidate, out int virtualKey) && !HotkeyParser.IsModifierKey(virtualKey))
            return HotkeyParser.GetKeyName(virtualKey);

        if (HotkeyParser.TryParseKey(fallback, out int fallbackKey) && !HotkeyParser.IsModifierKey(fallbackKey))
            return HotkeyParser.GetKeyName(fallbackKey);

        return PreviewSpace;
    }

    /// <summary>预览键的中文显示名。</summary>
    public static string FormatPreviewShortcut(string? value)
    {
        string normalized = NormalizePreviewShortcut(value, PreviewSpace);
        return normalized switch
        {
            "Space" => "空格",
            "Enter" => "回车",
            "Tab" => "Tab",
            "Esc" => "Esc",
            "`" => "反引号",
            _ => normalized,
        };
    }

    public static int ToPreviewVirtualKey(string? value, int fallback) =>
        HotkeyParser.TryParseKey(NormalizePreviewShortcut(value, PreviewSpace), out int virtualKey)
            ? virtualKey
            : fallback;
}
