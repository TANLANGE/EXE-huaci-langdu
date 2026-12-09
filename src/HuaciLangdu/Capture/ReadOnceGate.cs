namespace HuaciLangdu.Capture;

/// <summary>
/// 只读一次：
/// 自然读完后，同一段文字再抓到也不读。
/// 用户主动停止（圆点 / Esc）后，这次停止之前已经排上的抓取不能把同一段再读一遍；
/// 停止之后用户真的又划了一次，才允许重读。
/// </summary>
internal sealed class ReadOnceGate
{
    private readonly object _gate = new();
    private string? _lastSpoken;
    private bool _interrupted;
    private int _epoch;
    private int _invalidatedThrough;
    private int _repeatEpoch;

    /// <summary>一次新的划词、热键或复制。返回这次抓取的代号，结果回来时原样带上。</summary>
    public int BeginGesture()
    {
        lock (_gate)
        {
            _epoch++;
            if (_interrupted)
                _repeatEpoch = _epoch;
            return _epoch;
        }
    }

    /// <summary>用户按下停止。代号不大于当前值的抓取结果都作废，不能因此重读。</summary>
    public void UserStop()
    {
        lock (_gate)
        {
            _invalidatedThrough = _epoch;
            _interrupted = true;
        }
    }

    public bool ShouldSpeak(string cleaned, int epoch)
    {
        lock (_gate)
        {
            if (string.IsNullOrEmpty(cleaned)) return false;
            if (epoch <= _invalidatedThrough) return false;
            if (_lastSpoken != null
                && string.Equals(cleaned, _lastSpoken, StringComparison.Ordinal)
                && epoch != _repeatEpoch)
                return false;
            return true;
        }
    }

    public void MarkSpoken(string cleaned)
    {
        lock (_gate)
        {
            _lastSpoken = cleaned;
            _interrupted = false;
            _repeatEpoch = 0;
        }
    }

    /// <summary>朗读结束。打断不清除已读文本，避免停止动作自己带出来的迟到结果重新开口。</summary>
    public void SpeechFinished(string text, bool completed)
    {
        lock (_gate)
        {
            if (!string.Equals(text, _lastSpoken, StringComparison.Ordinal))
                return;
            if (completed)
            {
                _interrupted = false;
                _repeatEpoch = 0;
            }
            else
            {
                _interrupted = true;
            }
        }
    }
}
