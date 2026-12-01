using System.Windows.Threading;
namespace InterviewAssistant.Desktop;
public partial class App : Application
{
    private Controller? controller;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        if (e.Args.Length == 3 && e.Args[0] == "--dictation-smoke") { ShutdownMode = ShutdownMode.OnExplicitShutdown; var code = await Dictation.DictationSmoke.RunAsync(e.Args[1], e.Args[2]); Shutdown(code); return; }
        if (e.Args.Length == 6 && e.Args[0] == "--local-speech-worker") { ShutdownMode = ShutdownMode.OnExplicitShutdown; var code = await Dictation.WhisperWorker.RunAsync(e.Args); Shutdown(code); return; }
        if (e.Args.Length == 3 && e.Args[0] == "--benchmark-integration-smoke") { ShutdownMode = ShutdownMode.OnExplicitShutdown; await Benchmark.BenchmarkSmoke.IntegrationAsync(e.Args[1], e.Args[2]); Shutdown(); return; }
        if (e.Args.Length == 3 && e.Args[0] == "--benchmark-worker") { ShutdownMode = ShutdownMode.OnExplicitShutdown; var code = await Benchmark.NativeBenchmarkWorker.RunAsync(e.Args[1], e.Args[2]); Shutdown(code); return; }
        if (e.Args.Length == 3 && e.Args[0] == "--benchmark-smoke") { ShutdownMode = ShutdownMode.OnExplicitShutdown; await Benchmark.BenchmarkSmoke.RunAsync(e.Args[1], e.Args[2]); Shutdown(); return; }
        DispatcherUnhandledException += OnUnhandled;
        var dataRoot = Environment.GetEnvironmentVariable("INTERVIEW_ASSISTANT_DATA_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexInterviewAssistant");
        controller = new Controller(dataRoot);
        await controller.InitializeAsync();
        if (e.Args.Contains("--smoke")) { ShutdownMode = ShutdownMode.OnExplicitShutdown; await SmokeCheck.RunAsync(controller, e.Args); Shutdown(); return; }
        var window = new Views.SettingsWindow(controller); MainWindow = window; window.Show();
        if (PortableInstall.FindRoot(AppContext.BaseDirectory) is { } installRoot)
            _ = Task.Run(async () =>
            {
                await Task.Delay(3000).ConfigureAwait(false);
                try { PortableInstall.CleanupCompletedStages(installRoot); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            });
    }
    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        controller?.SetStatus("操作未完成：" + e.Exception.Message); e.Handled = true;
    }
    protected override void OnExit(ExitEventArgs e) { controller?.Dispose(); base.OnExit(e); }
}
