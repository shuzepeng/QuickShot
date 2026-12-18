using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;

namespace QuickShot.Ocr;

/// <summary>系统离线 OCR（Windows.Media.Ocr）。依赖系统语言包中的「光学字符识别」功能。</summary>
public static class OcrService
{
    public sealed record Outcome(string? Text, string Language, string? Error);

    // Windows OCR 会在汉字之间插空格（逐字成词），按 CJK 邻接去除
    private static readonly System.Text.RegularExpressions.Regex CjkSpaces =
        new(@"(?<=[一-鿿])\s+(?=[一-鿿])", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static IReadOnlyList<string> AvailableLanguages()
    {
        try { return OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    public static async Task<Outcome> RecognizeAsync(BitmapSource src, string langTag)
    {
        try
        {
            var converted = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            var wb = new WriteableBitmap(converted);
            int w = wb.PixelWidth, h = wb.PixelHeight;
            uint max = OcrEngine.MaxImageDimension;
            // 小字识别率骤降：超采样到有效字高≈40px；窄图 3x、宽图 2x，并按宽度上限收敛
            double factor = w < 1600 ? 3 : 2;
            factor = Math.Max(1, Math.Min(factor, Math.Min(4000.0 / w, 30000.0 / h)));
            if (factor > 1)
            {
                wb = new WriteableBitmap(new TransformedBitmap(wb, new ScaleTransform(factor, factor)));
                w = wb.PixelWidth; h = wb.PixelHeight;
            }
            if (w > max)
            {
                double scale = (double)max / w;
                wb = new WriteableBitmap(new TransformedBitmap(wb, new ScaleTransform(scale, scale)));
                w = wb.PixelWidth; h = wb.PixelHeight;
            }
            wb.Freeze(); // 分块循环跨 await 线程后仍可 CopyPixels（Freezable 线程亲和）
            var engine = CreateEngine(langTag);
            if (engine == null)
                return new Outcome(null, "",
                    "未检测到系统 OCR 语言包。\n请在 Windows 设置 → 时间和语言 → 语言和区域 → 中文(简体，中国) → 语言选项 → 安装「光学字符识别」功能后重试。");

            // 超高图竖切分块识别；块高≤4000 控制单块像素量（引擎对超大块极慢），块间重叠 64px 去重
            var text = new System.Text.StringBuilder();
            var tail = new HashSet<string>();
            int overlap = 64;
            int chunkCap = (int)Math.Min(max, 4000);
            int step = Math.Max(1, chunkCap - overlap);
            for (int y = 0; y < h; y += step)
            {
                int chunkH = Math.Min(chunkCap, h - y);
                if (chunkH < 8) break;
                bool last = y + chunkH >= h;
                var bytes = new byte[w * chunkH * 4];
                wb.CopyPixels(new Int32Rect(0, y, w, chunkH), bytes, w * 4, 0);
                var buffer = CryptographicBuffer.CreateFromByteArray(bytes);
                using var software = SoftwareBitmap.CreateCopyFromBuffer(buffer, BitmapPixelFormat.Bgra8, w, chunkH);
                var result = await engine.RecognizeAsync(software);
                var lines = result.Lines.Select(l => CjkSpaces.Replace(l.Text, "")).ToList();
                if (!last && lines.Count > 0) lines.RemoveAt(lines.Count - 1); // 块底可能被截断的行，由下一块重叠区完整覆盖
                foreach (var line in lines)
                {
                    if (line.Length == 0) { text.AppendLine(); continue; }
                    if (tail.Contains(line)) continue;
                    tail.Add(line);
                    if (tail.Count > 200) tail.Remove(tail.First());
                    text.AppendLine(line);
                }
                if (last) break;
            }
            return new Outcome(text.ToString().TrimEnd(), engine.RecognizerLanguage.LanguageTag, null);
        }
        catch (Exception ex)
        {
            return new Outcome(null, "", ex.Message);
        }
    }

    private static Windows.Media.Ocr.OcrEngine? CreateEngine(string langTag)
    {
        Windows.Media.Ocr.OcrEngine? engine = null;
        if (!string.IsNullOrWhiteSpace(langTag))
            engine = Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language(langTag));
        engine ??= Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null)
        {
            var avail = Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages;
            if (avail.Count > 0) engine = Windows.Media.Ocr.OcrEngine.TryCreateFromLanguage(avail[0]);
        }
        return engine;
    }
}
