using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickShot.Core;
using QuickShot.Native;

namespace QuickShot.Editor;

public enum EditorTool { None, Rect, Ellipse, Arrow, Line, Pen, Highlighter, Text, Number, Mosaic, Blur }
public enum SessionMode { Normal, ScrollSelect }

/// <summary>一次截图会话的共享状态：选区、工具、标注、撤销重做。坐标一律物理像素。</summary>
public sealed class CaptureSession
{
    public BitmapSource Frozen { get; }
    public IReadOnlyList<MonitorInfo> Monitors { get; }
    public Int32Rect Virtual { get; }
    public SessionMode Mode { get; }
    public IReadOnlyList<WindowInfo> Windows { get; }

    public Int32Rect Selection { get; private set; }
    public bool HasSelection { get; private set; }
    public EditorTool Tool { get; private set; } = EditorTool.None;
    public Color Color { get; set; } = Color.FromRgb(0xFF, 0x3B, 0x30);
    public double StrokeWidth { get; set; } = 3;    // 逻辑像素
    public double FontSize { get; set; } = 18;      // 逻辑像素
    public List<Annotation> Annotations { get; private set; } = new();
    public Annotation? Draft { get; private set; }
    public WindowInfo? HoverWindow { get; private set; }
    public Point Cursor { get; private set; }
    public bool IsDragging => _dragKind != DragKind.None;

    private readonly SnapshotStack<List<Annotation>> _stack = new();
    private enum DragKind { None, NewSelection, Move, Resize, Draw }
    private DragKind _dragKind;
    private int _resizeHandle = -1;
    private Point _dragStart;
    private Int32Rect _origSelection;
    private List<Point> _penPoints = new();

    public event Action? Changed;
    public event Action<string>? Finished;
    public event Action<Point>? TextEditRequested;

    public CaptureSession(BitmapSource frozen, IReadOnlyList<MonitorInfo> monitors, Int32Rect virtualBounds, SessionMode mode)
    {
        Frozen = frozen; Monitors = monitors; Virtual = virtualBounds; Mode = mode;
        uint pid = (uint)Environment.ProcessId;
        Windows = WindowDetector.GetWindows(virtualBounds, pid);
        _stack.Reset(new List<Annotation>());
        Cursor = new Point(virtualBounds.X + virtualBounds.Width / 2, virtualBounds.Y + virtualBounds.Height / 2);
    }

    public double DpiAt(Point p)
    {
        foreach (var m in Monitors)
            if (p.X >= m.X && p.X < m.X + m.Width && p.Y >= m.Y && p.Y < m.Y + m.Height) return m.Scale;
        return Monitors.Count > 0 ? Monitors[0].Scale : 1.0;
    }

    public MonitorInfo? MonitorAt(Point p)
    {
        foreach (var m in Monitors)
            if (p.X >= m.X && p.X < m.X + m.Width && p.Y >= m.Y && p.Y < m.Y + m.Height) return m;
        return null;
    }

    // ---------- 指针 ----------

    public void PointerDown(Point p, bool shift)
    {
        Cursor = p;
        if (Tool == EditorTool.Text) { TextEditRequested?.Invoke(p); return; }
        if (Tool == EditorTool.Number)
        {
            AddAnnotation(new NumberAnnotation(p, NextNumber(), Color, 12 * DpiAt(p)));
            return;
        }
        _dragStart = p; _origSelection = Selection;
        if (Tool != EditorTool.None)
        {
            _dragKind = DragKind.Draw;
            _penPoints = new List<Point> { p };
            Draft = null;
        }
        else if (HasSelection && HitHandle(p) is int h && h >= 0)
        { _dragKind = DragKind.Resize; _resizeHandle = h; }
        else if (HasSelection && Contains(Selection, p))
        { _dragKind = DragKind.Move; HoverWindow = null; }
        else
        { _dragKind = DragKind.NewSelection; HasSelection = false; }
        Changed?.Invoke();
    }

