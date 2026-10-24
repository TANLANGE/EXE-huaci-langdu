using NAudio.Wave;

namespace HuaciLangdu.Tts;

/// <summary>mp3 播放器：播内存里的音频字节，可随时中断。</summary>
internal sealed class Mp3Player : IDisposable
{
    private readonly object _lock = new();
    private IWavePlayer? _waveOut;
    private MemoryStream? _stream;

    /// <summary>播放完成（自然播完或被 Stop 中断）时触发一次。</summary>
    public event Action? PlaybackFinished;

    public bool IsPlaying { get; private set; }

    public void Play(byte[] mp3)
    {
        lock (_lock)
        {
            StopCore();
            _stream = new MemoryStream(mp3);
            var reader = new Mp3FileReader(_stream);
            var waveOut = new WaveOutEvent();
            waveOut.Init(reader);
            waveOut.PlaybackStopped += (_, _) =>
            {
                lock (_lock)
                {
                    if (ReferenceEquals(_waveOut, waveOut))
                    {
                        IsPlaying = false;
                        waveOut.Dispose();
                        reader.Dispose();
                        if (ReferenceEquals(_waveOut, waveOut)) _waveOut = null;
                    }
                }
                PlaybackFinished?.Invoke();
            };
            _waveOut = waveOut;
            IsPlaying = true;
            waveOut.Play();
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
        if (_waveOut != null)
        {
            try { _waveOut.Stop(); } catch { /* 已停止 */ }
            try { _waveOut.Dispose(); } catch { /* 忽略 */ }
            _waveOut = null;
        }
        _stream?.Dispose();
        _stream = null;
        IsPlaying = false;
    }

    public void Dispose() => Stop();
}
