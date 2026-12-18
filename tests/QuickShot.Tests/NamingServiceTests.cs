using System.IO;
using QuickShot.Core;
using Xunit;

namespace QuickShot.Tests;

public class NamingServiceTests
{
    [Fact]
    public void Render_AllTokens()
    {
        var t = new DateTime(2026, 12, 18, 9, 5, 3);
        var name = NamingService.Render("{date}_{time}_{datetime}_{yyyy}{MM}{dd}_{HH}{mm}{ss}_{seq}_{w}x{h}", t, 7, 800, 600);
        Assert.Equal("20261218_090503_20261218_090503_20261218_090503_007_800x600", name);
    }

    [Fact]
    public void Render_DefaultTemplate()
    {
        var name = NamingService.Render("QuickShot_{date}_{time}_{seq}", new DateTime(2026, 1, 2, 3, 4, 5), 1, 10, 10);
        Assert.Equal("QuickShot_20260102_030405_001", name);
    }

    [Fact]
    public void Sanitize_InvalidChars()
    {
        var name = NamingService.Sanitize("a/b\\c:d*e?f\"g<h>i|j");
        Assert.DoesNotContain("/", name);
        Assert.DoesNotContain(":", name);
        Assert.DoesNotContain("*", name);
    }

    [Fact]
    public void NextFileName_SkipsExisting()
    {
        var dir = Path.Combine(Path.GetTempPath(), "qs_naming_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var first = NamingService.NextFileName(dir, "shot_{date}_{seq}", "png", 100, 100);
            File.WriteAllText(Path.Combine(dir, first), "x");
            var second = NamingService.NextFileName(dir, "shot_{date}_{seq}", "png", 100, 100);
            Assert.NotEqual(first, second);
            Assert.EndsWith("_002.png", second);
        }
        finally { Directory.Delete(dir, true); }
    }
}