    public void PointerMove(Point p, bool shift)
    {
        Cursor = p;
        switch (_dragKind)
        {
            case DragKind.NewSelection:
                Selection = NormalizeRect(_dragStart, p, shift);
                HasSelection = true;
                HoverWindow = null; // 一旦拖动即放弃窗口吸附
                break;
            case DragKind.Move:
            {
                int dx = (int)(p.X - _dragStart.X), dy = (int)(p.Y - _dragStart.Y);
                int x = Math.Clamp(_origSelection.X + dx, Virtual.X, Virtual.X + Virtual.Width - _origSelection.Width);
                int y = Math.Clamp(_origSelection.Y + dy, Virtual.Y, Virtual.Y + Virtual.Height - _origSelection.Height);
                Selection = new Int32Rect(x, y, _origSelection.Width, _origSelection.Height);
                break;
            }
            case DragKind.Resize:
                Selection = ResizeByHandle(_origSelection, _resizeHandle, p, shift);
                break;
            case DragKind.Draw:
                UpdateDraft(p, shift);
                break;
            default:
                HoverWindow = Tool == EditorTool.None && !HasSelection
                    ? WindowDetector.WindowAt(p, Windows) : null;
                break;
        }
        Changed?.Invoke();
    }

    public void PointerUp(Point p, bool shift)
    {
        var kind = _dragKind;
        _dragKind = DragKind.None;
        Cursor = p;
        if (kind == DragKind.NewSelection)
        {
            if (Selection.Width < 4 || Selection.Height < 4)
            {
                if (HoverWindow != null)
                {
                    Selection = ScreenCapture.Intersect(HoverWindow.Bounds, Virtual);
                    HasSelection = Selection.Width > 0;
                }
                else HasSelection = false;
            }
            Draft = null;
        }
        else if (kind == DragKind.Draw)
        {
            FinalizeDraft(p, shift);
            Draft = null;
        }
        Changed?.Invoke();
    }

    private void UpdateDraft(Point p, bool shift)
    {
        double dpi = DpiAt(p);
        double w = StrokeWidth * dpi;
        switch (Tool)
        {
            case EditorTool.Rect:
                Draft = new RectAnnotation(NormalizeRect(_dragStart, p, shift), Color, w); break;
            case EditorTool.Ellipse:
                Draft = new EllipseAnnotation(NormalizeRect(_dragStart, p, shift), Color, w); break;
            case EditorTool.Arrow:
                Draft = new ArrowAnnotation(_dragStart, shift ? ConstrainAxis(_dragStart, p) : p, Color, w); break;
            case EditorTool.Line:
                Draft = new LineAnnotation(_dragStart, shift ? ConstrainAxis(_dragStart, p) : p, Color, w); break;
            case EditorTool.Pen:
            case EditorTool.Highlighter:
                if ((_penPoints[^1] - p).Length > 1.5) _penPoints.Add(p);
                Draft = Tool == EditorTool.Pen
                    ? new PenAnnotation(_penPoints.ToList(), Color, w)
                    : new PenAnnotation(_penPoints.ToList(), Color, 16 * dpi, 0x66);
                break;
            case EditorTool.Mosaic:
            case EditorTool.Blur:
                Draft = new OutlineAnnotation(NormalizeRect(_dragStart, p, false)); break;
        }
    }

