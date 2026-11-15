namespace HuaciLangdu.Capture;

/// <summary>
/// 捕获流程依赖的剪贴板/键盘端口抽象：真实现走 Win32，单元测试用假实现脚本化竞态。
/// </summary>
internal interface IClipboardPort
{
    /// <summary>剪贴板序列号：任何一次写入都会让它变大（判断「谁动了剪贴板」的依据）。</summary>
    uint SequenceNumber { get; }

    /// <summary>用户此刻是否正按着 Ctrl（物理键状态）。</summary>
    bool CtrlHeld { get; }

    /// <summary>备份当前剪贴板（不透明句柄）。</summary>
    object? Backup();

    /// <summary>还原剪贴板。</summary>
    void Restore(object backup);

    /// <summary>读取剪贴板文本；无文本返回 null。</summary>
    string? ReadText();

    /// <summary>模拟一次 Ctrl+C（仅在 CtrlHeld==false 时应被调用）。</summary>
    void SendCtrlC();
}
