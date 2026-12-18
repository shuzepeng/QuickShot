using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using QuickShot.Native;
using static QuickShot.Native.NativeMethods;

namespace QuickShot;

/// <summary>延时截图倒计时窗。</summary>
public sealed class DelayWindow : Window
{
    private readonly TextBlock _count;
    private readonly DispatcherTimer _timer;
    private int _remaining;
    public event Action? Completed;
    public event Action? Cancelled;

    public DelayWindow(int seconds)
    {
        _remaining = Math.Clamp(seconds, 1, 10);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = 280; Height = 160;
        Focusable = true;
        FocusVisualStyle = null;

        _count = new TextBlock
        {
            Text = _remaining.ToString(),
            FontSize = 64, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(_count);
        panel.Children.Add(new TextBlock
        {
            Text = "延时截图 · Esc 取消",
            FontSize = 13, Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0),
        });
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xDD, 0x00, 0x00, 0x00)),
            CornerRadius = new CornerRadius(10),
            Child = panel,
        };

        GetCursorPos(out POINT cp);
        var monitors = ScreenCapture.GetMonitors();
        var m = monitors.FirstOrDefault(mo =>
            cp.X >= mo.X && cp.X < mo.X + mo.Width && cp.Y >= mo.Y && cp.Y < mo.Y + mo.Height) ?? monitors[0];
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            _remaining--;
            if (_remaining <= 0) { _timer.Stop(); Close(); Completed?.Invoke(); }
            else _count.Text = _remaining.ToString();
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int w = (int)(Width * m!.Scale), h = (int)(Height * m!.Scale);
            SetWindowPos(hwnd, IntPtr.Zero, m!.X + (m!.Width - w) / 2, m!.Y + (m!.Height - h) / 2, w, h, 0x0040 | 0x0010);
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { _timer.Stop(); Close(); Cancelled?.Invoke(); e.Handled = true; }
        };
        _timer.Start();
    }
}
