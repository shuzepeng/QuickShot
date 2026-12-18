using System.Windows.Input;
using QuickShot.Core;
using Xunit;

namespace QuickShot.Tests;

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+A", "Ctrl+Alt+A")]
    [InlineData("ctrl+shift+f5", "Ctrl+Shift+F5")]
    [InlineData("Win+1", "Win+1")]
    [InlineData("Alt+Shift+Space", "Alt+Shift+Space")]
    public void Parse_Roundtrip(string input, string expected)
    {
        Assert.True(Hotkey.TryParse(input, out var hk));
        Assert.Equal(expected, hk!.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Foo+Bar")]
    [InlineData("Ctrl+")]
    public void Parse_Invalid(string input)
    {
        Assert.False(Hotkey.TryParse(input, out _));
    }

    [Fact]
    public void ToNative_ModsAndVk()
    {
        Assert.True(Hotkey.TryParse("Ctrl+Alt+A", out var hk));
        var (mods, vk) = hk!.ToNative();
        Assert.Equal(0x4000u | 0x2u | 0x1u, mods); // NOREPEAT | CONTROL | ALT
        Assert.Equal(0x41u, vk);                   // VK_A
    }

    [Fact]
    public void DefaultSettings_HasQqHotkey()
    {
        var s = new AppSettings();
        Assert.Equal("Ctrl+Alt+A", s.GetHotkey("Capture"));
        Assert.True(Hotkey.TryParse(s.GetHotkey("Capture"), out var hk));
        Assert.Equal(Key.A, hk!.Key);
    }
}
