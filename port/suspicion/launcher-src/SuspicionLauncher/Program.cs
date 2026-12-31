namespace Suspicion.Launcher;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0)
            return Cli.Run(args).GetAwaiter().GetResult();

        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, e) => ShowFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                ShowFatal(ex);
        };
        Application.Run(new MainForm());
        return 0;
    }

    private static void ShowFatal(Exception ex)
    {
        try
        {
            MessageBox.Show(
                $"Suspicion VI hit an unexpected error.\r\n\r\n{ex.Message}\r\n\r\nDetails:\r\n{ex.GetType().FullName}",
                Brand.WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception inner) when (inner is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }
}
