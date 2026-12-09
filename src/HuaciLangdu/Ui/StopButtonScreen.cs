using System.Drawing;

namespace HuaciLangdu.Ui;

/// <summary>读取主显示器工作区。和纯计算拆开，便于不启动 WinForms 也能测夹取逻辑。</summary>
internal static class StopButtonScreen
{
    /// <summary>主显示器工作区。没有显示器时退回 1920×1080，避免设置窗崩溃。</summary>
    public static Rectangle PrimaryWorkArea()
    {
        try
        {
            var screen = Screen.PrimaryScreen;
            if (screen != null && screen.WorkingArea.Width > 0 && screen.WorkingArea.Height > 0)
                return screen.WorkingArea;
        }
        catch
        {
            // 无显示设备
        }
        return new Rectangle(0, 0, 1920, 1080);
    }
}
