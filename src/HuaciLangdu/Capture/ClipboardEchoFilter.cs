namespace HuaciLangdu.Capture;

/// <summary>
/// 复制即读模式：分清「用户真的又复制了一次」和「程序自己改了剪贴板」。
/// 划词/快捷键模式借取选区时会模拟 Ctrl+C，再把原剪贴板还原，这两步都会让剪贴板变化。
/// 正常情况下复制即读模式不跑这些流程，但如果切到复制即读时还有上一次的抓取在后台跑，
/// 这些变化就会被剪贴板监听看到。程序自己写剪贴板时登记写出来的序列号，监听看到这个序列号就不算用户的新复制。
/// </summary>
internal sealed class ClipboardEchoFilter
{
    private readonly object _gate = new();
    private readonly HashSet<uint> _selfWritten = new();
    private readonly Queue<uint> _order = new();
    private int _writing;
    private const int Keep = 16;

    /// <summary>
    /// 程序开始一次借取选区（模拟 Ctrl+C、等待、可能还原）。整个过程中剪贴板的变化都是程序引起的，
    /// 包括目标程序稍后才把内容放进剪贴板的情况，监听一律不当成用户复制。
    /// </summary>
    public void BeginSelfCapture() => BeginSelfWrite();

    /// <summary>
    /// 借取结束。这里不把此刻的序列号记成程序写的：这段时间里用户也可能真的复制了，
    /// 记下来会把用户那次复制吞掉。程序自己写出来的序列号由 SendCtrlC / Restore 各自记下。
    /// </summary>
    public void EndSelfCapture()
    {
        lock (_gate)
        {
            if (_writing > 0) _writing--;
        }
    }

    internal void BeginSelfWrite()
    {
        lock (_gate)
        {
            _writing++;
        }
    }

    internal void EndSelfWrite(uint sequenceNow)
    {
        lock (_gate)
        {
            if (_writing > 0) _writing--;
            Remember(sequenceNow);
        }
    }

    private void Remember(uint sequence)
    {
        if (!_selfWritten.Add(sequence)) return;
        _order.Enqueue(sequence);
        if (_order.Count > Keep)
            _selfWritten.Remove(_order.Dequeue());
    }

    /// <summary>剪贴板监听收到一次变化。true 表示这是程序自己写出来的，不算用户的新复制。</summary>
    public bool IsSelfWrite(uint currentSequence)
    {
        lock (_gate)
        {
            return _writing > 0 || _selfWritten.Contains(currentSequence);
        }
    }
}

/// <summary>给抓取流程套一层：程序自己模拟复制、还原剪贴板时通知 <see cref="ClipboardEchoFilter"/>。</summary>
internal sealed class SelfWriteTrackingPort : IClipboardPort
{
    private readonly IClipboardPort _inner;
    private readonly ClipboardEchoFilter _filter;

    public SelfWriteTrackingPort(IClipboardPort inner, ClipboardEchoFilter filter)
    {
        _inner = inner;
        _filter = filter;
    }

    public uint SequenceNumber => _inner.SequenceNumber;
    public bool CtrlHeld => _inner.CtrlHeld;
    public object? Backup() => _inner.Backup();
    public string? ReadText() => _inner.ReadText();

    public void Restore(object backup)
    {
        _filter.BeginSelfWrite();
        try
        {
            _inner.Restore(backup);
        }
        finally
        {
            _filter.EndSelfWrite(_inner.SequenceNumber);
        }
    }

    public void SendCtrlC()
    {
        _filter.BeginSelfWrite();
        try
        {
            _inner.SendCtrlC();
        }
        finally
        {
            _filter.EndSelfWrite(_inner.SequenceNumber);
        }
    }
}
