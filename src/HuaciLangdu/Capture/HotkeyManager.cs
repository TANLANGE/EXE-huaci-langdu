using System.Runtime.InteropServices;
using static HuaciLangdu.Capture.NativeMethods;

namespace HuaciLangdu.Capture;

/// <summary>解析/注册/注销全局热键，挂在隐藏窗口上。</summary>
internal sealed class HotkeyManager : NativeWindow, IDisposable
{
    private const int HotkeyId = 0x4855; // 'HU'
    private bool _registered;

    public event Action? Pressed;

    /// <summary>"Ctrl+Shift+Space" 这类字符串 → 修饰键 + 键码；无法解析返回 false。</summary>
    public static bool TryParse(string text, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;
        foreach (var part in parts[..^1])
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL": modifiers |= ModControl; break;
                case "SHIFT": modifiers |= ModShift; break;
                case "ALT": modifiers |= ModAlt; break;
                case "WIN": modifiers |= ModWin; break;
                default: return false;
            }
        }
        var keyPart = parts[^1].ToUpperInvariant();
        if (keyPart.StartsWith("F") && int.TryParse(keyPart[1..], out var fn) && fn is >= 1 and <= 24)
        {
            vk = (uint)(0x70 + fn - 1);
            return true;
        }
        vk = keyPart switch
        {
            "SPACE" => (uint)VkSpace,
            "ENTER" or "RETURN" => 0x0Du,
            "TAB" => 0x09u,
            _ => keyPart.Length == 1 ? (uint)char.ToUpperInvariant(keyPart[0]) : 0u,
        };
        // 至少带一个修饰键，避免「只按 A」这种容易误触的热键
        if (vk == 0 || modifiers == 0) return false;
        return true;
    }

    public static string ModifiersToString(uint modifiers)
    {
        var parts = new List<string>(3);
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        return string.Join("+", parts);
    }

    /// <summary>注册热键；false = 被其他软件占用或无法解析。</summary>
    public bool Register(string hotkeyText)
    {
        Unregister();
        if (!TryParse(hotkeyText, out var modifiers, out var vk)) return false;
        if (Handle == IntPtr.Zero)
            CreateHandle(new CreateParams());
        _registered = RegisterHotKey(Handle, HotkeyId, modifiers | ModNoRepeat, vk);
        return _registered;
    }

    public void Unregister()
    {
        if (_registered)
        {
            UnregisterHotKey(Handle, HotkeyId);
            _registered = false;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            Pressed?.Invoke();
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Unregister();
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}
