using NAudio.Wave;

namespace HuaciLangdu.Tests;

/// <summary>对真实合成产物做解码验证（无网络环境下自动跳过）。</summary>
public class Mp3DecodeTests
{
    [Fact]
    public void 在线合成的mp3能被解码()
    {
        var path = Path.Combine(Path.GetTempPath(), "huaci-test.mp3");
        if (!File.Exists(path))
        {
            return; // 未做过端到端合成时跳过
        }
        using var reader = new Mp3FileReader(path);
        Assert.True(reader.TotalTime > TimeSpan.FromMilliseconds(300),
            $"时长异常: {reader.TotalTime}");
        var waveFormat = reader.WaveFormat;
        Assert.True(waveFormat.SampleRate >= 16000, $"采样率异常: {waveFormat.SampleRate}");

        // 播放路径用的是 Media Foundation，这里同样验证一遍能解码
        using var mf = new MediaFoundationReader(path);
        Assert.True(mf.TotalTime > TimeSpan.FromMilliseconds(300),
            $"MF 解码时长异常: {mf.TotalTime}");
        Assert.True(mf.WaveFormat.SampleRate >= 16000);
    }
}
