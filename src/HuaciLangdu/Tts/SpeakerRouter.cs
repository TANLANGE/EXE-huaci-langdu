namespace HuaciLangdu.Tts;

/// <summary>
/// 朗读调度：优先在线真人音色，失败自动切系统音色顶上；随时可中断（Esc / 新文本）。
/// </summary>
internal sealed class SpeakerRouter : IDisposable
{
    private readonly EdgeTtsClient _edge = new();
    private readonly Mp3Player _player = new();
    private readonly SapiSpeaker _sapi = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _cts;

    public string Voice { get; set; } = "zh-CN-XiaoxiaoNeural";
    public double RateMultiplier { get; set; } = 1.0;

    /// <summary>朗读状态变化（true=开始读，false=结束）；在后台线程触发，UI 侧自行调度回界面线程。</summary>
    public event Action<bool>? SpeakingChanged;

    /// <summary>一段朗读结束（文本, 是否完整读完）。Esc 打断或被新文本顶掉时 completed=false。</summary>
    public event Action<string, bool>? SpeechFinished;

    /// <summary>降级发生时携带提示文案（是否弹气泡由 UI 决定）。</summary>
    public event Action<string>? FallbackNotified;

    /// <summary>开始朗读：立即打断上一段，然后读新的（可临时指定音色/语速，用于试听）。</summary>
    public Task SpeakAsync(string text, string? voiceOverride = null, double? rateOverride = null)
    {
        InterruptCurrent();
        return SpeakCoreAsync(text, voiceOverride ?? Voice, rateOverride ?? RateMultiplier);
    }

    /// <summary>打断当前朗读并停下播放（Esc / 新文本顶替）。</summary>
    public void InterruptCurrent()
    {
        try { _cts?.Cancel(); } catch { /* 忽略 */ }
        _player.Stop();
        _sapi.Stop();
    }

    private async Task SpeakCoreAsync(string text, string voice, double rate)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            var completed = false;
            SpeakingChanged?.Invoke(true);
            try
            {
                try
                {
                    var mp3 = await _edge.SynthesizeAsync(text, voice, rate, ct).ConfigureAwait(false);
                    DebugLog.Write($"在线合成成功 {mp3.Length} 字节 voice={voice}");
                    ct.ThrowIfCancellationRequested();
                    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    void OnFinished() => done.TrySetResult();
                    _player.PlaybackFinished += OnFinished;
                    try
                    {
                        _player.Play(mp3);
                        await done.Task.WaitAsync(ct).ConfigureAwait(false);
                        completed = true; // 自然播完
                    }
                    finally
                    {
                        _player.PlaybackFinished -= OnFinished;
                    }
                }
                catch (OperationCanceledException)
                {
                    // 用户中断或新文本顶替，正常路径
                }
                catch (Exception ex)
                {
                    DebugLog.Write($"在线失败({ex.Message})，降级系统声音");
                    FallbackNotified?.Invoke($"在线音色暂不可用（{ex.Message}），已改用系统声音");
                    ct.ThrowIfCancellationRequested();
                    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    void OnFinished() => done.TrySetResult();
                    _sapi.Finished += OnFinished;
                    try
                    {
                        _sapi.Speak(text, rate);
                        await done.Task.WaitAsync(ct).ConfigureAwait(false);
                        completed = true;
                    }
                    finally
                    {
                        _sapi.Finished -= OnFinished;
                    }
                }
            }
            finally
            {
                SpeechFinished?.Invoke(text, completed);
                SpeakingChanged?.Invoke(false);
            }
        }
        catch (OperationCanceledException)
        {
            // 中断收尾
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>立即停止当前朗读（Esc / 停止按钮）。</summary>
    public void Stop() => InterruptCurrent();

    public void Dispose()
    {
        Stop();
        _edge.Dispose();
        _player.Dispose();
        _sapi.Dispose();
        _cts?.Dispose();
        _gate.Dispose();
    }
}
