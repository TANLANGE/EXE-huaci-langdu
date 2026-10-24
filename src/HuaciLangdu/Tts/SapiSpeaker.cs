using System.Speech.Synthesis;

namespace HuaciLangdu.Tts;

/// <summary>系统自带音色兜底（SAPI）：断网或在线接口失灵时顶上。</summary>
internal sealed class SapiSpeaker : IDisposable
{
    private readonly object _lock = new();
    private SpeechSynthesizer? _synth;

    public event Action? Finished;

    /// <summary>挑一个中文系统音色；没有中文就用默认。</summary>
    private static string? PickChineseVoice()
    {
        using var probe = new SpeechSynthesizer();
        foreach (var voice in probe.GetInstalledVoices())
        {
            var culture = voice.VoiceInfo.Culture.Name;
            if (culture.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                return voice.VoiceInfo.Name;
        }
        return null;
    }

    /// <summary>倍率 0.1~3.0 → SAPI 语速 -10~10（对数映射）。</summary>
    internal static int RateFromMultiplier(double multiplier)
    {
        var clamped = Math.Clamp(multiplier, 0.1, 3.0);
        return (int)Math.Clamp(Math.Round(Math.Log2(clamped) * 5), -10, 10);
    }

    public void Speak(string text, double rateMultiplier)
    {
        lock (_lock)
        {
            StopCore();
            var synth = new SpeechSynthesizer();
            var zh = PickChineseVoice();
            if (zh != null) synth.SelectVoice(zh);
            synth.Rate = RateFromMultiplier(rateMultiplier);
            synth.SpeakCompleted += (_, _) =>
            {
                lock (_lock)
                {
                    if (ReferenceEquals(_synth, synth))
                    {
                        synth.Dispose();
                        _synth = null;
                    }
                }
                Finished?.Invoke();
            };
            _synth = synth;
            synth.SpeakAsync(text);
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            StopCore();
        }
    }

    private void StopCore()
    {
        if (_synth != null)
        {
            try { _synth.SpeakAsyncCancelAll(); } catch { /* 忽略 */ }
            try { _synth.Dispose(); } catch { /* 忽略 */ }
            _synth = null;
        }
    }

    public void Dispose() => Stop();
}
