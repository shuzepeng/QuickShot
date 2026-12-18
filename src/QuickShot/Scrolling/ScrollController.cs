using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickShot.Core;
using QuickShot.Native;
using static QuickShot.Native.NativeMethods;

namespace QuickShot.Scrolling;

/// <summary>
/// 滚动长截图：定时向目标窗口投递滚轮 → 截取区域 → 重叠带匹配拼接。
/// 连续无位移自动结束；后台滚轮无效时可回退「激活目标 + SendInput」。
/// </summary>
public sealed class ScrollController
{
    private readonly AppSettings _settings;
    private Int32Rect _region;
    private IntPtr _target;
    private ScrollStitcher? _stitcher;
    private DispatcherTimer? _timer;
    private ScrollProgressWindow? _progress;
    private bool _activated;
    private bool _done;
    public event Action<BitmapSource?>? Completed;
    public Int32Rect Region => _region;

    public ScrollController(AppSettings settings) { _settings = settings; }

    public void Start(Int32Rect region)
    {
        _region = region;
        var monitors = ScreenCapture.GetMonitors();
        var v = ScreenCapture.UnionBounds(monitors);
        var windows = WindowDetector.GetWindows(v, (uint)Environment.ProcessId);
        var center = new Point(region.X + region.Width / 2.0, region.Y + region.Height / 2.0);
        _target = WindowDetector.WindowAt(center, windows)?.Hwnd ?? GetForegroundWindow();
        Logger.Info($"scroll start region={region} target=0x{_target.ToInt64():X}");

        var first = ScreenCapture.CaptureRegionBytes(region);
        _stitcher = new ScrollStitcher(first, region.Width, region.Height);
        _progress = new ScrollProgressWindow(this, monitors);
        _progress.Show();

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(260) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        SendWheel();
        UpdateProgress();
    }

    private void Tick()
    {
        if (_done || _stitcher == null) return;
        var frame = ScreenCapture.CaptureRegionBytes(_region);
        _stitcher.AppendFrame(frame);
        UpdateProgress();
        if (_stitcher.StillFrames >= 6 || _stitcher.MismatchFrames >= 10 ||
            _stitcher.Height >= 30000 || _stitcher.FrameCount >= 300)
        { Finish(); return; }
        if (_settings.ScrollActivateTarget && _stitcher.StillFrames >= 3 && !_activated)
        {
            SetForegroundWindow(_target);
            _activated = true;
            Logger.Info("scroll: activated target for SendInput fallback");
        }
        SendWheel();
    }

    private void SendWheel()
    {
        int cx = _region.X + _region.Width / 2, cy = _region.Y + _region.Height / 2;
        PostMessage(_target, WM_MOUSEWHEEL, MakeWParam(-360, 0), MakeLParam(cx, cy));
        if (_activated)
        {
            SetCursorPos(cx, cy);
            var input = new INPUT
            {
                type = 0,
                u = new INPUTUNION { mi = new MOUSEINPUT { mouseData = unchecked((uint)(-360)), dwFlags = MOUSEEVENTF_WHEEL } },
            };
            SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
        }
    }

    private BitmapSource StitcherBitmap()
    {
        var s = _stitcher!;
        var bytes = new byte[s.Width * s.Height * 4];
        Array.Copy(s.Canvas, bytes, bytes.Length);
        var bmp = BitmapSource.Create(s.Width, s.Height, 96, 96, PixelFormats.Bgra32, null, bytes, s.Width * 4);
        bmp.Freeze();
        return bmp;
    }

    private void UpdateProgress()
    {
        if (_progress == null || _stitcher == null) return;
        _progress.Update(StitcherBitmap(), _stitcher.FrameCount, _stitcher.Height, _activated);
    }

    public void Finish()
    {
        if (_done) return;
        _done = true;
        _timer?.Stop();
        var bmp = _stitcher != null ? StitcherBitmap() : null;
        _progress?.Close();
        _progress = null;
        Logger.Info($"scroll finish frames={_stitcher?.FrameCount} height={_stitcher?.Height} mismatch={_stitcher?.MismatchFrames}");
        Completed?.Invoke(bmp);
    }

    public void Cancel()
    {
        if (_done) return;
        _done = true;
        _timer?.Stop();
        _progress?.Close();
        _progress = null;
        Completed?.Invoke(null);
    }
}
