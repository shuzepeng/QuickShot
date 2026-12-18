using System.Windows.Interop;
using QuickShot.Native;
using static QuickShot.Native.NativeMethods;

namespace QuickShot.Core;

/// <summary>全局热键：消息窗口 + RegisterHotKey；注册失败即系统级冲突。</summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly HwndSource _source;
    private readonly Dictionary<int, string> _idToAction = new();
    private readonly Action<string> _onAction;
    private int _nextId = 1;
    private const int TempId = 0xBFFF;

    public HotkeyManager(Action<string> onAction)
    {
        _onAction = onAction;
        var parameters = new HwndSourceParameters("QuickShotHotkeys")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
            Width = 0, Height = 0, WindowStyle = 0,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public IntPtr Handle => _source.Handle;

    /// <summary>注册全部热键，返回注册失败（被占用）的 (动作, 热键) 列表。</summary>
    public List<(string action, string hotkey)> RegisterAll(AppSettings settings)
    {
        UnregisterAll();
        var failures = new List<(string, string)>();
        foreach (var kv in settings.Hotkeys)
        {
            if (string.IsNullOrWhiteSpace(kv.Value)) continue;
            if (!Hotkey.TryParse(kv.Value, out var hk) || hk == null)
            { failures.Add((kv.Key, kv.Value)); continue; }
            var (mods, vk) = hk.ToNative();
            int id = _nextId++;
            if (RegisterHotKey(Handle, id, mods, vk)) _idToAction[id] = kv.Key;
            else failures.Add((kv.Key, kv.Value));
        }
        return failures;
    }

    /// <summary>冲突检测：尝试临时注册（不改变现有注册）。</summary>
    public bool IsConflicting(Hotkey hk)
    {
        var (mods, vk) = hk.ToNative();
        if (RegisterHotKey(Handle, TempId, mods, vk))
        { UnregisterHotKey(Handle, TempId); return false; }
        return true;
    }

    public void UnregisterAll()
    {
        foreach (var id in _idToAction.Keys) UnregisterHotKey(Handle, id);
        _idToAction.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _idToAction.TryGetValue(wParam.ToInt32(), out var action))
        {
            handled = true;
            _onAction(action);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
