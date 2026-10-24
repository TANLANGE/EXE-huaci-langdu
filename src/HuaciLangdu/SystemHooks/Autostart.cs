using Microsoft.Win32;

namespace HuaciLangdu.SystemHooks;

/// <summary>开机自启：写 HKCU Run 键（无需管理员）。</summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "HuaciLangdu";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(AppName) != null;
        }
        catch
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (key == null) return;
            if (enabled)
            {
                var exePath = Environment.ProcessPath
                    ?? throw new InvalidOperationException("无法确定程序路径");
                key.SetValue(AppName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(AppName, false);
            }
        }
        catch
        {
            // 注册表写失败不致命（设置窗会按实际状态刷新）
        }
    }
}
