using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickShot.Core;

namespace QuickShot.Editor;

/// <summary>所有标注以「虚拟屏物理像素」坐标存储，渲染时由调用方做变换。不可变，便于快照撤销。</summary>
public abstract class Annotation
{
    public abstract void Render(DrawingContext dc);
    public abstract bool HitTest(Point p);

    protected static double DistanceToSegment(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double len2 = dx * dx + dy * dy;
        double t = len2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0, 1);
        double px = a.X + t * dx - p.X, py = a.Y + t * dy - p.Y;
        return Math.Sqrt(px * px + py * py);
    }
}

public sealed class RectAnnotation : Annotation
{
    public Int32Rect Bounds { get; }
    public Color Color { get; }
    public double Width { get; }
    public RectAnnotation(Int32Rect bounds, Color color, double width) { Bounds = bounds; Color = color; Width = width; }
    public override void Render(DrawingContext dc) =>
        dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color), Width),
            new Rect(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height));
    public override bool HitTest(Point p)
    {
        var r = new Rect(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height);
        r.Inflate(Width / 2 + 4, Width / 2 + 4);
        return r.Contains(p);
    }
}

public sealed class EllipseAnnotation : Annotation
{
    public Int32Rect Bounds { get; }
    public Color Color { get; }
    public double Width { get; }
    public EllipseAnnotation(Int32Rect bounds, Color color, double width) { Bounds = bounds; Color = color; Width = width; }
    public override void Render(DrawingContext dc)
    {
        double rx = Bounds.Width / 2.0, ry = Bounds.Height / 2.0;
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color), Width),
            new Point(Bounds.X + rx, Bounds.Y + ry), rx, ry);
    }
    public override bool HitTest(Point p)
    {
        double rx = Bounds.Width / 2.0, ry = Bounds.Height / 2.0;
        if (rx < 1 || ry < 1) return false;
        double dx = (p.X - (Bounds.X + rx)) / rx, dy = (p.Y - (Bounds.Y + ry)) / ry;
        double d = Math.Sqrt(dx * dx + dy * dy);
        return Math.Abs(d - 1) * Math.Min(rx, ry) < Width / 2 + 5;
    }
}

