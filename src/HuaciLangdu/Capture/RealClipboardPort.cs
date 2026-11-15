using static HuaciLangdu.Capture.NativeMethods;

namespace HuaciLangdu.Capture;

/// <summary>真实端口：Win32 剪贴板 + 物理 Ctrl 状态 + 合成 Ctrl+C（只在后台 STA 线程调用）。</summary>
internal sealed class RealClipboardPort : IClipboardPort
{
    public uint SequenceNumber => GetClipboardSequenceNumber();

    public bool CtrlHeld => IsKeyDown(VkControl);

    public object? Backup()
    {
        try
        {
            return Clipboard.GetDataObject();
        }
        catch
        {
            return null; // 剪贴板被占用等 → 放弃
        }
    }

    public void Restore(object backup)
    {
        try
        {
            if (backup is IDataObject data) Clipboard.SetDataObject(data, true);
        }
        catch
        {
            // 还原失败不致命
        }
    }

    public string? ReadText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText() : null;
        }
        catch
        {
            return null;
        }
    }

    public void SendCtrlC()
    {
        // 双保险：用户正按着 Ctrl 就绝不注入（流程层已拦，这里再确认一次）
        if (IsKeyDown(VkControl)) return;
        keybd_event(VkControl, 0, 0, UIntPtr.Zero);
        keybd_event((byte)'C', 0, 0, UIntPtr.Zero);
        keybd_event((byte)'C', 0, KeyeventfKeyup, UIntPtr.Zero);
        keybd_event(VkControl, 0, KeyeventfKeyup, UIntPtr.Zero);
    }
}
