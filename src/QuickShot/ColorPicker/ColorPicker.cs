using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickShot.Core;
using QuickShot.Editor;
using QuickShot.Native;
using static QuickShot.Native.NativeMethods;

namespace QuickShot.ColorPicker;

public sealed class ColorPickerController
{
    private readonly List<ColorPickerWindow> _windows = new();
    private readonly AppSettings _settings;
    public event Action? Closed;
    public event Action<string>? Picked;

    public ColorPickerController(AppSettings settings) { _settings = settings; }

    public void Start()
    {
        var monitors = ScreenCapture.GetMonitors();
        foreach (var m in monitors)
        {
            var w = new ColorPickerWindow(this, m, _settings);
            _windows.Add(w);
            w.Show();
        }
        GetCursorPos(out POINT cp);
        var target = _windows.FirstOrDefault(w =>
            cp.X >= w.Monitor.X && cp.X < w.Monitor.X + w.Monitor.Width &&
            cp.Y >= w.Monitor.Y && cp.Y < w.Monitor.Y + w.Monitor.Height) ?? _windows[0];
        target.Activate();
        target.Focus();
    }

    internal void OnPicked(string text) => Picked?.Invoke(text);

    public void CloseAll()
    {
        foreach (var w in _windows) w.Close();
        _windows.Clear();
        Closed?.Invoke();
    }
}

/// <summary>全屏透明取色层：放大镜跟随，点击复制颜色，Ctrl 切换 HEX/RGB，Esc 退出。</summary>
public sealed class ColorPickerWindow : Window
{
    private readonly ColorPickerController _controller;
    public MonitorInfo Monitor { get; }
    private readonly AppSettings _settings;
    private readonly LoupeControl _loupe;
    private readonly Grid _root;
    private BitmapSource? _lastSample;
    private Point _lastPhysical;
    private bool _ctrlHeld;

    public ColorPickerWindow(ColorPickerController controller, MonitorInfo m, AppSettings settings)
    {
        _controller = controller; Monitor = m; _settings = settings;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Cursor = Cursors.Cross;
        Focusable = true;
        FocusVisualStyle = null;
        Width = m.Width / m.Scale;
        Height = m.Height / m.Scale;
        _root = new Grid { Background = Brushes.Transparent };
        _loupe = new LoupeControl { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        _root.Children.Add(_loupe);
        Content = _root;

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowPos(hwnd, IntPtr.Zero, m.X, m.Y, m.Width, m.Height, 0x0040 | 0x0010);
            SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE); // 取色层不入镜
        };
        MouseMove += (_, e) => UpdateLoupe(e.GetPosition(_root));
        MouseLeftButtonDown += (_, e) => Pick();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { _controller.CloseAll(); e.Handled = true; }
            else if (e.Key is Key.LeftCtrl or Key.RightCtrl) { _ctrlHeld = true; RefreshLoupe(); }
        };
        KeyUp += (_, e) =>
        {
            if (e.Key is Key.LeftCtrl or Key.RightCtrl) { _ctrlHeld = false; RefreshLoupe(); }
        };
    }

    private bool RgbFirst => (_settings.ColorFormat == "rgb") ^ _ctrlHeld;

    private void UpdateLoupe(Point dip)
    {
        _lastPhysical = new Point(Monitor.X + dip.X * Monitor.Scale, Monitor.Y + dip.Y * Monitor.Scale);
        var monitors = ScreenCapture.GetMonitors();
        var v = ScreenCapture.UnionBounds(monitors);
        int half = LoupeControl.SampleSize / 2;
        int sx = (int)Math.Clamp(_lastPhysical.X - half, v.X, v.X + v.Width - LoupeControl.SampleSize);
        int sy = (int)Math.Clamp(_lastPhysical.Y - half, v.Y, v.Y + v.Height - LoupeControl.SampleSize);
        _lastSample = ScreenCapture.CapturePhysicalRect(new Int32Rect(sx, sy, LoupeControl.SampleSize, LoupeControl.SampleSize), monitors);
        RefreshLoupe();
        double left = dip.X + 18, top = dip.Y + 18;
        if (left + _loupe.Width > Width - 4) left = dip.X - _loupe.Width - 18;
        if (top + 220 > Height - 4) top = dip.Y - 220 - 18;
        _loupe.Margin = new Thickness(Math.Max(4, left), Math.Max(4, top), 0, 0);
    }

    private void RefreshLoupe()
    {
        if (_lastSample == null) return;
        _loupe.Update(_lastSample, _lastPhysical, "点击复制颜色 · Ctrl 切换格式 · Esc 退出", RgbFirst);
    }

    private void Pick()
    {
        if (_lastSample == null) return;
        var px = new byte[4];
        _lastSample.CopyPixels(new Int32Rect(LoupeControl.SampleSize / 2, LoupeControl.SampleSize / 2, 1, 1), px, 4, 0);
        string text = RgbFirst
            ? $"{px[2]}, {px[1]}, {px[0]}"
            : $"#{px[2]:X2}{px[1]:X2}{px[0]:X2}";
        ClipboardHelper.SetText(text);
        _controller.OnPicked(text);
        _controller.CloseAll();
    }
}
