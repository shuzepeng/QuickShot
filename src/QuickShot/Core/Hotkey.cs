using System.Windows.Input;

namespace QuickShot.Core;

[Flags]
public enum HotkeyModifiers { None = 0, Alt = 1, Control = 2, Shift = 4, Win = 8 }

public sealed record Hotkey(HotkeyModifiers Modifiers, Key Key)
{
    public static bool TryParse(string? text, out Hotkey? hotkey)
    {
        hotkey = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;
        var mods = HotkeyModifiers.None;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            mods |= parts[i].ToLowerInvariant() switch
            {
                "ctrl" or "control" => HotkeyModifiers.Control,
                "alt" => HotkeyModifiers.Alt,
                "shift" => HotkeyModifiers.Shift,
                "win" or "windows" or "meta" => HotkeyModifiers.Win,
                _ => HotkeyModifiers.None,
            };
        }
        var keyText = parts[^1];
        Key key;
        if (keyText.Length == 1 && char.IsDigit(keyText[0]))
            key = Key.D0 + (keyText[0] - '0');
        else if (!Enum.TryParse(keyText, true, out key))
            return false;
        if (key == Key.None) return false;
        hotkey = new Hotkey(mods, key);
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(KeyName(Key));
        return string.Join("+", parts);
    }

    public static string KeyName(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        Key.Space => "Space",
        _ => key.ToString(),
    };

    public (uint mods, uint vk) ToNative()
    {
        uint m = 0x4000; // MOD_NOREPEAT
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) m |= 0x1;
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) m |= 0x2;
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) m |= 0x4;
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) m |= 0x8;
        return (m, (uint)KeyInterop.VirtualKeyFromKey(Key));
    }
}
