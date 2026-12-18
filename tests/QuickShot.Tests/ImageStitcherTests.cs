using QuickShot.Core;
using Xunit;

namespace QuickShot.Tests;

public class ImageStitcherTests
{
    private static byte[] TallImage(int w, int h, int seed)
    {
        var rng = new Random(seed);
        var b = new byte[w * h * 4];
        rng.NextBytes(b);
        for (int i = 3; i < b.Length; i += 4) b[i] = 255;
        return b;
    }

    private static byte[] Frame(byte[] tall, int w, int fh, int off)
    {
        var f = new byte[w * fh * 4];
        Array.Copy(tall, off * w * 4, f, 0, f.Length);
        return f;
    }

    [Theory]
    [InlineData(137)]
    [InlineData(60)]
    [InlineData(300)]
    public void FindOffset_RecoversKnownShift(int shift)
    {
        int w = 200, fh = 500, tall = 1500;
        var img = TallImage(w, tall, 7);
        var prev = Frame(img, w, fh, 0);
        var next = Frame(img, w, fh, shift);
        int dy = ImageStitcher.FindVerticalOffset(prev, next, w, fh, 2, fh - 32, out double err);
        Assert.Equal(shift, dy);
        Assert.True(err < 0.5, $"err={err}");
    }

    [Fact]
    public void IdenticalFrames_Detected()
    {
        int w = 200, fh = 500;
        var img = TallImage(w, fh, 9);
        Assert.True(ImageStitcher.FramesAlmostIdentical(img, (byte[])img.Clone(), w, fh));
    }

    [Fact]
    public void UnrelatedFrames_HighError()
    {
        int w = 200, fh = 500;
        var a = TallImage(w, fh, 1);
        var b = TallImage(w, fh, 2);
        ImageStitcher.FindVerticalOffset(a, b, w, fh, 2, fh - 32, out double err);
        Assert.True(err > ImageStitcher.MatchThreshold, $"err={err}");
    }

    [Fact]
    public void Stitcher_ReconstructsTallImageExactly()
    {
        int w = 120, tall = 1200, fh = 300, step = 210;
        var img = TallImage(w, tall, 42);
        var s = new ScrollStitcher(Frame(img, w, fh, 0), w, fh);
        for (int off = step; off + fh <= tall; off += step)
            s.AppendFrame(Frame(img, w, fh, off));
        s.AppendFrame(Frame(img, w, fh, tall - fh));
        Assert.Equal(tall, s.Height);
        Assert.Equal(0, s.MismatchFrames);
        for (int i = 0; i < w * tall * 4; i++)
            Assert.True(s.Canvas[i] == img[i], $"pixel byte {i} differs");
    }

    [Fact]
    public void Stitcher_NoMovement_CountsStill()
    {
        int w = 120, fh = 300;
        var img = TallImage(w, fh, 5);
        var s = new ScrollStitcher(img, w, fh);
        Assert.Equal(0, s.AppendFrame((byte[])img.Clone()));
        Assert.Equal(1, s.StillFrames);
        Assert.Equal(fh, s.Height);
    }
}