    private void FinalizeDraft(Point p, bool shift)
    {
        double dpi = DpiAt(p);
        double w = StrokeWidth * dpi;
        Annotation? a = null;
        switch (Tool)
        {
            case EditorTool.Rect:
            case EditorTool.Ellipse:
            {
                var r = NormalizeRect(_dragStart, p, shift);
                if (r.Width >= 3 && r.Height >= 3)
                    a = Tool == EditorTool.Rect ? new RectAnnotation(r, Color, w) : new EllipseAnnotation(r, Color, w);
                break;
            }
            case EditorTool.Arrow:
            case EditorTool.Line:
            {
                var to = shift ? ConstrainAxis(_dragStart, p) : p;
                if ((to - _dragStart).Length >= 3)
                    a = Tool == EditorTool.Arrow ? new ArrowAnnotation(_dragStart, to, Color, w) : new LineAnnotation(_dragStart, to, Color, w);
                break;
            }
            case EditorTool.Pen:
                if (_penPoints.Count >= 2) a = new PenAnnotation(_penPoints.ToList(), Color, w);
                break;
            case EditorTool.Highlighter:
                if (_penPoints.Count >= 2) a = new PenAnnotation(_penPoints.ToList(), Color, 16 * dpi, 0x66);
                break;
            case EditorTool.Mosaic:
            case EditorTool.Blur:
            {
                var r = NormalizeRect(_dragStart, p, false);
                if (r.Width >= 4 && r.Height >= 4)
                    a = EffectAnnotation.Create(r, Frozen, Virtual, dpi, Tool == EditorTool.Blur);
                break;
            }
        }
        if (a != null) AddAnnotation(a);
    }

    // ---------- 键盘 ----------

    public void EnsureSelection()
    {
        if (HasSelection) return;
        var m = MonitorAt(Cursor) ?? Monitors[0];
        int w = Math.Min(480, m.Width), h = Math.Min(320, m.Height);
        Selection = new Int32Rect(m.X + (m.Width - w) / 2, m.Y + (m.Height - h) / 2, w, h);
        HasSelection = true;
    }

    public void Nudge(int dx, int dy, bool resize)
    {
        EnsureSelection();
        var s = Selection;
        if (resize)
        {
            int w = Math.Max(8, s.Width + dx), h = Math.Max(8, s.Height + dy);
            w = Math.Min(w, Virtual.X + Virtual.Width - s.X);
            h = Math.Min(h, Virtual.Y + Virtual.Height - s.Y);
            Selection = new Int32Rect(s.X, s.Y, w, h);
        }
        else
        {
            int x = Math.Clamp(s.X + dx, Virtual.X, Virtual.X + Virtual.Width - s.Width);
            int y = Math.Clamp(s.Y + dy, Virtual.Y, Virtual.Y + Virtual.Height - s.Height);
            Selection = new Int32Rect(x, y, s.Width, s.Height);
        }
        Changed?.Invoke();
    }

    public void SelectAllOn(MonitorInfo m)
    {
        Selection = m.PhysicalBounds; HasSelection = true; HoverWindow = null;
        Changed?.Invoke();
    }

    public void SetTool(EditorTool t) { Tool = t; Draft = null; Changed?.Invoke(); }

    // ---------- 标注与撤销 ----------

    public int NextNumber() => Annotations.OfType<NumberAnnotation>().Count() + 1;

    public void AddAnnotation(Annotation a)
    {
        var next = new List<Annotation>(Annotations) { a };
        Annotations = next;
        _stack.Push(next);
        Changed?.Invoke();
    }

    public bool DeleteAt(Point p)
    {
        for (int i = Annotations.Count - 1; i >= 0; i--)
        {
            if (!Annotations[i].HitTest(p)) continue;
            var next = new List<Annotation>(Annotations);
            next.RemoveAt(i);
            Annotations = next;
            _stack.Push(next);
            Changed?.Invoke();
            return true;
        }
        return false;
    }

    public void Undo() { var s = _stack.Undo(); if (s != null) { Annotations = s; Changed?.Invoke(); } }
    public void Redo() { var s = _stack.Redo(); if (s != null) { Annotations = s; Changed?.Invoke(); } }
    public bool CanUndo => _stack.CanUndo;
    public bool CanRedo => _stack.CanRedo;

    public void Commit(string action) => Finished?.Invoke(action);

    // ---------- 输出 ----------

