using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using QuickShot.Native;

namespace QuickShot;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { /* 无控制台时忽略 */ }
        // 无头诊断/验收模式：不启动托盘与 UI
        if (args.Length >= 1)
        {
            switch (args[0])
            {
                case "--info":
                    return Info();
                case "--headless-full" when args.Length >= 2:
                    return SaveCapture(ScreenCapture.CaptureAll(), args[1]);
                case "--headless-region" when args.Length >= 3:
                {
                    var p = args[1].Split(',');
                    if (p.Length != 4 || !p.All(s => int.TryParse(s, out _)))
                    { Console.Error.WriteLine("region 格式: x,y,w,h"); return 2; }
                    var r = new System.Windows.Int32Rect(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
                    return SaveCapture(ScreenCapture.CapturePhysicalRect(r), args[2]);
                }
                case "--selftest":
                    return SelfTest.Run(args.Length >= 2 ? args[1] : Path.Combine(Path.GetTempPath(), "QuickShotSelfTest"));
            }
        }
        App.Main();
        return 0;
    }

    private static int Info()
    {
        var monitors = ScreenCapture.GetMonitors();
        var v = ScreenCapture.UnionBounds(monitors);
        var obj = new
        {
            virtualBounds = new { v.X, v.Y, v.Width, v.Height },
            monitors = monitors.Select(m => new
            {
                m.DeviceName,
                bounds = new { m.X, m.Y, m.Width, m.Height },
                dpi = m.DpiX, scale = m.Scale,
            }),
        };
        Console.WriteLine(JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    internal static int SaveCapture(BitmapSource bmp, string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(path);
            enc.Save(fs);
            Console.WriteLine($"saved {path} {bmp.PixelWidth}x{bmp.PixelHeight}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
