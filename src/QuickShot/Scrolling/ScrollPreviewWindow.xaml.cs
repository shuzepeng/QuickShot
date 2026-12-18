using System.Windows;
using System.Windows.Media.Imaging;
using QuickShot.Core;

namespace QuickShot.Scrolling;

public partial class ScrollPreviewWindow : Window
{
    private readonly BitmapSource _bmp;
    private readonly AppSettings _settings;

    public ScrollPreviewWindow(BitmapSource bmp, AppSettings settings)
    {
        InitializeComponent();
        _bmp = bmp; _settings = settings;
        PreviewImage.Source = bmp;
        Info.Text = $"{bmp.PixelWidth} × {bmp.PixelHeight}";
        Width = Math.Min(bmp.PixelWidth + 60, SystemParameters.PrimaryScreenWidth * 0.9);
        Height = Math.Min(bmp.PixelHeight + 130, SystemParameters.PrimaryScreenHeight * 0.9);
        Title = $"长截图预览 {bmp.PixelWidth}×{bmp.PixelHeight}";
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        ClipboardHelper.SetImage(_bmp);
        ((App)Application.Current).ShowTip("长截图", "已复制到剪贴板");
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var path = SaveService.Save(_bmp, _settings, dialog: true);
        if (path != null) ((App)Application.Current).ShowTip("已保存", path);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