public sealed class ArrowAnnotation : Annotation
{
    public Point From { get; }
    public Point To { get; }
    public Color Color { get; }
    public double Width { get; }
    public ArrowAnnotation(Point from, Point to, Color color, double width) { From = from; To = to; Color = color; Width = width; }
    public override void Render(DrawingContext dc)
    {
        double dx = To.X - From.X, dy = To.Y - From.Y;
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1) return;
        double ux = dx / len, uy = dy / len;
        double headLen = Math.Max(10, Width * 3.5), headW = headLen * 0.62;
        var brush = new SolidColorBrush(Color);
        var pen = new Pen(brush, Width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var lineEnd = new Point(To.X - ux * headLen * 0.5, To.Y - uy * headLen * 0.5);
        dc.DrawLine(pen, From, lineEnd);
        var baseCenter = new Point(To.X - ux * headLen, To.Y - uy * headLen);
        var left = new Point(baseCenter.X - uy * headW / 2, baseCenter.Y + ux * headW / 2);
        var right = new Point(baseCenter.X + uy * headW / 2, baseCenter.Y - ux * headW / 2);
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(To, true, true);
            ctx.LineTo(left, true, false);
            ctx.LineTo(right, true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(brush, null, geo);
    }
    public override bool HitTest(Point p) => DistanceToSegment(p, From, To) <= Width / 2 + 5;
}

public sealed class LineAnnotation : Annotation
{
    public Point From { get; }
    public Point To { get; }
    public Color Color { get; }
    public double Width { get; }
    public LineAnnotation(Point from, Point to, Color color, double width) { From = from; To = to; Color = color; Width = width; }
    public override void Render(DrawingContext dc)
    {
        var pen = new Pen(new SolidColorBrush(Color), Width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(pen, From, To);
    }
    public override bool HitTest(Point p) => DistanceToSegment(p, From, To) <= Width / 2 + 5;
}

public sealed class PenAnnotation : Annotation
{
    public IReadOnlyList<Point> Points { get; }
    public Color Color { get; }
    public double Width { get; }
    public byte Alpha { get; }
    public PenAnnotation(IReadOnlyList<Point> points, Color color, double width, byte alpha = 255)
    { Points = points; Color = color; Width = width; Alpha = alpha; }
    public override void Render(DrawingContext dc)
    {
        var c = Color.FromArgb(Alpha, Color.R, Color.G, Color.B);
        var brush = new SolidColorBrush(c);
        if (Points.Count == 1)
        { dc.DrawEllipse(brush, null, Points[0], Width / 2, Width / 2); return; }
        var pen = new Pen(brush, Width)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(Points[0], false, false);
            ctx.PolyLineTo(Points.Skip(1).ToArray(), true, true);
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }
    public override bool HitTest(Point p)
    {
        for (int i = 0; i + 1 < Points.Count; i++)
            if (DistanceToSegment(p, Points[i], Points[i + 1]) <= Width / 2 + 4) return true;
        return Points.Count == 1 && (p - Points[0]).Length <= Width / 2 + 4;
    }
}

public sealed class TextAnnotation : Annotation
{
    public Point Position { get; }
    public string Text { get; }
    public Color Color { get; }
    public double FontSize { get; }   // 物理像素
    public string Family { get; }
    public TextAnnotation(Point position, string text, Color color, double fontSize, string family = "Microsoft YaHei UI")
    { Position = position; Text = text; Color = color; FontSize = fontSize; Family = family; }
    private FormattedText Build() => new(Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(new FontFamily(Family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
        FontSize, new SolidColorBrush(Color), 1.0);
    public override void Render(DrawingContext dc) => dc.DrawText(Build(), Position);
    public override bool HitTest(Point p)
    {
        var ft = Build();
        return new Rect(Position.X, Position.Y, ft.Width, ft.Height).Contains(p);
    }
}

public sealed class NumberAnnotation : Annotation
{
    public Point Center { get; }
    public int Number { get; }
    public Color Color { get; }
    public double Radius { get; }   // 物理像素
    public NumberAnnotation(Point center, int number, Color color, double radius)
    { Center = center; Number = number; Color = color; Radius = radius; }
    public override void Render(DrawingContext dc)
    {
        var brush = new SolidColorBrush(Color);
        dc.DrawEllipse(brush, null, Center, Radius, Radius);
        var ft = new FormattedText(Number.ToString(), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            Radius * 1.15, Brushes.White, 1.0);
        dc.DrawText(ft, new Point(Center.X - ft.Width / 2, Center.Y - ft.Height / 2));
    }
    public override bool HitTest(Point p) => (p - Center).Length <= Radius + 3;
}

/// <summary>马赛克/模糊：创建时对冻结底图做像素级处理，渲染即贴图。</summary>
public sealed class EffectAnnotation : Annotation
{
    public Int32Rect Bounds { get; }
    public BitmapSource Effect { get; }
    public bool IsBlur { get; }
    private EffectAnnotation(Int32Rect bounds, BitmapSource effect, bool isBlur)
    { Bounds = bounds; Effect = effect; IsBlur = isBlur; }

    public static EffectAnnotation Create(Int32Rect boundsVirtual, BitmapSource frozen, Int32Rect virtualOrigin,
        double dpi, bool blur)
    {
        var rel = new Int32Rect(boundsVirtual.X - virtualOrigin.X, boundsVirtual.Y - virtualOrigin.Y,
            boundsVirtual.Width, boundsVirtual.Height);
        var crop = new CroppedBitmap(frozen, rel);
        int w = rel.Width, h = rel.Height;
        var bytes = new byte[w * h * 4];
        crop.CopyPixels(bytes, w * 4, 0);
        if (blur) ImageEffects.BoxBlur(bytes, w, h, Math.Max(2, (int)(6 * dpi)));
        else ImageEffects.Pixelate(bytes, w, h, Math.Max(4, (int)(10 * dpi)));
        var img = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bytes, w * 4);
        img.Freeze();
        return new EffectAnnotation(boundsVirtual, img, blur);
    }

    public override void Render(DrawingContext dc) =>
        dc.DrawImage(Effect, new Rect(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height));
    public override bool HitTest(Point p) =>
        new Rect(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height).Contains(p);
}

/// <summary>马赛克/模糊拖拽过程中的虚线预览框。</summary>
public sealed class OutlineAnnotation : Annotation
{
    public Int32Rect Bounds { get; }
    public OutlineAnnotation(Int32Rect bounds) { Bounds = bounds; }
    public override void Render(DrawingContext dc)
    {
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)), 1.5) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };
        dc.DrawRectangle(null, pen, new Rect(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height));
    }
    public override bool HitTest(Point p) => false;
}
