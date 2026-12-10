namespace ComTcpBridge;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, @"Global\ComTcpBridge.SingleInstance", out var created);
        if (!created)
        {
            MessageBox.Show("ComTcpBridge is already running (check the system tray).", "ComTcpBridge",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Write("Unexpected error: " + e.Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Write("Unobserved task error: " + e.Exception); e.SetObserved(); };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Unexpected error: " + e.ExceptionObject);

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}
