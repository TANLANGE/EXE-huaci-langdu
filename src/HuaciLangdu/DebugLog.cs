namespace HuaciLangdu;

/// <summary>调试日志：设了环境变量 HUACI_DEBUG=1 时写 %TEMP%\huaci-debug.log，便于排查。</summary>
internal static class DebugLog
{
    private static readonly object Lock = new();

    public static bool Enabled =>
        Environment.GetEnvironmentVariable("HUACI_DEBUG") == "1";

    public static string LogPath =>
        Path.Combine(Path.GetTempPath(), "huaci-debug.log");

    public static void Write(string message)
    {
        if (!Enabled) return;
        lock (Lock)
        {
            try
            {
                File.AppendAllText(LogPath,
                    $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
            catch
            {
                // 日志失败不影响功能
            }
        }
    }
}
