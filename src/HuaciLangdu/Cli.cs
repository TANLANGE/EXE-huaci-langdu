using HuaciLangdu.Tts;

namespace HuaciLangdu;

/// <summary>命令行调试入口（带参数启动时走这里，不进托盘）。</summary>
internal static class Cli
{
    internal static int Run(string[] args)
    {
        try
        {
            switch (args[0])
            {
                case "--mp3":
                {
                    if (args.Length < 2) return 64;
                    var outPath = args.Length > 2 ? args[2] : Path.Combine(Path.GetTempPath(), "huaci-test.mp3");
                    var voice = args.Length > 3 ? args[3] : "zh-CN-XiaoxiaoNeural";
                    using var client = new EdgeTtsClient();
                    var mp3 = client.SynthesizeAsync(args[1], voice, 1.0, CancellationToken.None).GetAwaiter().GetResult();
                    File.WriteAllBytes(outPath, mp3);
                    return mp3.Length > 1000 ? 0 : 2;
                }
                case "--voices":
                {
                    var outPath = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "huaci-voices.txt");
                    var voices = EdgeTtsClient.FetchVoicesAsync().GetAwaiter().GetResult()
                                 ?? new List<EdgeVoice>(EdgeTtsClient.FallbackVoices);
                    var lines = voices.Select(v => $"{v.Name} | {v.Gender} | {v.FriendlyName}");
                    File.WriteAllLines(outPath, lines);
                    return 0;
                }
                case "--say":
                {
                    if (args.Length < 2) return 64;
                    using var router = new SpeakerRouter();
                    router.SpeakAsync(args[1]).GetAwaiter().GetResult();
                    return 0;
                }
                case "--sapi":
                {
                    if (args.Length < 2) return 64;
                    using var sapi = new SapiSpeaker();
                    using var done = new ManualResetEventSlim();
                    sapi.Finished += () => done.Set();
                    sapi.Speak(args[1], args.Length > 2
                        ? double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture)
                        : 1.0);
                    done.Wait();
                    return 0;
                }
                default:
                    return 64;
            }
        }
        catch (Exception ex)
        {
            try
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "huaci-cli-error.txt"), ex.ToString());
            }
            catch { /* 忽略 */ }
            return 1;
        }
    }
}
