namespace QuickShot.Core;

/// <summary>BGRA 字节级图像效果（马赛克 / 快速盒式模糊），供标注与自测使用。</summary>
public static class ImageEffects
{
    public static void Pixelate(byte[] bgra, int w, int h, int block)
    {
        if (block < 2) return;
        int stride = w * 4;
        for (int by = 0; by < h; by += block)
        {
            int bh = Math.Min(block, h - by);
            for (int bx = 0; bx < w; bx += block)
            {
                int bw = Math.Min(block, w - bx);
                long b = 0, g = 0, r = 0; int n = 0;
                for (int y = by; y < by + bh; y++)
                    for (int x = bx; x < bx + bw; x++)
                    {
                        int i = y * stride + x * 4;
                        b += bgra[i]; g += bgra[i + 1]; r += bgra[i + 2]; n++;
                    }
                byte bb = (byte)(b / n), gg = (byte)(g / n), rr = (byte)(r / n);
                for (int y = by; y < by + bh; y++)
                    for (int x = bx; x < bx + bw; x++)
                    {
                        int i = y * stride + x * 4;
                        bgra[i] = bb; bgra[i + 1] = gg; bgra[i + 2] = rr;
                    }
            }
        }
    }

    /// <summary>可分离盒式模糊（两次 = 近似高斯），r 为半径。</summary>
    public static void BoxBlur(byte[] bgra, int w, int h, int r)
    {
        if (r < 1) return;
        int stride = w * 4;
        var tmp = new byte[bgra.Length];
        // horizontal
        for (int y = 0; y < h; y++)
        {
            int row = y * stride;
            for (int c = 0; c < 3; c++)
            {
                long sum = 0; int cnt = 0;
                for (int x = -r; x <= r; x++)
                {
                    int xx = Math.Clamp(x, 0, w - 1);
                    sum += bgra[row + xx * 4 + c]; cnt++;
                }
                for (int x = 0; x < w; x++)
                {
                    tmp[row + x * 4 + c] = (byte)(sum / cnt);
                    int add = Math.Clamp(x + r + 1, 0, w - 1);
                    int rem = Math.Clamp(x - r, 0, w - 1);
                    sum += bgra[row + add * 4 + c] - bgra[row + rem * 4 + c];
                }
            }
            for (int x = 0; x < w; x++) tmp[row + x * 4 + 3] = bgra[row + x * 4 + 3];
        }
        // vertical
        for (int x = 0; x < w; x++)
        {
            for (int c = 0; c < 3; c++)
            {
                long sum = 0; int cnt = 0;
                for (int y = -r; y <= r; y++)
                {
                    int yy = Math.Clamp(y, 0, h - 1);
                    sum += tmp[yy * stride + x * 4 + c]; cnt++;
                }
                for (int y = 0; y < h; y++)
                {
                    bgra[y * stride + x * 4 + c] = (byte)(sum / cnt);
                    int add = Math.Clamp(y + r + 1, 0, h - 1);
                    int rem = Math.Clamp(y - r, 0, h - 1);
                    sum += tmp[add * stride + x * 4 + c] - tmp[rem * stride + x * 4 + c];
                }
            }
        }
    }
}
