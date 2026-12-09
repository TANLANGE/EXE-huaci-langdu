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
        if (HotkeyGrammar.TryParse(text, out modifiers, out vk))
            return true;
        // 语法表没覆盖的键（Oemcomma 等）再用 Keys 枚举名兜底，值就是虚拟键码。
        if (!HotkeyGrammar.Split(text, out modifiers, out var keyPart))
        {
            vk = 0;
            return false;
        }
        if (!Enum.TryParse<Keys>(keyPart, ignoreCase: true, out var key)
            || key == Keys.None
            || (key & Keys.Modifiers) != 0)
        {
            vk = 0;
            return false;
        }
        var code = (int)key;
        if (code is <= 0 or > 0xFF)
        {
            vk = 0;
            return false;
        }
        vk = (uint)code;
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

    /// <summary>注册热键。Conflict = 被占用；Invalid = 解析失败。两种都不表示调用方该回退配置。</summary>
    public HotkeyBindStatus Register(string hotkeyText)
    {
        Unregister();
        if (!TryParse(hotkeyText, out var modifiers, out var vk))
            return HotkeyBindStatus.Invalid;
        if (Handle == IntPtr.Zero)
            CreateHandle(new CreateParams());
        _registered = RegisterHotKey(Handle, HotkeyId, modifiers | ModNoRepeat, vk);
        return _registered ? HotkeyBindStatus.Registered : HotkeyBindStatus.Conflict;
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
