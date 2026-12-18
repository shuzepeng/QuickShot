using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using QuickShot.Core;
using QuickShot.Native;
using static QuickShot.Native.NativeMethods;

namespace QuickShot.Editor;

public partial class OverlayWindow : Window
{
    // 冻结静态画刷：避免每次刷新新建实例触发按钮逐帧重绘（闪烁）
    private static readonly Brush ToolCheckedBrush = CreateCheckedBrush();
    private static Brush CreateCheckedBrush()
    {
        var b = new SolidColorBrush(Color.FromArgb(0x55, 0x2B, 0x7F, 0xFF));
        b.Freeze();
        return b;
    }

    private readonly CaptureSession _s;
    public MonitorInfo Monitor { get; }
    private double _dpi;
    private readonly Rectangle[] _handles = new Rectangle[8];
    private bool _dragging;
    private int _lastAnnCount = -1;
    private Annotation? _lastDraft;
    private bool _gripDragging;
    private Point _gripStart, _gripOrig;
    private Point? _manualToolbarPos;
    private Int32Rect _lastSelForToolbar;
    private bool _hasLastState;
    private (Int32Rect sel, bool has, EditorTool tool, int ann, Annotation? draft, WindowInfo? hover,
        bool drag, bool undo, bool redo, Color color, double sw, double fs, SessionMode mode, bool edit, double dpi) _lastState;
    private TextBox? _editBox;
    private Point _editPhysical;

    public OverlayWindow(CaptureSession s, MonitorInfo m)
    {
        InitializeComponent();
        _s = s; Monitor = m; _dpi = m.Scale;
        Width = m.Width / _dpi; Height = m.Height / _dpi;
        Root.Width = Width; Root.Height = Height;
        var rel = new Int32Rect(m.X - s.Virtual.X, m.Y - s.Virtual.Y, m.Width, m.Height);
        BaseImage.Source = new CroppedBitmap(s.Frozen, rel);
        AnnLayer.Session = s; AnnLayer.Monitor = m;

        for (int i = 0; i < 8; i++)
        {
            var h = new Rectangle
            {
                Width = 7, Height = 7, Fill = Brushes.White,
                Stroke = new SolidColorBrush(Color.FromRgb(0x2B, 0x7F, 0xFF)), StrokeThickness = 1,
            };
            _handles[i] = h;
            HandleCanvas.Children.Add(h);
        }
        _s.Changed += Refresh;
        _s.TextEditRequested += OnTextEditRequested;
        // 布局完成后按实际尺寸重锚定（不依赖 Measure/DesiredSize）
        Toolbar.LayoutUpdated += (_, _) => PositionToolbar();
        ScrollHint.LayoutUpdated += (_, _) => PositionToolbar();
        Root.MouseMove += OnMouseMove;
        Root.MouseLeftButtonDown += OnMouseDown;
        Root.MouseLeftButtonUp += OnMouseUp;
        Root.MouseRightButtonUp += OnRightUp;
        KeyDown += OnKeyDown;
        SourceInitialized += (_, _) => PositionWindow();
        DpiChanged += (_, e) => { _dpi = e.NewDpi.DpiScaleX; ResizeToMonitor(); PositionWindow(); Refresh(); };
        Closed += (_, _) =>
        {
            _s.Changed -= Refresh;
            _s.TextEditRequested -= OnTextEditRequested;
        };
        Refresh();
    }

    private void ResizeToMonitor()
    {
        Width = Monitor.Width / _dpi; Height = Monitor.Height / _dpi;
        Root.Width = Width; Root.Height = Height;
    }

