namespace HuaciLangdu.Capture;

/// <summary>全局热键字符串的纯解析（不调用 Win32）。修饰键常量与 RegisterHotKey 一致。</summary>
internal static class HotkeyGrammar
{
    internal const uint ModAlt = 0x0001;
    internal const uint ModControl = 0x0002;
    internal const uint ModShift = 0x0004;
    internal const uint ModWin = 0x0008;

    private static readonly Dictionary<string, uint> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SPACE"] = 0x20,
        ["ENTER"] = 0x0D,
        ["RETURN"] = 0x0D,
        ["TAB"] = 0x09,
        ["BACK"] = 0x08,
        ["BACKSPACE"] = 0x08,
        ["ESC"] = 0x1B,
        ["ESCAPE"] = 0x1B,
        ["INSERT"] = 0x2D,
        ["DELETE"] = 0x2E,
        ["DEL"] = 0x2E,
        ["HOME"] = 0x24,
        ["END"] = 0x23,
        ["PAGEUP"] = 0x21,
        ["PAGEDOWN"] = 0x22,
        ["LEFT"] = 0x25,
        ["UP"] = 0x26,
        ["RIGHT"] = 0x27,
        ["DOWN"] = 0x28,
        ["MULTIPLY"] = 0x6A,
        ["ADD"] = 0x6B,
        ["SUBTRACT"] = 0x6D,
        ["DECIMAL"] = 0x6E,
        ["DIVIDE"] = 0x6F,
    };

    /// <summary>拆出修饰键和主键名。没有 Ctrl/Shift/Alt/Win 时返回 false（防误触）。</summary>
    public static bool Split(string text, out uint modifiers, out string keyPart)
    {
        modifiers = 0;
        keyPart = "";
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL": modifiers |= ModControl; break;
                case "SHIFT": modifiers |= ModShift; break;
                case "ALT": modifiers |= ModAlt; break;
                case "WIN": modifiers |= ModWin; break;
                default: return false;
            }
        }
        if (modifiers == 0) return false;
        keyPart = parts[^1];
        return keyPart.Length > 0;
    }

    /// <summary>"Ctrl+Shift+Space" → 修饰键 + 虚拟键码。无法解析或没有修饰键时返回 false。</summary>
    public static bool TryParse(string text, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        if (!Split(text, out modifiers, out var keyPart)) return false;
        return TryParseKey(keyPart, out vk);
    }

    public static bool TryParseKey(string keyPart, out uint vk)
    {
        vk = 0;
        if (string.IsNullOrWhiteSpace(keyPart)) return false;
        var upper = keyPart.ToUpperInvariant();

        if (upper.Length >= 2 && upper[0] == 'F'
            && int.TryParse(upper[1..], out var fn) && fn is >= 1 and <= 24)
        {
            vk = (uint)(0x70 + fn - 1);
            return true;
        }

        // 设置窗按数字键时 KeyCode 是 D1、D2……对应 VK_1..VK_0
        if (upper.Length == 2 && upper[0] == 'D' && upper[1] is >= '0' and <= '9')
        {
            vk = upper[1];
            return true;
        }

        if (upper.StartsWith("NUMPAD", StringComparison.Ordinal) && upper.Length == 7
            && upper[6] is >= '0' and <= '9')
        {
            vk = (uint)(0x60 + (upper[6] - '0'));
            return true;
        }

        if (upper.Length == 1 && upper[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')
        {
            vk = upper[0];
            return true;
        }

        return NamedKeys.TryGetValue(upper, out vk);
    }
}
