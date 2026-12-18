using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using QuickShot.Core;
using QuickShot.Ocr;
using Forms = System.Windows.Forms;

namespace QuickShot.Settings;

public partial class SettingsWindow : Window
{
    private static readonly (string key, string label)[] Actions =
    {
        ("Capture", "区域截图"),
        ("Fullscreen", "全屏截图"),
        ("Pin", "贴图（剪贴板）"),
        ("ColorPicker", "屏幕取色"),
        ("Scroll", "滚动长截图"),
        ("Delay", "延时截图"),
        ("Ocr", "OCR（剪贴板）"),
    };

    private readonly AppSettings _original;
    private readonly AppSettings _work;
    private readonly HotkeyManager _hotkeys;
    private readonly Dictionary<string, TextBox> _boxes = new();
    public AppSettings? Result { get; private set; }

    public SettingsWindow(AppSettings original, HotkeyManager hotkeys)
    {
        InitializeComponent();
        _original = original;
        _hotkeys = hotkeys;
        _work = new AppSettings
        {
            Hotkeys = new Dictionary<string, string>(original.Hotkeys),
            SaveFolder = original.SaveFolder,
            NamingTemplate = original.NamingTemplate,
            ImageFormat = original.ImageFormat,
            DefaultAction = original.DefaultAction,
            SaveButtonDirect = original.SaveButtonDirect,
            ShowTrayTips = original.ShowTrayTips,
            DelaySeconds = original.DelaySeconds,
            ScrollActivateTarget = original.ScrollActivateTarget,
            ColorFormat = original.ColorFormat,
            OcrLanguage = original.OcrLanguage,
            JpegQuality = original.JpegQuality,
        };

        // 热键行
        foreach (var (key, label) in Actions)
        {
            HotkeyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int row = HotkeyGrid.RowDefinitions.Count - 1;
            var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 3) };
            Grid.SetRow(lbl, row); Grid.SetColumn(lbl, 0);
            var box = new TextBox
            {
                IsReadOnly = true,
                Text = _work.GetHotkey(key),
                Margin = new Thickness(0, 3, 0, 3),
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                ToolTip = "点击后按下新组合键；Delete/Backspace 清除",
            };
            box.PreviewKeyDown += (s, e) => HotkeyBox_PreviewKeyDown(key, box, e);
            Grid.SetRow(box, row); Grid.SetColumn(box, 1);
            HotkeyGrid.Children.Add(lbl);
            HotkeyGrid.Children.Add(box);
            _boxes[key] = box;
        }
        HotkeyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        HotkeyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        FolderBox.Text = _work.SaveFolder;
        TemplateBox.Text = _work.NamingTemplate;
        FormatBox.ItemsSource = new[] { "png", "jpg", "bmp" };
        FormatBox.SelectedItem = SaveService.NormalizeExt(_work.ImageFormat);
        ActionBox.ItemsSource = new[] { "复制到剪贴板", "保存文件", "复制并保存", "无（仅关闭）" };
        ActionBox.SelectedIndex = _work.DefaultAction switch { "save" => 1, "copy+save" => 2, "none" => 3, _ => 0 };
        DirectSaveBox.IsChecked = _work.SaveButtonDirect;
        AutoStartBox.IsChecked = AutoStart.IsEnabled();
        TipsBox.IsChecked = _work.ShowTrayTips;
        DelayBox.ItemsSource = Enumerable.Range(1, 10).ToArray();
        DelayBox.SelectedItem = Math.Clamp(_work.DelaySeconds, 1, 10);
        ColorFormatBox.ItemsSource = new[] { "HEX", "RGB" };
        ColorFormatBox.SelectedIndex = _work.ColorFormat == "rgb" ? 1 : 0;
        OcrLangBox.Items.Add("跟随系统");
        foreach (var lang in OcrService.AvailableLanguages()) OcrLangBox.Items.Add(lang);
        OcrLangBox.SelectedItem = string.IsNullOrEmpty(_work.OcrLanguage)
            ? "跟随系统"
            : OcrLangBox.Items.Contains(_work.OcrLanguage) ? _work.OcrLanguage : "跟随系统";
        ScrollActivateBox.IsChecked = _work.ScrollActivateTarget;
        UpdatePreview();
    }

    private void HotkeyBox_PreviewKeyDown(string action, TextBox box, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (key is Key.Delete or Key.Back)
        {
            box.Text = "";
            _work.Hotkeys[action] = "";
            return;
        }
        var mods = HotkeyModifiers.None;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) mods |= HotkeyModifiers.Control;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= HotkeyModifiers.Alt;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= HotkeyModifiers.Shift;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= HotkeyModifiers.Win;
        var hk = new Hotkey(mods, key);
        box.Text = hk.ToString();
        _work.Hotkeys[action] = hk.ToString();
    }

    private void ResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        _work.Hotkeys = new AppSettings().Hotkeys;
        foreach (var (key, _) in Actions) _boxes[key].Text = _work.GetHotkey(key);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new Forms.FolderBrowserDialog
        {
            Description = "选择截图保存目录",
            SelectedPath = Directory.Exists(FolderBox.Text) ? FolderBox.Text : "",
            UseDescriptionForTitle = true,
        };
        if (dlg.ShowDialog() == Forms.DialogResult.OK) FolderBox.Text = dlg.SelectedPath;
    }

    private void Template_Changed(object sender, TextChangedEventArgs e) => UpdatePreview();

    private void UpdatePreview()
    {
        if (TemplatePreview == null) return;
        TemplatePreview.Text = "预览: " + NamingService.Render(
            string.IsNullOrWhiteSpace(TemplateBox.Text) ? "{date}_{time}_{seq}" : TemplateBox.Text,
            DateTime.Now, 1, 1920, 1080) + ".png";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Status.Text = "";
        _work.SaveFolder = FolderBox.Text.Trim();
        _work.NamingTemplate = string.IsNullOrWhiteSpace(TemplateBox.Text)
            ? new AppSettings().NamingTemplate : TemplateBox.Text.Trim();
        _work.ImageFormat = FormatBox.SelectedItem as string ?? "png";
        _work.DefaultAction = ActionBox.SelectedIndex switch { 1 => "save", 2 => "copy+save", 3 => "none", _ => "copy" };
        _work.SaveButtonDirect = DirectSaveBox.IsChecked == true;
        _work.ShowTrayTips = TipsBox.IsChecked == true;
        _work.DelaySeconds = DelayBox.SelectedItem is int i ? i : 3;
        _work.ColorFormat = ColorFormatBox.SelectedIndex == 1 ? "rgb" : "hex";
        _work.OcrLanguage = OcrLangBox.SelectedIndex <= 0 ? "" : (OcrLangBox.SelectedItem as string ?? "");
        _work.ScrollActivateTarget = ScrollActivateBox.IsChecked == true;

        // 热键校验：格式 → 重复 → 系统冲突
        var parsed = new List<(string action, Hotkey hk)>();
        var seen = new HashSet<string>();
        foreach (var kv in _work.Hotkeys)
        {
            if (string.IsNullOrWhiteSpace(kv.Value)) continue;
            if (!Hotkey.TryParse(kv.Value, out var hk) || hk == null)
            { Status.Text = $"热键格式无效: {kv.Key}"; return; }
            if (!seen.Add(hk.ToString()))
            { Status.Text = $"热键重复: {hk}"; return; }
            parsed.Add((kv.Key, hk));
        }
        _hotkeys.UnregisterAll();
        var conflicts = new List<string>();
        foreach (var (action, hk) in parsed)
            if (_hotkeys.IsConflicting(hk))
                conflicts.Add($"{Actions.First(a => a.key == action).label}: {hk}");
        if (conflicts.Count > 0)
        {
            _hotkeys.RegisterAll(_original);
            MessageBox.Show(
                "以下热键已被其他程序占用（如 QQ / 微信 / 输入法）：\n\n" + string.Join("\n", conflicts) +
                "\n\n请修改后再保存。", "热键冲突", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        AutoStart.Set(AutoStartBox.IsChecked == true);
        _work.Save();
        Result = _work;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
