using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using QuickShot.Core;
using QuickShot.Native;
using static QuickShot.Native.NativeMethods;

namespace QuickShot.Pin;

/// <summary>贴图：置顶悬浮图像。拖动移动 / 滚轮缩放 / Ctrl+滚轮透明度 / 双击或中键关闭 / 右键菜单。</summary>
public partial class PinWindow : Window
{
    private readonly BitmapSource _bmp;
    private readonly double _dpi;
    private readonly double _baseW, _baseH;
    private double _scale;
    private double _physX, _physY;

    public PinWindow(BitmapSource bmp)
    {
        InitializeComponent();
        _bmp = bmp;
        Img.Source = bmp;

        GetCursorPos(out POINT cp);
        var monitors = ScreenCapture.GetMonitors();
        var m = monitors.FirstOrDefault(mo =>
            cp.X >= mo.X && cp.X < mo.X + mo.Width && cp.Y >= mo.Y && cp.Y < mo.Y + mo.Height) ?? monitors[0];
        _dpi = m.Scale;
        _baseW = bmp.PixelWidth / _dpi;
        _baseH = bmp.PixelHeight / _dpi;
        _scale = Math.Min(1, Math.Min(m.Width * 0.8 / bmp.PixelWidth, m.Height * 0.8 / bmp.PixelHeight));
        _physX = Math.Clamp(cp.X - _baseW * _scale * _dpi / 2, m.X, m.X + m.Width - _baseW * _scale * _dpi);
        _physY = Math.Clamp(cp.Y - _baseH * _scale * _dpi / 2, m.Y, m.Y + m.Height - _baseH * _scale * _dpi);
        ApplySize();

        Frame.ToolTip = $"{bmp.PixelWidth}×{bmp.PixelHeight} · 拖动移动 · 滚轮缩放 · Ctrl+滚轮透明度 · 双击关闭";
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowPos(hwnd, IntPtr.Zero, (int)_physX, (int)_physY,
                (int)(Width * _dpi), (int)(Height * _dpi), 0x0040 | 0x0010);
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is Thumb) return;
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        MouseDoubleClick += (_, _) => Close();
        MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) Close(); };
        MouseWheel += OnWheel;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        var menu = new ContextMenu();
        var copy = new MenuItem { Header = "复制图像" };
        copy.Click += (_, _) => ClipboardHelper.SetImage(_bmp);
        var save = new MenuItem { Header = "另存为…" };
        save.Click += (_, _) => SaveService.Save(_bmp, App.Settings, dialog: true);
        var ocr = new MenuItem { Header = "OCR 取字" };
        ocr.Click += (_, _) => ((App)Application.Current).OcrBitmap(_bmp);
        var close = new MenuItem { Header = "关闭 (Esc)" };
        close.Click += (_, _) => Close();
        menu.Items.Add(copy); menu.Items.Add(save); menu.Items.Add(ocr);
        menu.Items.Add(new Separator()); menu.Items.Add(close);
        ContextMenu = menu;
    }

    private void ApplySize()
    {
        Width = _baseW * _scale + 20;
        Height = _baseH * _scale + 20;
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            Opacity = Math.Clamp(Opacity + (e.Delta > 0 ? 0.05 : -0.05), 0.2, 1.0);
        else
        {
            _scale = Math.Clamp(_scale * (e.Delta > 0 ? 1.1 : 1 / 1.1), 0.1, 8.0);
            ApplySize();
        }
        e.Handled = true;
    }

    private void Grip_DragDelta(object sender, DragDeltaEventArgs e)
    {
        _scale = Math.Clamp(_scale * (1 + e.HorizontalChange / 200.0), 0.1, 8.0);
        ApplySize();
        e.Handled = true;
    }
}
