using System.Windows;
using QuickShot.Native;
using static QuickShot.Native.NativeMethods;

namespace QuickShot.Editor;

/// <summary>管理一次截图会话的所有覆盖层窗口（每显示器一个）。</summary>
public sealed class CaptureController
{
    private readonly List<OverlayWindow> _overlays = new();
    private CaptureSession? _session;
    public event Action<CaptureSession, string>? Finished;
    public bool IsActive => _session != null;

    public void Start(SessionMode mode)
    {
        var monitors = ScreenCapture.GetMonitors();
        var v = ScreenCapture.UnionBounds(monitors);
        var frozen = ScreenCapture.CapturePhysicalRect(v, monitors);
        _session = new CaptureSession(frozen, monitors, v, mode);
        int total = monitors.Count, closed = 0;
        _session.Finished += action =>
        {
            var s = _session!;
            _session = null;
            CloseWindows();
            Finished?.Invoke(s, action);
        };
        foreach (var m in monitors)
        {
            var w = new OverlayWindow(_session, m);
            _overlays.Add(w);
            // 覆盖层被外部关闭（如 Alt+F4）时按取消处理，避免会话状态泄漏
            w.Closed += (_, _) =>
            {
                closed++;
                if (_session != null && closed >= total)
                {
                    var s = _session;
                    _session = null;
                    Finished?.Invoke(s, "cancel");
                }
            };
            w.Show();
        }
        GetCursorPos(out POINT cp);
        var cursor = new Point(cp.X, cp.Y);
        var target = _overlays.FirstOrDefault(o =>
        {
            var b = o.Monitor.PhysicalBounds;
            return cursor.X >= b.X && cursor.X < b.X + b.Width && cursor.Y >= b.Y && cursor.Y < b.Y + b.Height;
        }) ?? _overlays[0];
        target.Activate();
        target.Focus();
    }

    public void Close()
    {
        _session = null;
        CloseWindows();
    }

    private void CloseWindows()
    {
        foreach (var w in _overlays) w.Close();
        _overlays.Clear();
    }
}
