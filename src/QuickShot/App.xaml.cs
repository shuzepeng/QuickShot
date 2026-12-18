using System.Windows;
using System.Windows.Media.Imaging;
using QuickShot.ColorPicker;
using QuickShot.Core;
using QuickShot.Editor;
using QuickShot.Native;
using QuickShot.Ocr;
using QuickShot.Pin;
using QuickShot.Scrolling;
using QuickShot.Settings;
using QuickShot.Tray;

namespace QuickShot;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();
    public static App Instance { get; private set; } = null!;

    private HotkeyManager? _hotkeys;
    private TrayIcon? _tray;
    private SingleInstance? _single;
    private CaptureController? _capture;
    private ColorPickerController? _color;
    private ScrollController? _scroll;
    private DelayWindow? _delay;
    private readonly List<PinWindow> _pins = new();

    public bool IsBusy => _capture != null || _color != null || _scroll != null || _delay != null;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Instance = this;
        Settings = AppSettings.Load();
        DispatcherUnhandledException += (_, args) =>
        {
            Logger.Error("ui exception", args.Exception);
            MessageBox.Show("发生错误：" + args.Exception.Message, "QuickShot", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        _single = new SingleInstance();
        if (!_single.IsFirst)
        {
            var cmd = StartupCommand();
            SingleInstance.SendCommand(cmd.Length > 0 ? cmd : "capture");
            Shutdown();
            return;
        }
        _single.StartServer(cmd => Dispatcher.BeginInvoke(() => HandleCommand(cmd)));
        _hotkeys = new HotkeyManager(a => Dispatcher.BeginInvoke(() => HandleCommand(a)));
        var failures = _hotkeys.RegisterAll(Settings);
        _tray = new TrayIcon(this);
        if (failures.Count > 0)
        {
            Logger.Warn("hotkey conflicts: " + string.Join(", ", failures.Select(f => f.hotkey)));
            _tray.ShowTip("部分热键被占用",
                string.Join("、", failures.Select(f => f.hotkey)) + " 注册失败，请在设置中修改。");
        }
        var startup = StartupCommand();
        if (startup.Length > 0) HandleCommand(startup);
        Logger.Info("QuickShot started");
    }

    private static string StartupCommand()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (args.Contains("--tray")) return "";
        return args.FirstOrDefault(a => !a.StartsWith("--")) ?? "";
    }

    public void HandleCommand(string cmd)
    {
        cmd = cmd.Trim().ToLowerInvariant();
        switch (cmd)
        {
            case "exit": ExitApp(); return;
            case "settings": ShowSettings(); return;
            case "closepins":
                foreach (var p in _pins.ToArray()) p.Close();
                return;
        }
        if (IsBusy) { Logger.Info("busy, ignore " + cmd); return; }
        switch (cmd)
        {
            case "capture": StartCapture(SessionMode.Normal); break;
            case "scroll": StartCapture(SessionMode.ScrollSelect); break;
            case "fullscreen":
            {
                var bmp = ScreenCapture.CaptureAll();
                DoDefaultAction(bmp, "全屏截图");
                break;
            }
            case "delay": StartDelay(); break;
            case "pin":
            {
                var img = ClipboardHelper.GetImage();
                if (img == null) ShowTip("贴图", "剪贴板中没有图像");
                else NewPin(img);
                break;
            }
            case "color":
            {
                _color = new ColorPickerController(Settings);
                _color.Closed += () => _color = null;
                _color.Picked += text => ShowTip("取色", "已复制 " + text);
                _color.Start();
                break;
            }
            case "ocr":
            {
                var img = ClipboardHelper.GetImage();
                if (img != null) { OcrBitmap(img); break; }
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp", Title = "选择要识别的图片" };
                if (dlg.ShowDialog() == true) OcrBitmap(ClipboardHelper.LoadFile(dlg.FileName));
                break;
            }
        }
    }

    private void StartCapture(SessionMode mode)
    {
        _capture = new CaptureController();
        _capture.Finished += (session, action) =>
        {
            _capture = null;
            OnCaptureFinished(session, action);
        };
        _capture.Start(mode);
    }

    private void OnCaptureFinished(CaptureSession session, string action)
    {
        if (action == "cancel") return;
        if (action == "scroll") { StartScroll(session.Selection); return; }
        var composite = session.RenderComposite();
        switch (action)
        {
            case "default":
                DoDefaultAction(composite, "截图");
                break;
            case "copy":
                ClipboardHelper.SetImage(composite);
                ShowTip("截图", $"已复制 {composite.PixelWidth}×{composite.PixelHeight}");
                break;
            case "save":
            {
                var path = SaveService.Save(composite, Settings, dialog: !Settings.SaveButtonDirect);
                if (path != null) ShowTip("已保存", path);
                break;
            }
            case "pin": NewPin(composite); break;
            case "ocr": OcrBitmap(composite); break;
        }
    }

    private void DoDefaultAction(BitmapSource bmp, string label)
    {
        switch (Settings.DefaultAction)
        {
            case "save":
            {
                var p = SaveService.Save(bmp, Settings, dialog: false);
                if (p != null) ShowTip(label + "已保存", p);
                break;
            }
            case "copy+save":
            {
                ClipboardHelper.SetImage(bmp);
                var p = SaveService.Save(bmp, Settings, dialog: false);
                ShowTip(label, "已复制" + (p != null ? "并保存 " + p : ""));
                break;
            }
            case "none": break;
            default:
                ClipboardHelper.SetImage(bmp);
                ShowTip(label, $"已复制 {bmp.PixelWidth}×{bmp.PixelHeight}");
                break;
        }
    }

    private void StartScroll(Int32Rect region)
    {
        _scroll = new ScrollController(Settings);
        _scroll.Completed += bmp =>
        {
            _scroll = null;
            if (bmp == null) return;
            if (bmp.PixelHeight <= region.Height)
                ShowTip("长截图", "未检测到滚动：目标窗口可能不响应后台滚轮，可在设置中开启「滚动时激活目标窗口」后重试。");
            new ScrollPreviewWindow(bmp, Settings).Show();
        };
        _scroll.Start(region);
    }

    private void NewPin(BitmapSource bmp)
    {
        var w = new PinWindow(bmp);
        _pins.Add(w);
        w.Closed += (_, _) => _pins.Remove(w);
        w.Show();
    }

    public async void OcrBitmap(BitmapSource bmp)
    {
        var outcome = await OcrService.RecognizeAsync(bmp, Settings.OcrLanguage);
        if (outcome.Error != null)
        {
            MessageBox.Show(outcome.Error, "OCR 不可用", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(outcome.Text))
        {
            ShowTip("OCR", "未识别到文字");
            return;
        }
        ClipboardHelper.SetText(outcome.Text);
        new OcrResultWindow(outcome).Show();
        ShowTip("OCR", "识别文本已复制到剪贴板");
    }

    private void StartDelay()
    {
        _delay = new DelayWindow(Settings.DelaySeconds);
        _delay.Completed += () => { _delay = null; StartCapture(SessionMode.Normal); };
        _delay.Cancelled += () => _delay = null;
        _delay.Show();
    }

    private void ShowSettings()
    {
        var w = new SettingsWindow(Settings, _hotkeys!);
        if (w.ShowDialog() == true && w.Result != null)
        {
            Settings = w.Result;
            var failures = _hotkeys!.RegisterAll(Settings);
            _tray?.RefreshAutoStart();
            if (failures.Count > 0)
                ShowTip("部分热键被占用", string.Join("、", failures.Select(f => f.hotkey)) + " 注册失败。");
        }
        else
        {
            // 取消时确保热键仍按当前设置注册（Save 失败路径已自行恢复）
            _hotkeys!.RegisterAll(Settings);
        }
    }

    public void ShowTip(string title, string text) => _tray?.ShowTip(title, text);

    private void ExitApp()
    {
        foreach (var p in _pins.ToArray()) p.Close();
        _capture?.Close();
        _color?.CloseAll();
        _scroll?.Cancel();
        _delay?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _single?.Dispose();
        Logger.Info("QuickShot exited");
        base.OnExit(e);
    }
}
