using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Labz.Host;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var ptBR = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = ptBR;
        CultureInfo.DefaultThreadCurrentUICulture = ptBR;
        CultureInfo.CurrentCulture = ptBR;
        CultureInfo.CurrentUICulture = ptBR;

        // An unexpected exception must never close the window.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        base.OnStartup(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Trace.TraceError($"Unhandled UI exception: {e.Exception}");
        e.Handled = true;
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Trace.TraceError($"Unobserved task exception: {e.Exception}");
        e.SetObserved();
    }
}
