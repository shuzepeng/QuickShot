using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickShot.Core;
using QuickShot.Editor;
using QuickShot.Native;
using QuickShot.Ocr;

namespace QuickShot;

/// <summary>无头验收：多屏捕获/坐标对齐/标注渲染/撤销重做/OCR/拼接/命名/热键解析。</summary>
public static class SelfTest
{
    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        int failures = 0;
        void Check(string name, bool ok, string detail = "")
        {
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}  {detail}");
            if (!ok) failures++;
        }

        // 1. 显示器与虚拟屏
        var monitors = ScreenCapture.GetMonitors();
        var v = ScreenCapture.UnionBounds(monitors);
        Console.WriteLine($"monitors={monitors.Count} virtual={v.Width}x{v.Height} @({v.X},{v.Y})");
        foreach (var m in monitors)
            Console.WriteLine($"  {m.DeviceName} {m.Width}x{m.Height} @({m.X},{m.Y}) dpi={m.DpiX}");
        Check("monitors", monitors.Count >= 1);

        // 2. 全屏捕获尺寸 = 虚拟屏物理尺寸
        var full = ScreenCapture.CaptureAll();
        Check("full-size", full.PixelWidth == v.Width && full.PixelHeight == v.Height,
            $"{full.PixelWidth}x{full.PixelHeight}");
        Program.SaveCapture(full, Path.Combine(dir, "full.png"));

        // 3. 跨屏区域捕获与像素对齐
        var m2 = monitors.Count > 1 ? monitors[1] : monitors[0];
        var rr = m2.PhysicalBounds;
        var region = ScreenCapture.CapturePhysicalRect(rr);
        Check("region-size", region.PixelWidth == rr.Width && region.PixelHeight == rr.Height,
            $"{region.PixelWidth}x{region.PixelHeight}");
        Program.SaveCapture(region, Path.Combine(dir, "region.png"));
        var p1 = new byte[4]; region.CopyPixels(new Int32Rect(0, 0, 1, 1), p1, 4, 0);
        var p2 = new byte[4]; full.CopyPixels(new Int32Rect(rr.X - v.X, rr.Y - v.Y, 1, 1), p2, 4, 0);
        Check("region-align", p1.SequenceEqual(p2), $"px=({p1[2]},{p1[1]},{p1[0]})");

        // 4. 会话：拖拽选区 + 10 种标注 + 撤销重做
        var session = new CaptureSession(full, monitors, v, SessionMode.Normal);
        var c = new Point(v.X + 100, v.Y + 100);
        session.PointerDown(c, false);
        session.PointerMove(new Point(c.X + 800, c.Y + 600), false);
        session.PointerUp(new Point(c.X + 800, c.Y + 600), false);
        Check("selection-drag", session.HasSelection && session.Selection.Width == 800 && session.Selection.Height == 600,
            session.Selection.ToString());

        void Drag(EditorTool tool, Point a, Point b, int steps = 1)
        {
            session.SetTool(tool);
            session.PointerDown(a, false);
            for (int i = 1; i <= steps; i++)
                session.PointerMove(new Point(a.X + (b.X - a.X) * i / steps, a.Y + (b.Y - a.Y) * i / steps), false);
            session.PointerUp(b, false);
        }
        Drag(EditorTool.Rect, new Point(c.X + 40, c.Y + 40), new Point(c.X + 220, c.Y + 160));
        Drag(EditorTool.Ellipse, new Point(c.X + 260, c.Y + 40), new Point(c.X + 440, c.Y + 160));
        Drag(EditorTool.Arrow, new Point(c.X + 60, c.Y + 220), new Point(c.X + 260, c.Y + 300));
        Drag(EditorTool.Line, new Point(c.X + 300, c.Y + 220), new Point(c.X + 460, c.Y + 300));
        Drag(EditorTool.Pen, new Point(c.X + 60, c.Y + 360), new Point(c.X + 260, c.Y + 420), 12);
        Drag(EditorTool.Highlighter, new Point(c.X + 300, c.Y + 360), new Point(c.X + 500, c.Y + 380), 8);
        Drag(EditorTool.Mosaic, new Point(c.X + 540, c.Y + 40), new Point(c.X + 740, c.Y + 160));
        Drag(EditorTool.Blur, new Point(c.X + 540, c.Y + 200), new Point(c.X + 740, c.Y + 320));
        session.AddAnnotation(new TextAnnotation(new Point(c.X + 60, c.Y + 480), "QuickShot 标注测试", session.Color, 24));
        session.AddAnnotation(new NumberAnnotation(new Point(c.X + 700, c.Y + 480), 1, session.Color, 16));
        int count = session.Annotations.Count;
        Check("annotations-10", count == 10, $"count={count}");

        var composite = session.RenderComposite();
        Check("composite-size", composite.PixelWidth == 800 && composite.PixelHeight == 600);
        Program.SaveCapture(composite, Path.Combine(dir, "annotated.png"));

        session.Undo();
        Check("undo-count", session.Annotations.Count == count - 1);
        var undone = session.RenderComposite();
        Program.SaveCapture(undone, Path.Combine(dir, "undone.png"));
        var b1 = new byte[800 * 600 * 4]; composite.CopyPixels(b1, 800 * 4, 0);
        var b2 = new byte[800 * 600 * 4]; undone.CopyPixels(b2, 800 * 4, 0);
        Check("undo-pixels", !b1.SequenceEqual(b2));
        session.Redo();
        Check("redo-count", session.Annotations.Count == count);
        session.SetTool(EditorTool.None);
        Check("delete-hit", session.DeleteAt(new Point(c.X + 700, c.Y + 480)) && session.Annotations.Count == count - 1);

        // 5. OCR（合成文字图）
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 700, 180));
            var ft = new FormattedText("QuickShot OCR 测试 12345",
                System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                48, Brushes.Black, 1.0);
            dc.DrawText(ft, new Point(24, 60));
        }
        var textImg = new RenderTargetBitmap(700, 180, 96, 96, PixelFormats.Pbgra32);
        textImg.Render(dv);
        textImg.Freeze(); // OCR 在线程池线程读取，必须冻结
        Program.SaveCapture(textImg, Path.Combine(dir, "ocr-input.png"));
        var ocr = Task.Run(() => OcrService.RecognizeAsync(textImg, "")).GetAwaiter().GetResult();
        Check("ocr-engine", ocr.Error == null, ocr.Error ?? ocr.Language);
        if (ocr.Error == null)
            Check("ocr-text", (ocr.Text ?? "").Contains("12345"), (ocr.Text ?? "").ReplaceLineEndings(" "));

        // 5b. 超高图 OCR：分块原分辨率识别（2400px > 引擎上限时不应整图缩放）
        var dv2 = new DrawingVisual();
        using (var dc = dv2.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 500, 2400));
            for (int i = 1; i <= 60; i++)
            {
                var ft = new FormattedText($"LINE {i:D3} 滚动长截图 OCR 分块测试",
                    System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                    22, Brushes.Black, 1.0);
                dc.DrawText(ft, new Point(16, i * 40 - 30));
            }
        }
        var tallImg = new RenderTargetBitmap(500, 2400, 96, 96, PixelFormats.Pbgra32);
        tallImg.Render(dv2);
        tallImg.Freeze();
        var ocr2 = Task.Run(() => OcrService.RecognizeAsync(tallImg, "")).GetAwaiter().GetResult();
        File.WriteAllText(Path.Combine(dir, "ocr-tall.txt"), ocr2.Text ?? "", System.Text.Encoding.UTF8);
        File.WriteAllText(Path.Combine(dir, "ocr-tall-err.txt"), ocr2.Error ?? "(none)", System.Text.Encoding.UTF8);
        Check("ocr-tall-engine", ocr2.Error == null, ocr2.Error ?? "");
        if (ocr2.Error == null)
            Check("ocr-tall-text", (ocr2.Text ?? "").Contains("LINE 059") && (ocr2.Text ?? "").Contains("分块测试"),
                $"max={Windows.Media.Ocr.OcrEngine.MaxImageDimension} len={(ocr2.Text ?? "").Length} head=" +
                (ocr2.Text ?? "").ReplaceLineEndings("|")[..Math.Min(120, (ocr2.Text ?? "").Length)]);

        // 5c. 14px 小字（真实 UI 字号）：2x 超采样后应可识别
        var dv3 = new DrawingVisual();
        using (var dc = dv3.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 480, 1200));
            for (int i = 1; i <= 30; i++)
            {
                var ft = new FormattedText($"LINE {i:D3} 滚动测试行小字识别",
                    System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                    14, Brushes.Black, 1.0);
                dc.DrawText(ft, new Point(8, i * 40 - 26));
            }
        }
        var smallImg = new RenderTargetBitmap(480, 1200, 96, 96, PixelFormats.Pbgra32);
        smallImg.Render(dv3);
        smallImg.Freeze();
        var ocr3 = Task.Run(() => OcrService.RecognizeAsync(smallImg, "")).GetAwaiter().GetResult();
        File.WriteAllText(Path.Combine(dir, "ocr-small.txt"), ocr3.Text ?? "", System.Text.Encoding.UTF8);
        Check("ocr-small-engine", ocr3.Error == null, ocr3.Error ?? "");
        if (ocr3.Error == null)
            Check("ocr-small-text", (ocr3.Text ?? "").Contains("LINE 029") && (ocr3.Text ?? "").Contains("滚动测试行"),
                "len=" + (ocr3.Text ?? "").Length);

        // 6. 滚动拼接：合成 3000px 长文档，帧高 500、步长 370，要求逐像素一致
        int w = 400, tall = 3000, fh = 500, step = 370;
        var rng = new Random(42);
        var tallBytes = new byte[w * tall * 4];
        rng.NextBytes(tallBytes);
        byte[] FrameAt(int off)
        {
            var f = new byte[w * fh * 4];
            Array.Copy(tallBytes, off * w * 4, f, 0, w * fh * 4);
            return f;
        }
        var stitcher = new ScrollStitcher(FrameAt(0), w, fh);
        for (int off = step; off + fh <= tall; off += step) stitcher.AppendFrame(FrameAt(off));
        stitcher.AppendFrame(FrameAt(tall - fh));
        Check("stitch-height", stitcher.Height == tall, $"height={stitcher.Height} frames={stitcher.FrameCount} mismatch={stitcher.MismatchFrames}");
        bool exact = true;
        for (int i = 0; i < w * tall * 4; i++)
            if (stitcher.Canvas[i] != tallBytes[i]) { exact = false; break; }
        Check("stitch-exact", exact);

        // 7. 命名与热键
        var name = NamingService.Render("QuickShot_{date}_{time}_{seq}", new DateTime(2026, 12, 18, 9, 5, 3), 7, 800, 600);
        Check("naming", name == "QuickShot_20261218_090503_007", name);
        Check("hotkey-parse", Hotkey.TryParse("Ctrl+Alt+A", out var hk) && hk!.ToString() == "Ctrl+Alt+A");

        Console.WriteLine(failures == 0 ? "SELFTEST OK" : $"SELFTEST FAILED ({failures})");
        Console.WriteLine("artifacts: " + dir);
        return failures == 0 ? 0 : 1;
    }
}
