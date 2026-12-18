using System.Windows;
using QuickShot.Core;

namespace QuickShot.Ocr;

public partial class OcrResultWindow : Window
{
    private readonly string _text;

    public OcrResultWindow(OcrService.Outcome outcome)
    {
        InitializeComponent();
        _text = outcome.Text ?? "";
        ResultText.Text = _text;
        Info.Text = $"引擎语言: {outcome.Language} · 文本已自动复制到剪贴板";
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        ClipboardHelper.SetText(_text);
        ((App)Application.Current).ShowTip("OCR", "已复制识别文本");
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
