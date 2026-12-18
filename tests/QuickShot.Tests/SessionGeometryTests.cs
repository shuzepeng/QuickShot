using System.Windows;
using QuickShot.Editor;
using Xunit;

namespace QuickShot.Tests;

public class SessionGeometryTests
{
    [Fact]
    public void NormalizeRect_ReversedDrag()
    {
        var r = CaptureSession.NormalizeRect(new Point(300, 200), new Point(100, 50), false);
        Assert.Equal(new Int32Rect(100, 50, 200, 150), r);
    }

    [Fact]
    public void NormalizeRect_ShiftSquare()
    {
        var r = CaptureSession.NormalizeRect(new Point(0, 0), new Point(100, 40), true);
        Assert.Equal(r.Width, r.Height);
        Assert.Equal(100, r.Width);
    }

    [Fact]
    public void HandlePoints_Eight()
    {
        var pts = CaptureSession.HandlePoints(new Int32Rect(10, 20, 100, 50));
        Assert.Equal(8, pts.Length);
        Assert.Equal(new Point(10, 20), pts[0]);
        Assert.Equal(new Point(110, 70), pts[4]);
    }
}
