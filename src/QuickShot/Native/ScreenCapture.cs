using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickShot.Core;
using static QuickShot.Native.NativeMethods;

namespace QuickShot.Native;

public sealed record MonitorInfo(IntPtr Handle, string DeviceName, Int32Rect PhysicalBounds, uint DpiX, uint DpiY)
{
    public double Scale => DpiX / 96.0;
    public int X => PhysicalBounds.X;
    public int Y => PhysicalBounds.Y;
    public int Width => PhysicalBounds.Width;
    public int Height => PhysicalBounds.Height;
}

/// <summary>
/// 物理像素截图：逐显示器 CreateDC + BitBlt（PerMonitorV2 下坐标即物理像素，混合 DPI 安全）。
/// </summary>
public static class ScreenCapture
{
    public static List<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr hdc, IntPtr r, IntPtr l) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(h, ref mi))
            {
                uint dx = 96, dy = 96;
                try { GetDpiForMonitor(h, 0, out dx, out dy); } catch { /* shcore 缺失时按 96 */ }
                if (dx == 0) dx = 96; if (dy == 0) dy = 96;
                var rc = mi.rcMonitor;
                list.Add(new MonitorInfo(h, mi.szDevice,
                    new Int32Rect(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top), dx, dy));
            }
            return true;
        }, IntPtr.Zero);
        if (list.Count == 0)
        {
            int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
            list.Add(new MonitorInfo(IntPtr.Zero, "DISPLAY", new Int32Rect(0, 0, w, h), 96, 96));
        }
        return list;
    }

    public static Int32Rect UnionBounds(IEnumerable<MonitorInfo> monitors)
    {
        int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
        foreach (var m in monitors)
        {
            l = Math.Min(l, m.X); t = Math.Min(t, m.Y);
            r = Math.Max(r, m.X + m.Width); b = Math.Max(b, m.Y + m.Height);
        }
        return new Int32Rect(l, t, r - l, b - t);
    }

    /// <summary>截取物理矩形（可跨屏），返回 96DPI 的 WriteableBitmap（1 单位 = 1 物理像素）。</summary>
    public static WriteableBitmap CapturePhysicalRect(Int32Rect rect, IReadOnlyList<MonitorInfo>? monitors = null)
    {
        monitors ??= GetMonitors();
        var wb = new WriteableBitmap(Math.Max(1, rect.Width), Math.Max(1, rect.Height), 96, 96, PixelFormats.Bgra32, null);
        foreach (var m in monitors)
        {
            var inter = Intersect(rect, m.PhysicalBounds);
            if (inter.Width <= 0 || inter.Height <= 0) continue;
            var bytes = CaptureMonitorRegion(m, inter.X - m.X, inter.Y - m.Y, inter.Width, inter.Height);
            wb.WritePixels(new Int32Rect(inter.X - rect.X, inter.Y - rect.Y, inter.Width, inter.Height),
                bytes, inter.Width * 4, 0);
        }
        wb.Freeze();
        return wb;
    }

    public static WriteableBitmap CaptureAll()
    {
        var monitors = GetMonitors();
        var v = UnionBounds(monitors);
        return CapturePhysicalRect(v, monitors);
    }

    public static byte[] CaptureRegionBytes(Int32Rect rect)
    {
        var wb = CapturePhysicalRect(rect);
        var bytes = new byte[rect.Width * rect.Height * 4];
        wb.CopyPixels(bytes, rect.Width * 4, 0);
        return bytes;
    }

    public static Color GetPixel(int x, int y)
    {
        var wb = CapturePhysicalRect(new Int32Rect(x, y, 1, 1));
        var px = new byte[4];
        wb.CopyPixels(px, 4, 0);
        return Color.FromRgb(px[2], px[1], px[0]);
    }

    /// <summary>从显示器 DC 截取 monitor 内相对区域 (sx,sy,w,h) 的 BGRA 字节。</summary>
    private static byte[] CaptureMonitorRegion(MonitorInfo m, int sx, int sy, int w, int h)
    {
        IntPtr hdcScreen = CreateDC("DISPLAY", m.DeviceName, IntPtr.Zero, IntPtr.Zero);
        if (hdcScreen == IntPtr.Zero) throw new InvalidOperationException("CreateDC failed for " + m.DeviceName);
        IntPtr hdcMem = CreateCompatibleDC(hdcScreen);
        var bmi = new BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32, biCompression = 0,
            biSizeImage = (uint)(w * h * 4),
        };
        IntPtr bits = IntPtr.Zero, old = IntPtr.Zero, bmp = IntPtr.Zero;
        try
        {
            bmp = CreateDIBSection(hdcScreen, ref bmi, 0, out bits, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero || bits == IntPtr.Zero) throw new InvalidOperationException("CreateDIBSection failed");
            old = SelectObject(hdcMem, bmp);
            if (!BitBlt(hdcMem, 0, 0, w, h, hdcScreen, sx, sy, SRCCOPY | CAPTUREBLT))
                throw new InvalidOperationException("BitBlt failed");
            GdiFlush();
            var bytes = new byte[w * h * 4];
            Marshal.Copy(bits, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            if (old != IntPtr.Zero) SelectObject(hdcMem, old);
            if (bmp != IntPtr.Zero) DeleteObject(bmp);
            DeleteDC(hdcMem);
            DeleteDC(hdcScreen);
        }
    }

    public static Int32Rect Intersect(Int32Rect a, Int32Rect b)
    {
        int l = Math.Max(a.X, b.X), t = Math.Max(a.Y, b.Y);
        int r = Math.Min(a.X + a.Width, b.X + b.Width), bo = Math.Min(a.Y + a.Height, b.Y + b.Height);
        return r > l && bo > t ? new Int32Rect(l, t, r - l, bo - t) : new Int32Rect(0, 0, 0, 0);
    }
}
