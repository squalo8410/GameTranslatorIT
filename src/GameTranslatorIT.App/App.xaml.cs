using System.Windows;
using System.Windows.Threading;
using GameTranslatorIT.App.Services;
using GameTranslatorIT.App.Views;

namespace GameTranslatorIT.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

        UpdateCommitService.CommitPendingUpdate();
        base.OnStartup(e);

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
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
