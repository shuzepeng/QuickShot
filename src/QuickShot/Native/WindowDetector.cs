using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using static QuickShot.Native.NativeMethods;

namespace QuickShot.Native;

public sealed record WindowInfo(IntPtr Hwnd, string Title, string Class, Int32Rect Bounds);

/// <summary>顶层窗口枚举与命中：DWM 扩展边界（物理像素），排除自身/工具窗口/隐藏窗口。</summary>
public static class WindowDetector
{
    private static readonly string[] SkipClasses =
        { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow" };

    public static List<WindowInfo> GetWindows(Int32Rect virtualBounds, uint excludePid)
    {
        var list = new List<WindowInfo>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == excludePid) return true;
            long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            if ((ex & WS_EX_TOOLWINDOW) != 0 || (ex & WS_EX_TRANSPARENT) != 0) return true;
            if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return true;
            var cls = new StringBuilder(64);
            GetClassName(hwnd, cls, 64);
            if (SkipClasses.Contains(cls.ToString())) return true;

            Int32Rect bounds;
            if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT rc, Marshal.SizeOf<RECT>()) == 0)
                bounds = new Int32Rect(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top);
            else
            {
                GetWindowRect(hwnd, out rc);
                bounds = new Int32Rect(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top);
            }
            bounds = ScreenCapture.Intersect(bounds, virtualBounds);
            if (bounds.Width < 8 || bounds.Height < 8) return true;
            var title = new StringBuilder(256);
            GetWindowText(hwnd, title, 256);
            list.Add(new WindowInfo(hwnd, title.ToString(), cls.ToString(), bounds));
            return true;
        }, IntPtr.Zero);
        return list; // EnumWindows 按 Z 序从上到下
    }

    /// <summary>命中点最上层窗口（列表已按 Z 序）。</summary>
    public static WindowInfo? WindowAt(Point physical, IReadOnlyList<WindowInfo> windows)
    {
        foreach (var w in windows)
            if (physical.X >= w.Bounds.X && physical.X < w.Bounds.X + w.Bounds.Width &&
                physical.Y >= w.Bounds.Y && physical.Y < w.Bounds.Y + w.Bounds.Height)
                return w;
        return null;
    }
}
