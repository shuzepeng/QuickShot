using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickShot.Core;

public class AppSettings
{
    public Dictionary<string, string> Hotkeys { get; set; } = new()
    {
        ["Capture"] = "Ctrl+Alt+A",
        ["Fullscreen"] = "Ctrl+Alt+F",
        ["Pin"] = "Ctrl+Alt+P",
        ["ColorPicker"] = "Ctrl+Alt+C",
        ["Scroll"] = "Ctrl+Alt+S",
        ["Delay"] = "Ctrl+Alt+D",
        ["Ocr"] = "Ctrl+Alt+O",
    };

    public string SaveFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "QuickShot");
    public string NamingTemplate { get; set; } = "QuickShot_{date}_{time}_{seq}";
    public string ImageFormat { get; set; } = "png";          // png | jpg | bmp
    public string DefaultAction { get; set; } = "copy";       // copy | save | copy+save | none
    public bool SaveButtonDirect { get; set; } = false;       // 保存按钮直接落盘（否则弹对话框）
    public bool ShowTrayTips { get; set; } = true;
    public int DelaySeconds { get; set; } = 3;
    public bool ScrollActivateTarget { get; set; } = false;   // 后台滚轮无效时激活目标窗口 SendInput
    public string ColorFormat { get; set; } = "hex";          // hex | rgb
    public string OcrLanguage { get; set; } = "";             // 空=跟随用户语言
    public int JpegQuality { get; set; } = 90;

    [JsonIgnore]
    public static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickShot");
    [JsonIgnore]
    public static string FilePath => Path.Combine(Dir, "settings.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOpts);
                if (s != null)
                {
                    // 补齐新增动作的默认热键
                    var def = new AppSettings();
                    foreach (var kv in def.Hotkeys)
                        if (!s.Hotkeys.ContainsKey(kv.Key)) s.Hotkeys[kv.Key] = kv.Value;
                    return s;
                }
            }
        }
        catch (Exception ex) { Logger.Warn("settings load failed: " + ex.Message); }
        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOpts));
    }

    public string GetHotkey(string action) =>
        Hotkeys.TryGetValue(action, out var h) && !string.IsNullOrWhiteSpace(h) ? h : "";
}
