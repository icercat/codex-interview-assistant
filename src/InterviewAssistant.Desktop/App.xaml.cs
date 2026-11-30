using System.Windows.Threading;
namespace InterviewAssistant.Desktop;
public partial class App : Application
{
    private Controller? controller;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        DispatcherUnhandledException += OnUnhandled;
        var dataRoot = Environment.GetEnvironmentVariable("INTERVIEW_ASSISTANT_DATA_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexInterviewAssistant");
        controller = new Controller(dataRoot);
        await controller.InitializeAsync();
        if (e.Args.Contains("--smoke")) { ShutdownMode = ShutdownMode.OnExplicitShutdown; await SmokeCheck.RunAsync(controller, e.Args); Shutdown(); return; }
        var window = new Views.SettingsWindow(controller); MainWindow = window; window.Show();
    }
    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        controller?.SetStatus("操作未完成：" + e.Exception.Message); e.Handled = true;
    }
    protected override void OnExit(ExitEventArgs e) { controller?.Dispose(); base.OnExit(e); }
}
