using HuaciLangdu.SystemHooks;

namespace HuaciLangdu;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0)
        {
            Environment.ExitCode = Cli.Run(args);
            return;
        }

        using var singleInstance = new SingleInstance();
        if (!singleInstance.TryBecomeFirstOrNotify())
        {
            return; // 已有实例在跑，发信号让它弹设置窗后本进程退出
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new Ui.TrayAppContext(singleInstance));
    }
}
