using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickShot.Editor;

/// <summary>放大镜：21×21 物理像素放大 6 倍 + 十字线 + HEX/RGB/坐标/尺寸。选区与取色器共用。</summary>
public sealed class LoupeControl : Border
{
    private readonly Image _zoom;
    private readonly TextBlock _hex, _rgb, _pos, _extra;
    public const int SampleSize = 21;
    private const int ZoomSize = SampleSize * 6;

    public LoupeControl()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x00, 0x00, 0x00));
        BorderBrush = new SolidColorBrush(Color.FromRgb(0x2B, 0x7F, 0xFF));
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(4);
        Padding = new Thickness(6);
        Width = ZoomSize + 14;
        IsHitTestVisible = false;

        _zoom = new Image
        {
            Width = ZoomSize, Height = ZoomSize,
            Stretch = Stretch.Fill,
        };
        RenderOptions.SetBitmapScalingMode(_zoom, BitmapScalingMode.NearestNeighbor);
        var grid = new Grid();
        grid.Children.Add(_zoom);
        var crossH = new System.Windows.Shapes.Line
        { X1 = 0, X2 = ZoomSize, Y1 = ZoomSize / 2.0, Y2 = ZoomSize / 2.0, Stroke = Brushes.White, StrokeThickness = 1, Opacity = 0.55 };
        var crossV = new System.Windows.Shapes.Line
        { X1 = ZoomSize / 2.0, X2 = ZoomSize / 2.0, Y1 = 0, Y2 = ZoomSize, Stroke = Brushes.White, StrokeThickness = 1, Opacity = 0.55 };
        var center = new System.Windows.Shapes.Rectangle
        {
            Width = 6, Height = 6, Stroke = new SolidColorBrush(Color.FromRgb(0x2B, 0x7F, 0xFF)), StrokeThickness = 1,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        grid.Children.Add(crossH); grid.Children.Add(crossV); grid.Children.Add(center);

        var panel = new StackPanel { Margin = new Thickness(0, 5, 0, 0) };
        _hex = new TextBlock { Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Consolas") };
        _rgb = new TextBlock { Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)), FontSize = 11, FontFamily = new FontFamily("Consolas") };
        _pos = new TextBlock { Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)), FontSize = 11, FontFamily = new FontFamily("Consolas") };
        _extra = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0x2B, 0x7F, 0xFF)), FontSize = 11, TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(_hex); panel.Children.Add(_rgb); panel.Children.Add(_pos); panel.Children.Add(_extra);

        var root = new StackPanel();
        root.Children.Add(grid);
        root.Children.Add(panel);
        Child = root;
    }

    public void Update(BitmapSource sample21, Point physical, string extra, bool rgbFirst = false)
    {
        _zoom.Source = sample21;
        var px = new byte[4];
        try
        {
            var centerRect = new Int32Rect(SampleSize / 2, SampleSize / 2, 1, 1);
            sample21.CopyPixels(centerRect, px, 4, 0);
        }
        catch { px = new byte[] { 0, 0, 0, 255 }; }
        string hex = $"#{px[2]:X2}{px[1]:X2}{px[0]:X2}";
        string rgb = $"{px[2]}, {px[1]}, {px[0]}";
        _hex.Text = rgbFirst ? rgb : hex;
        _rgb.Text = rgbFirst ? hex : rgb;
        _pos.Text = $"({(int)physical.X}, {(int)physical.Y})";
        _extra.Text = extra;
    }
}