    public BitmapSource RenderComposite()
    {
        var rel = new Int32Rect(Selection.X - Virtual.X, Selection.Y - Virtual.Y, Selection.Width, Selection.Height);
        var crop = new CroppedBitmap(Frozen, rel);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawImage(crop, new Rect(0, 0, Selection.Width, Selection.Height));
            dc.PushTransform(new TranslateTransform(-Selection.X, -Selection.Y));
            foreach (var a in Annotations) a.Render(dc);
            dc.Pop();
        }
        var rtb = new RenderTargetBitmap(Selection.Width, Selection.Height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    // ---------- 几何 ----------

    public int HitHandle(Point p)
    {
        if (!HasSelection) return -1;
        double tol = 7 * DpiAt(p);
        var pts = HandlePoints(Selection);
        for (int i = 0; i < pts.Length; i++)
            if (Math.Abs(p.X - pts[i].X) <= tol && Math.Abs(p.Y - pts[i].Y) <= tol) return i;
        return -1;
    }

    public static Point[] HandlePoints(Int32Rect s)
    {
        double x = s.X, y = s.Y, w = s.Width, h = s.Height;
        return new[]
        {
            new Point(x, y), new Point(x + w / 2, y), new Point(x + w, y),
            new Point(x + w, y + h / 2), new Point(x + w, y + h),
            new Point(x + w / 2, y + h), new Point(x, y + h), new Point(x, y + h / 2),
        };
    }

    private Int32Rect ResizeByHandle(Int32Rect orig, int handle, Point p, bool shift)
    {
        int l = orig.X, t = orig.Y, r = orig.X + orig.Width, b = orig.Y + orig.Height;
        int px = (int)Math.Round(p.X), py = (int)Math.Round(p.Y);
        switch (handle)
        {
            case 0: l = px; t = py; break;
            case 1: t = py; break;
            case 2: r = px; t = py; break;
            case 3: r = px; break;
            case 4: r = px; b = py; break;
            case 5: b = py; break;
            case 6: l = px; b = py; break;
            case 7: l = px; break;
        }
        if (shift && handle is 0 or 2 or 4 or 6)
        {
            int size = Math.Max(Math.Abs(r - l), Math.Abs(b - t));
            if (handle is 0 or 6) l = r - size; else r = l + size;
            if (handle is 0 or 2) t = b - size; else b = t + size;
        }
        int x = Math.Min(l, r), y = Math.Min(t, b);
        int w = Math.Max(1, Math.Abs(r - l)), h = Math.Max(1, Math.Abs(b - t));
        x = Math.Clamp(x, Virtual.X, Virtual.X + Virtual.Width - 1);
        y = Math.Clamp(y, Virtual.Y, Virtual.Y + Virtual.Height - 1);
        w = Math.Min(w, Virtual.X + Virtual.Width - x);
        h = Math.Min(h, Virtual.Y + Virtual.Height - y);
        return new Int32Rect(x, y, w, h);
    }

    public static Int32Rect NormalizeRect(Point a, Point b, bool square)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        if (square)
        {
            double size = Math.Max(Math.Abs(dx), Math.Abs(dy));
            dx = Math.Sign(dx) * size; dy = Math.Sign(dy) * size;
        }
        int x = (int)Math.Round(Math.Min(a.X, a.X + dx));
        int y = (int)Math.Round(Math.Min(a.Y, a.Y + dy));
        int w = Math.Max(1, (int)Math.Round(Math.Abs(dx)));
        int h = Math.Max(1, (int)Math.Round(Math.Abs(dy)));
        return new Int32Rect(x, y, w, h);
    }

    private static Point ConstrainAxis(Point a, Point b) =>
        Math.Abs(b.X - a.X) >= Math.Abs(b.Y - a.Y) ? new Point(b.X, a.Y) : new Point(a.X, b.Y);

    private static bool Contains(Int32Rect r, Point p) =>
        p.X >= r.X && p.X < r.X + r.Width && p.Y >= r.Y && p.Y < r.Y + r.Height;
}
