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
        ApplicationConfiguration.Initialize();
        Application.Run(new Ui.TrayAppContext());
    }
}
