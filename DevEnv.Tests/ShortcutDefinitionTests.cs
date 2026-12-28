using DevEnv.Core.SigXor.Toolkit;

namespace DevEnv.Tests;

/// <summary>低级键盘钩子的虚拟键码归一化。</summary>
public sealed class ShortcutDefinitionTests
{
    [Theory]
    [InlineData(0x12, false, 0xA4)]
    [InlineData(0x12, true, 0xA5)]
    [InlineData(0x11, true, 0xA3)]
    [InlineData(0x11, false, 0xA2)]
    [InlineData(0x10, true, 0xA1)]
    [InlineData(0x10, false, 0xA0)]
    [InlineData(0xA4, true, 0xA4)]
    [InlineData(0xA5, false, 0xA5)]
    [InlineData(0x41, true, 0x41)]
    public void NormalizeModifierKeyMapsGenericModifiersToSide(
        int virtualKey, bool extended, int expected)
    {
        Assert.Equal(expected, ShortcutDefinition.NormalizeModifierKey(virtualKey, extended));
    }
}
