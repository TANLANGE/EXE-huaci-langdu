using HuaciLangdu.Capture;
using static HuaciLangdu.Capture.NativeMethods;

namespace HuaciLangdu.Tests;

public class HotkeyParseTests
{
    [Theory]
    [InlineData("Ctrl+Shift+Space", ModControl | ModShift, (uint)' ')]
    [InlineData("Ctrl+Alt+F5", ModControl | ModAlt, 0x74u)]
    [InlineData("Shift+A", ModShift, (uint)'A')]
    [InlineData("Alt+Tab", ModAlt, 0x09u)]
    [InlineData("Ctrl+Enter", ModControl, 0x0Du)]
    public void 能解析合法热键(string text, uint expectedMods, uint expectedVk)
    {
        Assert.True(HotkeyManager.TryParse(text, out var mods, out var vk));
        Assert.Equal(expectedMods, mods);
        Assert.Equal(expectedVk, vk);
    }

    [Theory]
    [InlineData("A")]          // 没有修饰键，太容易误触
    [InlineData("Ctrl+")]      // 缺主键
    [InlineData("Ctrl+Banana")] // 无效键名
    [InlineData("")]
    public void 无修饰键或无效输入_解析失败(string text)
    {
        Assert.False(HotkeyManager.TryParse(text, out _, out _));
    }

    [Fact]
    public void 空格键解析为VkSpace()
    {
        // ' ' 与 VkSpace(0x20) 相同
        Assert.True(HotkeyManager.TryParse("Ctrl+Space", out _, out var vk));
        Assert.Equal(VkSpace, vk);
    }

    [Fact]
    public void 设置窗数字键D1_解析为数字1()
    {
        Assert.True(HotkeyManager.TryParse("Ctrl+D1", out var mods, out var vk));
        Assert.Equal(ModControl, mods);
        Assert.Equal((uint)'1', vk);
    }
}
