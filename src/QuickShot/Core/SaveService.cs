using System.IO;
using System.Windows.Media.Imaging;

namespace QuickShot.Core;

public static class SaveService
{
    public static string NormalizeExt(string format) => format.ToLowerInvariant() switch
    {
        "jpg" or "jpeg" => "jpg",
        "bmp" => "bmp",
        _ => "png",
    };

    /// <summary>dialog=true 弹保存对话框；false 直接按模板落盘到设置目录。返回路径，取消返回 null。</summary>
    public static string? Save(BitmapSource bmp, AppSettings settings, bool dialog)
    {
        string ext = NormalizeExt(settings.ImageFormat);
        string folder = Directory.Exists(settings.SaveFolder)
            ? settings.SaveFolder
            : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        string name = NamingService.NextFileName(folder, settings.NamingTemplate, ext, bmp.PixelWidth, bmp.PixelHeight);
        string path;
        if (dialog)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "保存截图",
                Filter = "PNG 图片|*.png|JPEG 图片|*.jpg;*.jpeg|BMP 图片|*.bmp",
                FilterIndex = ext == "png" ? 1 : ext == "jpg" ? 2 : 3,
                InitialDirectory = folder,
                FileName = name,
                DefaultExt = ext,
                AddExtension = true,
            };
            if (dlg.ShowDialog() != true) return null;
            path = dlg.FileName;
            ext = NormalizeExt(Path.GetExtension(path).TrimStart('.'));
        }
        else
        {
            Directory.CreateDirectory(settings.SaveFolder);
            path = Path.Combine(settings.SaveFolder, NamingService.NextFileName(
                settings.SaveFolder, settings.NamingTemplate, ext, bmp.PixelWidth, bmp.PixelHeight));
        }
        Encode(bmp, path, ext, settings.JpegQuality);
        Logger.Info("saved " + path);
        return path;
    }

    public static void Encode(BitmapSource bmp, string path, string ext, int jpegQuality)
    {
        BitmapEncoder enc = NormalizeExt(ext) switch
        {
            "jpg" => new JpegBitmapEncoder { QualityLevel = Math.Clamp(jpegQuality, 1, 100) },
            "bmp" => new BmpBitmapEncoder(),
            _ => new PngBitmapEncoder(),
        };
        enc.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
