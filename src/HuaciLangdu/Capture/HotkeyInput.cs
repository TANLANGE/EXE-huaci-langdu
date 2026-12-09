namespace HuaciLangdu.Capture;

/// <summary>设置窗录入快捷键的规则：缺修饰键拒绝（防误触）；冲突或无法注册仍保留新组合，只给出提示文案。</summary>
internal static class HotkeyInput
{
    public const string PromptHint = "点一下框，然后按新组合键";
    public const string NeedModifierHint = "至少要带 Ctrl / Shift / Alt 之一";
    public const string ConflictHint = "该快捷键已被其他软件占用，修改已保留";
    public const string InvalidHint = "无法注册为全局快捷键，修改已保留";
    public const string SavedHint = "已保存";
    public const string SavedPendingHint = "已保存，切换到「按快捷键读」后生效";

    /// <summary>
    /// 从按键构造快捷键文本。只按修饰键时忽略（hint 为空）。
    /// 没有 Ctrl/Shift/Alt 时拒绝且不产生新文本。其余一律接受，不在这里判断是否被占用。
    /// </summary>
    public static bool TryFromKey(bool control, bool shift, bool alt, string keyName, out string hotkey, out string hint)
    {
        hotkey = "";
        hint = "";
        if (keyName is "ControlKey" or "ShiftKey" or "Menu" or "LWin" or "RWin")
            return false;
        if (!control && !shift && !alt)
        {
            hint = NeedModifierHint;
            return false;
        }

        var mods = new List<string>(3);
        if (control) mods.Add("Ctrl");
        if (shift) mods.Add("Shift");
        if (alt) mods.Add("Alt");
        hotkey = string.Join("+", mods) + "+" + keyName;
        return true;
    }

    /// <summary>根据注册结果给出提示。Conflict / Invalid 标红，但调用方必须已经把新快捷键写入配置。</summary>
    public static (string Hint, bool MarkRed) Describe(HotkeyBindStatus status, bool savedButNotActive)
    {
        return status switch
        {
            HotkeyBindStatus.Conflict => (ConflictHint, true),
            HotkeyBindStatus.Invalid => (InvalidHint, true),
            HotkeyBindStatus.Registered => (SavedHint, false),
            _ => (savedButNotActive ? SavedPendingHint : PromptHint, false),
        };
    }
}

internal enum HotkeyBindStatus
{
    /// <summary>当前模式没有去注册（例如不是「快捷键读」）。</summary>
    NotAttempted,

    /// <summary>RegisterHotKey 成功。</summary>
    Registered,

    /// <summary>组合键合法，但已被其他软件占用。</summary>
    Conflict,

    /// <summary>字符串无法解析成虚拟键，没有去抢注册。</summary>
    Invalid,
}
