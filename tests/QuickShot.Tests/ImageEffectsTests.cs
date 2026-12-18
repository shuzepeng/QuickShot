using QuickShot.Core;
using Xunit;

namespace QuickShot.Tests;

public class ImageEffectsTests
{
    private static byte[] Gradient(int w, int h)
    {
        var b = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                b[i] = (byte)(x * 255 / w);
                b[i + 1] = (byte)(y * 255 / h);
                b[i + 2] = (byte)((x + y) * 255 / (w + h));
                b[i + 3] = 255;
            }
        return b;
    }

    [Fact]
    public void Pixelate_BlocksUniform()
    {
        int w = 64, h = 64, block = 8;
        var b = Gradient(w, h);
        ImageEffects.Pixelate(b, w, h, block);
        for (int by = 0; by < h; by += block)
            for (int bx = 0; bx < w; bx += block)
            {
                int i0 = (by * w + bx) * 4;
                for (int y = by; y < by + block; y++)
                    for (int x = bx; x < bx + block; x++)
                    {
                        int i = (y * w + x) * 4;
                        Assert.Equal(b[i0], b[i]);
                        Assert.Equal(b[i0 + 1], b[i + 1]);
                        Assert.Equal(b[i0 + 2], b[i + 2]);
                    }
            }
    }

    [Fact]
    public void Blur_ReducesVariance()
    {
        int w = 64, h = 64;
        var rng = new Random(3);
        var b = new byte[w * h * 4];
        rng.NextBytes(b);
        var before = (byte[])b.Clone();
        ImageEffects.BoxBlur(b, w, h, 4);
        double Var(byte[] a)
        {
            double mean = 0; int n = 0;
            for (int i = 0; i < a.Length; i += 4) { mean += a[i]; n++; }
            mean /= n;
            double v = 0;
            for (int i = 0; i < a.Length; i += 4) { var d = a[i] - mean; v += d * d; }
            return v / n;
        }
        Assert.True(Var(b) < Var(before) * 0.5);
    }
}