    private void PositionWindow()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        SetWindowPos(hwnd, IntPtr.Zero, Monitor.X, Monitor.Y, Monitor.Width, Monitor.Height, 0x0040 | 0x0010);
    }

    private Point ToPhys(Point dip) => new(Monitor.X + dip.X * _dpi, Monitor.Y + dip.Y * _dpi);
    private Rect ToDip(Int32Rect r) => new((r.X - Monitor.X) / _dpi, (r.Y - Monitor.Y) / _dpi, r.Width / _dpi, r.Height / _dpi);
    private bool CursorHere => _s.MonitorAt(_s.Cursor) == Monitor;

    // ---------- 刷新 ----------

    private void Refresh()
    {
        RefreshLoupe(); // 放大镜需跟随鼠标空移，不受状态守卫限制
        // 状态未变化（仅鼠标空移）时直接返回：避免逐帧 Measure/布局/重绘引起闪烁
        var state = (_s.Selection, _s.HasSelection, _s.Tool, _s.Annotations.Count, _s.Draft, _s.HoverWindow,
            _s.IsDragging, _s.CanUndo, _s.CanRedo, _s.Color, _s.StrokeWidth, _s.FontSize, _s.Mode,
            _editBox != null, _dpi);
        if (_hasLastState && state.Equals(_lastState)) return;
        _lastState = state;
        _hasLastState = true;
        double cw = Root.Width, ch = Root.Height;
        bool sel = _s.HasSelection;
        var selDip = sel ? ToDip(_s.Selection) : new Rect();
        var clip = sel ? Rect.Intersect(selDip, new Rect(0, 0, cw, ch)) : new Rect();

        if (sel && clip.Width > 0 && clip.Height > 0)
        {
            SetRect(DimTop, 0, 0, cw, Math.Max(0, clip.Y));
            SetRect(DimBottom, 0, clip.Bottom, cw, Math.Max(0, ch - clip.Bottom));
            SetRect(DimLeft, 0, clip.Y, Math.Max(0, clip.X), clip.Height);
            SetRect(DimRight, clip.Right, clip.Y, Math.Max(0, cw - clip.Right), clip.Height);
        }
        else
        {
            SetRect(DimTop, 0, 0, cw, ch);
            SetRect(DimBottom, 0, 0, 0, 0); SetRect(DimLeft, 0, 0, 0, 0); SetRect(DimRight, 0, 0, 0, 0);
        }

        SelBorder.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
        if (sel)
        {
            SelBorder.Margin = new Thickness(selDip.X, selDip.Y, 0, 0);
            SelBorder.Width = Math.Max(0, selDip.Width); SelBorder.Height = Math.Max(0, selDip.Height);
        }
        bool showHandles = sel && _s.Tool == EditorTool.None;
        HandleCanvas.Visibility = showHandles ? Visibility.Visible : Visibility.Collapsed;
        if (showHandles)
        {
            var pts = CaptureSession.HandlePoints(_s.Selection);
            for (int i = 0; i < 8; i++)
            {
                double x = (pts[i].X - Monitor.X) / _dpi, y = (pts[i].Y - Monitor.Y) / _dpi;
                bool inside = x >= -4 && x <= cw + 4 && y >= -4 && y <= ch + 4;
                _handles[i].Visibility = inside ? Visibility.Visible : Visibility.Collapsed;
                Canvas.SetLeft(_handles[i], x - 3.5); Canvas.SetTop(_handles[i], y - 3.5);
            }
        }

        SizeLabel.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
        if (sel)
        {
            SizeText.Text = $"{_s.Selection.Width} × {_s.Selection.Height}";
            double lx = Math.Clamp(selDip.X, 0, Math.Max(0, cw - 90));
            double ly = selDip.Y - 26;
            if (ly < 0) ly = Math.Min(selDip.Y + 4, ch - 24);
            SizeLabel.Margin = new Thickness(lx, ly, 0, 0);
        }

        if (_s.HoverWindow != null && _s.Tool == EditorTool.None && !sel)
        {
            var hr = ToDip(_s.HoverWindow.Bounds);
            HoverRect.Visibility = Visibility.Visible;
            HoverRect.Margin = new Thickness(hr.X, hr.Y, 0, 0);
            HoverRect.Width = hr.Width; HoverRect.Height = hr.Height;
        }
        else HoverRect.Visibility = Visibility.Collapsed;

        // 标注/草稿未变化时不重绘标注层，减少逐帧重绘引起的闪烁
        if (_s.Annotations.Count != _lastAnnCount || !ReferenceEquals(_s.Draft, _lastDraft))
        {
            _lastAnnCount = _s.Annotations.Count;
            _lastDraft = _s.Draft;
            AnnLayer.InvalidateVisual();
        }
        RefreshToolbar(selDip, cw, ch);
    }

    private static void SetRect(Rectangle r, double x, double y, double w, double h)
    {
        Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
        r.Width = Math.Max(0, w); r.Height = Math.Max(0, h);
    }

    private void RefreshLoupe()
    {
        bool show = _s.Mode == SessionMode.Normal && _s.Tool == EditorTool.None && CursorHere &&
                    (_s.IsDragging || !_s.HasSelection) && _editBox == null;
        Loupe.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        var c = _s.Cursor;
        int half = LoupeControl.SampleSize / 2;
        int sx = (int)Math.Clamp(c.X - half, VirtualOrMin().X, VirtualOrMin().X + VirtualOrMin().Width - LoupeControl.SampleSize);
        int sy = (int)Math.Clamp(c.Y - half, VirtualOrMin().Y, VirtualOrMin().Y + VirtualOrMin().Height - LoupeControl.SampleSize);
        var rel = new Int32Rect(sx - _s.Virtual.X, sy - _s.Virtual.Y, LoupeControl.SampleSize, LoupeControl.SampleSize);
        var sample = new CroppedBitmap(_s.Frozen, rel);
        string extra = _s.HasSelection
            ? $"{_s.Selection.Width} × {_s.Selection.Height}  ·  C 复制颜色"
            : "拖拽选区 / 单击选窗口 / C 复制颜色";
        Loupe.Update(sample, c, extra);
        double px = (c.X - Monitor.X) / _dpi, py = (c.Y - Monitor.Y) / _dpi;
        double left = px + 18, top = py + 18;
        if (left + Loupe.Width > Root.Width - 4) left = px - Loupe.Width - 18;
        if (top + 220 > Root.Height - 4) top = py - 220 - 18;
        Loupe.Margin = new Thickness(Math.Max(4, left), Math.Max(4, top), 0, 0);
    }

    private Int32Rect VirtualOrMin() => _s.Virtual;

    private void RefreshToolbar(Rect selDip, double cw, double ch)
    {
        if (_s.Selection != _lastSelForToolbar) { _manualToolbarPos = null; _lastSelForToolbar = _s.Selection; }
        bool centerHere = _s.HasSelection &&
            _s.MonitorAt(new Point(_s.Selection.X + _s.Selection.Width / 2.0, _s.Selection.Y + _s.Selection.Height / 2.0)) == Monitor;
        bool normal = _s.Mode == SessionMode.Normal;
        // 拖拽过程中隐藏工具栏，松手后再出现（避免跟随选区逐帧重排造成闪烁）
        bool idle = !_s.IsDragging;
        Toolbar.Visibility = normal && centerHere && idle && _editBox == null ? Visibility.Visible : Visibility.Collapsed;
        ScrollHint.Visibility = !normal && centerHere && idle ? Visibility.Visible : Visibility.Collapsed;
        PositionToolbar();

        foreach (var child in ToolbarPanel.Children)
        {
            if (child is Button b && b.Tag is string tag && Enum.TryParse<EditorTool>(tag, out var tool))
            {
                var want = tool == _s.Tool && _s.Tool != EditorTool.None ? ToolCheckedBrush : Brushes.Transparent;
                if (!ReferenceEquals(b.Background, want)) b.Background = want;
            }
        }
        UndoBtn.IsEnabled = _s.CanUndo;
        RedoBtn.IsEnabled = _s.CanRedo;
    }

    /// <summary>以实际渲染尺寸 + 选区锚定工具栏（Canvas 坐标），不依赖 Measure/DesiredSize，杜绝期望尺寸漂移。</summary>
    private void PositionToolbar()
    {
        if (!_s.HasSelection) return;
        double cw = Root.Width, ch = Root.Height;
        var selDip = ToDip(_s.Selection);
        if (Toolbar.Visibility == Visibility.Visible)
        {
            double w = Toolbar.ActualWidth, h = Toolbar.ActualHeight;
            if (w > 0 && h > 0)
            {
                double left, top;
                if (_manualToolbarPos is Point mp)
                {
                    left = Math.Clamp(mp.X, 0, Math.Max(0, cw - w));
                    top = Math.Clamp(mp.Y, 0, Math.Max(0, ch - h));
                }
                else
                {
                    // 对齐 QQ/微信：贴选区右下角；下方不足翻上方，再不足收入选区内底部
                    left = Math.Clamp(selDip.Right - w, 4, Math.Max(4, cw - w - 4));
                    top = selDip.Bottom + 8;
                    if (top + h > ch - 4) top = selDip.Y - h - 8;
                    if (top < 4) top = Math.Max(4, selDip.Bottom - h - 8);
                }
                Canvas.SetLeft(Toolbar, left); Canvas.SetTop(Toolbar, top);
            }
        }
        if (ScrollHint.Visibility == Visibility.Visible)
        {
            double w = ScrollHint.ActualWidth, h = ScrollHint.ActualHeight;
            if (w > 0 && h > 0)
            {
                double left = Math.Clamp(selDip.Right - w, 4, Math.Max(4, cw - w - 4));
                double top = selDip.Bottom + 8;
                if (top + h > ch - 4) top = Math.Max(4, selDip.Y - h - 8);
                Canvas.SetLeft(ScrollHint, left); Canvas.SetTop(ScrollHint, top);
            }
        }
    }

    // ---------- 鼠标 ----------

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_editBox != null) return;
        var p = ToPhys(e.GetPosition(Root));
        _s.PointerMove(p, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        UpdateCursor(p);
    }

    private void UpdateCursor(Point p)
    {
        if (_s.Tool != EditorTool.None) { Cursor = Cursors.Cross; return; }
        if (_s.HasSelection)
        {
            int h = _s.HitHandle(p);
            Cursor = h switch
            {
                0 or 4 => Cursors.SizeNWSE,
                2 or 6 => Cursors.SizeNESW,
                1 or 5 => Cursors.SizeNS,
                3 or 7 => Cursors.SizeWE,
                _ => new Rect(_s.Selection.X, _s.Selection.Y, _s.Selection.Width, _s.Selection.Height).Contains(p)
                    ? Cursors.SizeAll : Cursors.Cross,
            };
        }
        else Cursor = Cursors.Cross;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_editBox != null) return;
        var p = ToPhys(e.GetPosition(Root));
        if (e.ClickCount == 2 && _s.HasSelection && _s.Tool == EditorTool.None &&
            new Rect(_s.Selection.X, _s.Selection.Y, _s.Selection.Width, _s.Selection.Height).Contains(p))
        {
            _s.Commit(_s.Mode == SessionMode.ScrollSelect ? "scroll" : "default");
            e.Handled = true;
            return;
        }
        _dragging = true;
        Root.CaptureMouse();
        _s.PointerDown(p, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        e.Handled = true;
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        Root.ReleaseMouseCapture();
        _s.PointerUp(ToPhys(e.GetPosition(Root)), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        e.Handled = true;
    }

    private void OnRightUp(object sender, MouseButtonEventArgs e)
    {
        if (_editBox != null) return;
        var p = ToPhys(e.GetPosition(Root));
        if (!_s.DeleteAt(p)) _s.Commit("cancel");
        e.Handled = true;
    }

    // ---------- 键盘 ----------

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (_editBox != null) return;
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var key = e.Key;
        switch (key)
        {
            case Key.Escape:
                if (_s.Tool != EditorTool.None) _s.SetTool(EditorTool.None);
                else _s.Commit("cancel");
                e.Handled = true; return;
            case Key.Enter:
                if (_s.HasSelection) _s.Commit(_s.Mode == SessionMode.ScrollSelect ? "scroll" : "default");
                e.Handled = true; return;
            case Key.Left: _s.Nudge(-1, 0, shift); e.Handled = true; return;
            case Key.Right: _s.Nudge(1, 0, shift); e.Handled = true; return;
            case Key.Up: _s.Nudge(0, -1, shift); e.Handled = true; return;
            case Key.Down: _s.Nudge(0, 1, shift); e.Handled = true; return;
        }
        if (ctrl)
        {
            switch (key)
            {
                case Key.C: _s.Commit("copy"); e.Handled = true; return;
                case Key.S: _s.Commit("save"); e.Handled = true; return;
                case Key.Z: if (shift) _s.Redo(); else _s.Undo(); e.Handled = true; return;
                case Key.Y: _s.Redo(); e.Handled = true; return;
                case Key.A: _s.SelectAllOn(Monitor); e.Handled = true; return;
            }
            return;
        }
        var tool = key switch
        {
            Key.R => EditorTool.Rect,
            Key.E => EditorTool.Ellipse,
            Key.A => EditorTool.Arrow,
            Key.L => EditorTool.Line,
            Key.P => EditorTool.Pen,
            Key.H => EditorTool.Highlighter,
            Key.T => EditorTool.Text,
            Key.N => EditorTool.Number,
            Key.M => EditorTool.Mosaic,
            Key.B => EditorTool.Blur,
            _ => EditorTool.None,
        };
        if (tool != EditorTool.None) { _s.SetTool(tool); e.Handled = true; return; }
        if (key == Key.C && Loupe.Visibility == Visibility.Visible)
        {
            var c = _s.Cursor;
            var rel = new Int32Rect((int)c.X - _s.Virtual.X, (int)c.Y - _s.Virtual.Y, 1, 1);
            var px = new byte[4];
            try
            {
                new CroppedBitmap(_s.Frozen, rel).CopyPixels(px, 4, 0);
                ClipboardHelper.SetText($"#{px[2]:X2}{px[1]:X2}{px[0]:X2}");
            }
            catch { /* 越界忽略 */ }
            e.Handled = true;
        }
    }

    // ---------- 工具栏事件 ----------

    private void Tool_Click(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).Tag is string tag && Enum.TryParse<EditorTool>(tag, out var t))
            _s.SetTool(t == _s.Tool ? EditorTool.None : t);
    }

    private void Color_Click(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).Tag is string hex)
        {
            _s.Color = (Color)ColorConverter.ConvertFromString(hex);
            Refresh();
        }
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => _s.Undo();

    // ---------- 工具栏拖拽把手 ----------
    private void Grip_Down(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _gripDragging = true;
        _gripStart = e.GetPosition(ToolbarCanvas);
        _gripOrig = new Point(Canvas.GetLeft(Toolbar), Canvas.GetTop(Toolbar));
        DragGrip.CaptureMouse();
    }

    private void Grip_Move(object sender, MouseEventArgs e)
    {
        if (!_gripDragging) return;
        e.Handled = true;
        var p = e.GetPosition(ToolbarCanvas);
        double nx = _gripOrig.X + (p.X - _gripStart.X);
        double ny = _gripOrig.Y + (p.Y - _gripStart.Y);
        nx = Math.Clamp(nx, 0, Math.Max(0, Root.Width - Toolbar.ActualWidth));
        ny = Math.Clamp(ny, 0, Math.Max(0, Root.Height - Toolbar.ActualHeight));
        Canvas.SetLeft(Toolbar, nx); Canvas.SetTop(Toolbar, ny);
        _manualToolbarPos = new Point(nx, ny);
    }

    private void Grip_Up(object sender, MouseButtonEventArgs e)
    {
        if (!_gripDragging) return;
        _gripDragging = false;
        DragGrip.ReleaseMouseCapture();
        e.Handled = true;
    }
    private void Redo_Click(object sender, RoutedEventArgs e) => _s.Redo();
    private void Pin_Click(object sender, RoutedEventArgs e) => _s.Commit("pin");
    private void Scroll_Click(object sender, RoutedEventArgs e) => _s.Commit("scroll");
    private void Ocr_Click(object sender, RoutedEventArgs e) => _s.Commit("ocr");
    private void Save_Click(object sender, RoutedEventArgs e) => _s.Commit("save");
    private void Copy_Click(object sender, RoutedEventArgs e) => _s.Commit("copy");
    private void Cancel_Click(object sender, RoutedEventArgs e) => _s.Commit("cancel");

    // ---------- 文字输入 ----------

    private void OnTextEditRequested(Point physical)
    {
        if (_editBox != null) CommitEdit();
        _editPhysical = physical;
        double x = (physical.X - Monitor.X) / _dpi, y = (physical.Y - Monitor.Y) / _dpi;
        _editBox = new TextBox
        {
            FontSize = _s.FontSize,
            Foreground = new SolidColorBrush(_s.Color),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CaretBrush = Brushes.White,
            AcceptsReturn = true,
            MinWidth = 60,
            Padding = new Thickness(0),
            FocusVisualStyle = null,
        };
        Canvas.SetLeft(_editBox, x); Canvas.SetTop(_editBox, y);
        EditCanvas.Children.Add(_editBox);
        _editBox.KeyDown += EditKeyDown;
        _editBox.LostFocus += EditLostFocus;
        _editBox.Focus();
        Refresh();
    }

    private void EditKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        { CommitEdit(); e.Handled = true; }
        else if (e.Key == Key.Escape) { CancelEdit(); e.Handled = true; }
    }

    private void EditLostFocus(object sender, RoutedEventArgs e) => CommitEdit();

    private void CommitEdit()
    {
        if (_editBox == null) return;
        var text = _editBox.Text;
        RemoveEditBox();
        if (!string.IsNullOrWhiteSpace(text))
            _s.AddAnnotation(new TextAnnotation(_editPhysical, text, _s.Color, _s.FontSize * _dpi));
        Focus();
    }

    private void CancelEdit()
    {
        if (_editBox == null) return;
        RemoveEditBox();
        Focus();
    }

    private void RemoveEditBox()
    {
        if (_editBox == null) return;
        _editBox.KeyDown -= EditKeyDown;
        _editBox.LostFocus -= EditLostFocus;
        EditCanvas.Children.Remove(_editBox);
        _editBox = null;
        Refresh();
    }
}
