namespace QuickShot.Core;

/// <summary>
/// 滚动长截图拼接核心：在重叠带内搜索垂直位移（SAD 匹配）。
/// prev/next 为同宽同高的 BGRA 帧；内容向上滚动 dy 像素时 prev[y+dy] == next[y]。
/// </summary>
public static class ImageStitcher
{
    public const double MatchThreshold = 10.0;   // 平均每通道差，超过视为不可信匹配
    public const double StillThreshold = 1.0;    // 视为画面未变化

    public static int FindVerticalOffset(byte[] prev, byte[] next, int w, int h,
        int minDy, int maxDy, out double bestError)
    {
        int stride = w * 4;
        bestError = double.MaxValue;
        int bestDy = 0;
        maxDy = Math.Min(maxDy, h - 32);         // 至少保留 32 行重叠
        int xStep = Math.Max(4, (w / 96) * 4);    // 横向采样 ~96 列
        int yStep = 2;
        for (int dy = minDy; dy <= maxDy; dy++)
        {
            int overlap = h - dy;
            long sum = 0; int n = 0;
            for (int y = 0; y < overlap; y += yStep)
            {
                int pRow = (y + dy) * stride, nRow = y * stride;
                for (int x = 0; x < stride; x += xStep)
                {
                    int d = prev[pRow + x] - next[nRow + x];
                    sum += d < 0 ? -d : d;
                    d = prev[pRow + x + 1] - next[nRow + x + 1];
                    sum += d < 0 ? -d : d;
                    d = prev[pRow + x + 2] - next[nRow + x + 2];
                    sum += d < 0 ? -d : d;
                    n += 3;
                }
            }
            double err = n == 0 ? double.MaxValue : (double)sum / n;
            if (err < bestError) { bestError = err; bestDy = dy; if (err < 0.5) break; }
        }
        return bestDy;
    }

    public static bool FramesAlmostIdentical(byte[] a, byte[] b, int w, int h)
    {
        int stride = w * 4;
        long sum = 0; int n = 0;
        for (int y = 0; y < h; y += 3)
        {
            int row = y * stride;
            for (int x = 0; x < stride; x += 16)
            {
                for (int c = 0; c < 3; c++)
                {
                    int d = a[row + x + c] - b[row + x + c];
                    sum += d < 0 ? -d : d; n++;
                }
            }
        }
        return n > 0 && (double)sum / n < StillThreshold;
    }
}

/// <summary>增量拼接器：逐帧追加新内容，维护累计画布。</summary>
public sealed class ScrollStitcher
{
    private readonly int _w, _h, _stride;
    private byte[] _prevFrame;
    private byte[] _canvas;
    private int _canvasHeight;
    public int Width => _w;
    public int Height => _canvasHeight;
    public int FrameCount { get; private set; }
    public int StillFrames { get; private set; }
    public int MismatchFrames { get; private set; }
    public byte[] Canvas => _canvas;

    public ScrollStitcher(byte[] firstFrame, int w, int h)
    {
        _w = w; _h = h; _stride = w * 4;
        _prevFrame = firstFrame;
        _canvas = new byte[_stride * h];
        Array.Copy(firstFrame, _canvas, _stride * h);
        _canvasHeight = h;
        FrameCount = 1;
    }

    /// <summary>返回本帧新增的行数；0 表示未前进。</summary>
    public int AppendFrame(byte[] frame, int maxHeight = 30000)
    {
        FrameCount++;
        if (ImageStitcher.FramesAlmostIdentical(_prevFrame, frame, _w, _h))
        {
            StillFrames++;
            _prevFrame = frame;
            return 0;
        }
        StillFrames = 0;
        int dy = ImageStitcher.FindVerticalOffset(_prevFrame, frame, _w, _h, 2, _h - 32, out double err);
        if (dy <= 0 || err > ImageStitcher.MatchThreshold)
        {
            MismatchFrames++;
            _prevFrame = frame;
            return 0;
        }
        // 内容上滚 dy 像素 → 新帧底部 dy 行是新增内容
        int newRows = Math.Min(dy, maxHeight - _canvasHeight);
        if (newRows <= 0) { _prevFrame = frame; return 0; }
        if (_canvas.Length < (_canvasHeight + newRows) * _stride)
        {
            var grown = new byte[(_canvasHeight + newRows) * _stride * 2];
            Array.Copy(_canvas, grown, _canvasHeight * _stride);
            _canvas = grown;
        }
        Array.Copy(frame, (_h - dy) * _stride, _canvas, _canvasHeight * _stride, newRows * _stride);
        _canvasHeight += newRows;
        _prevFrame = frame;
        return newRows;
    }
}
