using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickShot.Native;
using static QuickShot.Native.NativeMethods;

namespace QuickShot.Scrolling;

/// <summary>滚动截图进度窗：缩略图 + 统计 + 停止/取消。自动避开截图区域，且自身不入镜。</summary>
public sealed class ScrollProgressWindow : Window
{
    private readonly Image _thumb;
    private readonly TextBlock _stats;

    public ScrollProgressWindow(ScrollController controller, IReadOnlyList<MonitorInfo> monitors)
    {
        Title = "滚动长截图";
        WindowStyle = WindowStyle.ToolWindow;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Width = 300; Height = 330;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _thumb = new Image { Stretch = Stretch.Uniform, MaxHeight = 210 };
        RenderOptions.SetBitmapScalingMode(_thumb, BitmapScalingMode.HighQuality);
        _stats = new TextBlock { Margin = new Thickness(0, 6, 0, 6), Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0x00, 0x00, 0x00)), FontSize = 12, TextWrapping = TextWrapping.Wrap };
        var stop = new Button { Content = "停止并完成", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 0) };
        stop.Click += (_, _) => controller.Finish();
        var cancel = new Button { Content = "取消", Padding = new Thickness(10, 4, 10, 4) };
        cancel.Click += (_, _) => controller.Cancel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(stop); buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(10) };
        panel.Children.Add(new TextBlock { Text = "正在滚动拼接…", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(new Border { Child = _thumb, Background = Brushes.White, MinHeight = 120 });
        panel.Children.Add(_stats);
        panel.Children.Add(buttons);
        Content = panel;

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
            var region = controller.Region;
            var m = monitors.FirstOrDefault(mo =>
                region.X >= mo.X && region.X < mo.X + mo.Width && region.Y >= mo.Y && region.Y < mo.Y + mo.Height) ?? monitors[0];
            int w = (int)(Width * m.Scale), h = (int)(Height * m.Scale);
            // 候选位置：区域右/左/下/上，均避开区域；再不行放其他显示器
            var candidates = new (int x, int y)[]
            {
                (region.X + region.Width + 12, region.Y),
                (region.X - w - 12, region.Y),
                (region.X, region.Y + region.Height + 12),
                (region.X, region.Y - h - 12),
            };
            foreach (var (x, y) in candidates)
            {
                if (x < m.X || y < m.Y || x + w > m.X + m.Width || y + h > m.Y + m.Height) continue;
                var cand = new Int32Rect(x, y, w, h);
                var inter = ScreenCapture.Intersect(cand, region);
                if (inter.Width > 0 && inter.Height > 0) continue;
                SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, 0x0040 | 0x0010);
                return;
            }
            var other = monitors.FirstOrDefault(mo => mo != m);
            if (other != null)
            {
                SetWindowPos(hwnd, IntPtr.Zero, other.X + 20, other.Y + 20, w, h, 0x0040 | 0x0010);
                return;
            }
            // shortcut: 单屏且区域占满全屏时无处可放，进度窗会入镜；建议区域略小于全屏
            SetWindowPos(hwnd, IntPtr.Zero, m.X + m.Width - w - 12, m.Y + m.Height - h - 12, w, h, 0x0040 | 0x0010);
        };
    }

    public void Update(BitmapSource stitched, int frames, int height, bool activated)
    {
        _thumb.Source = stitched;
        _stats.Text = $"已拼接 {frames} 帧 · 高度 {height}px" + (activated ? " · 已激活目标窗口滚动" : "");
    }
}
