using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickShot.Core;

public static class ClipboardHelper
{
    /// <summary>DIB + PNG 双格式写入，兼容 Office/微信/浏览器等粘贴目标。</summary>
    public static void SetImage(BitmapSource image)
    {
        var dob = new DataObject();
        dob.SetImage(image);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        var ms = new MemoryStream();
        png.Save(ms);
        ms.Position = 0;
        dob.SetData("PNG", ms);
        for (int i = 0; i < 5; i++)
        {
            try { Clipboard.SetDataObject(dob, true); return; }
            catch (System.Runtime.InteropServices.COMException) { Thread.Sleep(60); }
        }
    }

    public static BitmapSource? GetImage()
    {
        try
        {
            if (Clipboard.ContainsImage()) return Clipboard.GetImage();
            if (Clipboard.ContainsData("PNG"))
            {
                if (Clipboard.GetData("PNG") is MemoryStream ms)
                {
                    var dec = new PngBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    return dec.Frames[0];
                }
            }
            if (Clipboard.ContainsFileDropList())
            {
                foreach (var f in Clipboard.GetFileDropList())
                {
                    var ext = Path.GetExtension(f)?.ToLowerInvariant();
                    if (ext is ".png" or ".jpg" or ".jpeg" or ".bmp" && File.Exists(f))
                        return LoadFile(f);
                }
            }
        }
        catch { /* 剪贴板被占用 */ }
        return null;
    }

    public static BitmapSource LoadFile(string path)
    {
        var dec = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        return dec.Frames[0];
    }

    public static void SetText(string text)
    {
        for (int i = 0; i < 5; i++)
        {
            try { Clipboard.SetText(text); return; }
            catch (System.Runtime.InteropServices.COMException) { Thread.Sleep(60); }
        }
    }
}
