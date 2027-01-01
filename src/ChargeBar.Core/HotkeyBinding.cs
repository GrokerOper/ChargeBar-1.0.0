namespace ChargeBar.Core;

public sealed class HotkeyBinding
{
    public bool Ctrl { get; set; }
    public bool Alt { get; set; }
    public bool Shift { get; set; }
    public bool Win { get; set; }
    public string Key { get; set; } = "";

    public bool IsEmpty => string.IsNullOrWhiteSpace(Key);

    public HotkeyBinding Clone() => new()
    {
        Ctrl = Ctrl,
        Alt = Alt,
        Shift = Shift,
        Win = Win,
        Key = Key
    };

    public string ToStorage()
    {
        if (IsEmpty)
            return "";
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Win) parts.Add("Win");
        parts.Add(NormalizeKey(Key));
        return string.Join("+", parts);
    }

    public string FormatPlain()
    {
        if (IsEmpty)
            return "не назначена";
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Win) parts.Add("Win");
        parts.Add(KeyLabel(Key));
        return string.Join(" + ", parts);
    }

    public uint VirtualKey() => VirtualKeyOf(Key);

    public uint ModifierFlags()
    {
        uint flags = 0x4000; // MOD_NOREPEAT
        if (Alt) flags |= 0x0001;
        if (Ctrl) flags |= 0x0002;
        if (Shift) flags |= 0x0004;
        if (Win) flags |= 0x0008;
        return flags;
    }

    public static HotkeyBinding Empty() => new();

    public static bool TryParse(string? text, out HotkeyBinding binding)
    {
        binding = Empty();
        if (string.IsNullOrWhiteSpace(text))
            return true;

        var tokens = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            return true;

        var parsed = new HotkeyBinding();
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (i < tokens.Length - 1 && TryModifier(token, parsed))
                continue;
            if (i != tokens.Length - 1)
                return false;
            var key = NormalizeKey(token);
            if (!IsBindableKey(key))
                return false;
            parsed.Key = key;
        }

        if (parsed.IsEmpty)
            return false;
        binding = parsed;
        return true;
    }

    public static bool TryFromParts(bool ctrl, bool alt, bool shift, bool win, string? key, out HotkeyBinding binding)
    {
        binding = Empty();
        var normalized = NormalizeKey(key);
        if (!IsBindableKey(normalized))
            return false;
        binding = new HotkeyBinding
        {
            Ctrl = ctrl,
            Alt = alt,
            Shift = shift,
            Win = win,
            Key = normalized
        };
        return true;
    }

    public static string NormalizeLoaded(string? stored)
    {
        return TryParse(stored, out var binding) ? binding.ToStorage() : "";
    }

    public static string NormalizeKey(string? key)
    {
        var value = (key ?? "").Trim();
        if (value.Length == 0)
            return "";
        if (value.Length == 1)
        {
            var ch = char.ToUpperInvariant(value[0]);
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
                return ch.ToString();
        }

        var lower = value.ToLowerInvariant();
        if (lower is "пробел" or "space")
            return "Space";
        if (lower is "влево" or "left")
            return "Left";
        if (lower is "вправо" or "right")
            return "Right";
        if (lower is "вверх" or "up")
            return "Up";
        if (lower is "вниз" or "down")
            return "Down";
        if (lower is "enter" or "return")
            return "Enter";
        if (lower.StartsWith("digit", StringComparison.Ordinal) && lower.Length == 6 && char.IsDigit(lower[5]))
            return lower[5].ToString();
        if (lower.StartsWith("numpad", StringComparison.Ordinal) && lower.Length == 7 && char.IsDigit(lower[6]))
            return "NumPad" + lower[6];
        if (lower.Length is 2 or 3 && lower[0] == 'f' && int.TryParse(lower[1..], out var fn) && fn is >= 1 and <= 24)
            return "F" + fn;
        if (lower.Length == 2 && lower[0] == 'd' && char.IsDigit(lower[1]))
            return lower[1].ToString();

        return value.Length == 1 ? value.ToUpperInvariant() : char.ToUpperInvariant(value[0]) + value[1..];
    }

    public static bool IsBindableKey(string? key)
    {
        var value = NormalizeKey(key);
        if (value.Length == 0)
            return false;
        if (value is "Ctrl" or "Alt" or "Shift" or "Win" or "Escape" or "Tab")
            return false;
        return VirtualKeyOf(value) != 0;
    }

    public static string KeyLabel(string? key)
    {
        var value = NormalizeKey(key);
        return value switch
        {
            "Space" => "Пробел",
            "Left" => "Влево",
            "Right" => "Вправо",
            "Up" => "Вверх",
            "Down" => "Вниз",
            "Enter" => "Enter",
            "Back" => "Backspace",
            "Insert" => "Insert",
            "Delete" => "Delete",
            "Home" => "Home",
            "End" => "End",
            "PageUp" => "Page Up",
            "PageDown" => "Page Down",
            "OemTilde" => "`",
            "OemMinus" => "-",
            "OemPlus" => "=",
            "OemOpenBrackets" => "[",
            "OemCloseBrackets" => "]",
            "OemPipe" => "\\",
            "OemSemicolon" => ";",
            "OemQuotes" => "'",
            "OemComma" => ",",
            "OemPeriod" => ".",
            "OemQuestion" => "/",
            _ => value
        };
    }

    private static bool TryModifier(string token, HotkeyBinding binding)
    {
        switch (token.Trim().ToLowerInvariant())
        {
            case "ctrl":
            case "control":
            case "контроль":
                binding.Ctrl = true;
                return true;
            case "alt":
            case "menu":
                binding.Alt = true;
                return true;
            case "shift":
            case "смена":
                binding.Shift = true;
                return true;
            case "win":
            case "windows":
            case "meta":
                binding.Win = true;
                return true;
            default:
                return false;
        }
    }

    private static uint VirtualKeyOf(string? key)
    {
        var value = NormalizeKey(key);
        if (value.Length == 1)
        {
            var ch = value[0];
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
                return ch;
        }

        if (value.Length is 2 or 3 && value[0] == 'F' && int.TryParse(value[1..], out var fn) && fn is >= 1 and <= 24)
            return (uint)(0x70 + fn - 1);

        if (value.StartsWith("NumPad", StringComparison.Ordinal) && value.Length == 7 && char.IsDigit(value[6]))
            return (uint)(0x60 + (value[6] - '0'));

        return value switch
        {
            "Space" => 0x20,
            "Left" => 0x25,
            "Up" => 0x26,
            "Right" => 0x27,
            "Down" => 0x28,
            "Insert" => 0x2D,
            "Delete" => 0x2E,
            "Home" => 0x24,
            "End" => 0x23,
            "PageUp" => 0x21,
            "PageDown" => 0x22,
            "Enter" => 0x0D,
            "Back" => 0x08,
            "OemTilde" => 0xC0,
            "OemMinus" => 0xBD,
            "OemPlus" => 0xBB,
            "OemOpenBrackets" => 0xDB,
            "OemCloseBrackets" => 0xDD,
            "OemPipe" => 0xDC,
            "OemSemicolon" => 0xBA,
            "OemQuotes" => 0xDE,
            "OemComma" => 0xBC,
            "OemPeriod" => 0xBE,
            "OemQuestion" => 0xBF,
            _ => 0
        };
    }
}
