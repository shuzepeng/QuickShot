using System.Windows;
using QuickShot.Core;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace QuickShot.Tray;

/// <summary>托盘常驻图标与菜单。</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _autoStart;

    public TrayIcon(App app)
    {
        var menu = new Forms.ContextMenuStrip();
        void Add(string text, string cmd, string? shortcut = null)
        {
            var item = new Forms.ToolStripMenuItem(text);
            if (shortcut != null) item.ShortcutKeyDisplayString = shortcut;
            item.Click += (_, _) => app.HandleCommand(cmd);
            menu.Items.Add(item);
        }
        Add("区域截图", "capture", "Ctrl+Alt+A");
        Add("全屏截图", "fullscreen", "Ctrl+Alt+F");
        Add("延时截图", "delay", "Ctrl+Alt+D");
        Add("滚动长截图", "scroll", "Ctrl+Alt+S");
        Add("贴图（剪贴板）", "pin", "Ctrl+Alt+P");
        Add("屏幕取色", "color", "Ctrl+Alt+C");
        Add("OCR 取字（剪贴板）", "ocr", "Ctrl+Alt+O");
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("关闭全部贴图", "closepins");
        _autoStart = new Forms.ToolStripMenuItem("开机自启")
        {
            Checked = AutoStart.IsEnabled(),
            CheckOnClick = true,
        };
        _autoStart.CheckedChanged += (_, _) => AutoStart.Set(_autoStart.Checked);
        menu.Items.Add(_autoStart);
        Add("设置", "settings");
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("退出", "exit");

        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
        _icon = new Forms.NotifyIcon
        {
            Icon = stream != null ? new Drawing.Icon(stream) : Drawing.SystemIcons.Application,
            Text = "QuickShot 快截",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => app.HandleCommand("capture");
    }

    public void ShowTip(string title, string text)
    {
        if (App.Settings.ShowTrayTips)
            _icon.ShowBalloonTip(2500, title, text, Forms.ToolTipIcon.Info);
    }

    public void RefreshAutoStart() => _autoStart.Checked = AutoStart.IsEnabled();

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
