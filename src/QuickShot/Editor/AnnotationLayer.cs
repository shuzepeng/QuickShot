using System.Windows;
using System.Windows.Media;
using QuickShot.Native;

namespace QuickShot.Editor;

/// <summary>标注渲染层：物理像素坐标 → 本窗口 DIP。</summary>
public sealed class AnnotationLayer : FrameworkElement
{
    public CaptureSession? Session { get; set; }
    public MonitorInfo? Monitor { get; set; }

    public AnnotationLayer() { ClipToBounds = true; IsHitTestVisible = false; }

    protected override void OnRender(DrawingContext dc)
    {
        if (Session == null || Monitor == null) return;
        double dpi = Monitor.Scale;
        dc.PushTransform(new ScaleTransform(1 / dpi, 1 / dpi));
        dc.PushTransform(new TranslateTransform(-Monitor.X, -Monitor.Y));
        foreach (var a in Session.Annotations) a.Render(dc);
        Session.Draft?.Render(dc);
        dc.Pop();
        dc.Pop();
    }
}
