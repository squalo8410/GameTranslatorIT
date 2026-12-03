using System.Windows;
using System.Windows.Threading;
using GameTranslatorIT.App.Services;
using GameTranslatorIT.App.Views;
using GameTranslatorIT.Server;

namespace GameTranslatorIT.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

        // Stesso eseguibile, processo separato: modalità servizio locale.
        // Non crea finestre e non esegue codice di aggiornamento dell'interfaccia.
        if (e.Args.Any(arg => string.Equals(arg, ServerProgram.ServerArgument, StringComparison.OrdinalIgnoreCase)))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var exitCode = Task.Run(() => ServerProgram.RunAsync(e.Args)).GetAwaiter().GetResult();
            Shutdown(exitCode);
            return;
        }

        UpdateCommitService.CommitPendingUpdate();
        base.OnStartup(e);

        var window = new MainWindow();
        MainWindow = window;
        window.Show();

        // Il servizio parte in background: se non è disponibile, le funzioni di
        // assistenza mostreranno un messaggio e riproveranno al prossimo uso.
        _ = BackendHost.EnsureRunningAsync();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        DiagnosticLogService.Write($"Eccezione non gestita nell'interfaccia: {e.Exception}", "FATAL");
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        DiagnosticLogService.Write($"Eccezione non gestita: {e.ExceptionObject}", "FATAL");
    }
}
