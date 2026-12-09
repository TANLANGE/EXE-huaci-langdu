using System.Text.Json;
using System.Text.Json.Serialization;

namespace HuaciLangdu.Config;

internal enum TriggerMode
{
    /// <summary>划完词松开鼠标自动读。</summary>
    Auto,

    /// <summary>按全局快捷键才读。</summary>
    Hotkey,

    /// <summary>复制（Ctrl+C）即读。</summary>
    Copy,
}

/// <summary>用户配置（JSON 存 %APPDATA%\HuaciLangdu\config.json）。</summary>
internal sealed class AppConfig
{
    public TriggerMode TriggerMode { get; set; } = TriggerMode.Auto;
    public string Hotkey { get; set; } = "Ctrl+Shift+Space";
    public string Voice { get; set; } = "zh-CN-XiaoxiaoNeural";
    public double Rate { get; set; } = 1.0;
    public bool AutoStart { get; set; }

    /// <summary>停止圆点左上角，主显示器屏幕坐标。两者都为空时用右下角默认位置。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StopButtonX { get; set; }

    /// <summary>停止圆点左上角 Y。与 <see cref="StopButtonX"/> 成对使用。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StopButtonY { get; set; }

    /// <summary>「我的音色」收藏：默认只有晓晓和云希，其余在设置的音色库分页里添加。</summary>
    public List<string>? MyVoices { get; set; }

    public static readonly string[] DefaultVoices = { "zh-CN-XiaoxiaoNeural", "zh-CN-YunxiNeural" };

    public List<string> GetMyVoices()
    {
        if (MyVoices is { Count: > 0 }) return MyVoices;
        MyVoices = new List<string>(DefaultVoices);
        return MyVoices;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>测试时改配置目录。正式运行保持为空。</summary>
    internal static Func<string>? ConfigDirectoryOverride { get; set; }

    public static string ConfigDir =>
        ConfigDirectoryOverride?.Invoke()
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HuaciLangdu");

    public static string ConfigPath => Path.Combine(ConfigDir, "config.json");

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (cfg != null) return cfg;
            }
        }
        catch
        {
            // 配置损坏 → 用默认值
        }
        return new AppConfig();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch
        {
            // 写失败不致命
        }
    }
}
