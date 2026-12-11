namespace HuaciLangdu.Capture;

/// <summary>
/// 同一段要不要再读，按「是不是一次新的用户操作」判断：
/// 每次新的划词、朗读快捷键、用户真的复制，都会在发生时拿到一个更大的代号。
/// 同一段已经读过（不管是自然读完还是被停掉）之后，只有代号比上次开口时更新的抓取才算新操作，可以再读；
/// 同一个代号的结果再来一次、或者更早安排的抓取迟到回来，都不算新操作，不再读。
/// 用户主动停止（圆点 / Esc）时，已经排上的抓取全部作废，停止之后才发生的新操作才允许重读。
/// </summary>
internal sealed class ReadOnceGate
{
    private readonly object _gate = new();
    private string? _lastSpoken;
    private int _epoch;
    private int _invalidatedThrough;
    private int _spokenEpoch;

    /// <summary>一次新的划词、热键或用户复制。返回这次抓取的代号，结果回来时原样带上。</summary>
    public int BeginGesture()
    {
        lock (_gate)
        {
            _epoch++;
            return _epoch;
        }
    }

    /// <summary>用户按下停止。代号不大于当前值的抓取结果都作废，不能因此重读。</summary>
    public void UserStop()
    {
        lock (_gate)
        {
            _invalidatedThrough = _epoch;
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
                && epoch <= _spokenEpoch)
                return false;
            return true;
        }
    }

    /// <summary>开始朗读这次抓取到的文字。记下它的代号，之后只有更新的操作才能再读同一段。</summary>
    public void MarkSpoken(string cleaned, int epoch)
    {
        lock (_gate)
        {
            _lastSpoken = cleaned;
            if (epoch > _spokenEpoch)
                _spokenEpoch = epoch;
        }
    }

    /// <summary>
    /// 朗读结束。这里不改判断：自然读完或被停掉，都不会让旧代号重新开口，
    /// 也不会因为结束本身放开或锁死之后的新操作。
    /// </summary>
    public void SpeechFinished(string text, bool completed)
    {
        // 是否允许重读只看抓取代号是不是一次新的用户操作，与结束方式无关。
    }
}
