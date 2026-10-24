using NAudio.Wave;

namespace HuaciLangdu.Tts;

/// <summary>
/// mp3 播放器：播内存里的音频字节，可随时中断。
/// 用 Media Foundation 解码（Win10/11 自带），不依赖可能缺失的 ACM 编解码器。
/// </summary>
internal sealed class Mp3Player : IDisposable
{
    private readonly object _lock = new();
    private IWavePlayer? _waveOut;
    private WaveStream? _reader;
    private string? _tempFile;

    /// <summary>播放完成（自然播完或被 Stop 中断）时触发一次。</summary>
    public event Action? PlaybackFinished;

    public bool IsPlaying { get; private set; }

    public void Play(byte[] mp3)
    {
        lock (_lock)
        {
            StopCore();
            // MediaFoundationReader 需要文件路径，先落盘
            _tempFile = Path.Combine(Path.GetTempPath(), $"huaci-play-{Guid.NewGuid():N}.mp3");
            File.WriteAllBytes(_tempFile, mp3);

            var reader = new MediaFoundationReader(_tempFile);
            var waveOut = new WaveOutEvent();
            waveOut.Init(reader);
            waveOut.PlaybackStopped += (_, _) =>
            {
                lock (_lock)
                {
                    if (ReferenceEquals(_waveOut, waveOut))
                    {
                        StopCore();
                    }
                }
                PlaybackFinished?.Invoke();
            };
            _reader = reader;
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
        if (_reader != null)
        {
            try { _reader.Dispose(); } catch { /* 忽略 */ }
            _reader = null;
        }
        if (_tempFile != null)
        {
            try { File.Delete(_tempFile); } catch { /* 被占用则留给系统清理 */ }
            _tempFile = null;
        }
        IsPlaying = false;
    }

    public void Dispose() => Stop();
}
