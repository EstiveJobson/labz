using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Labz.Core.Logging;

namespace Labz.Host;

public partial class App : Application
{
    /// <summary>The app's log file under the data folder (PKG-2). Codes and stack traces only.</summary>
    internal static ILog Log { get; private set; } = NullLog.Instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        var ptBR = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = ptBR;
        CultureInfo.DefaultThreadCurrentUICulture = ptBR;
        CultureInfo.CurrentCulture = ptBR;
        CultureInfo.CurrentUICulture = ptBR;

        Log = new FileLog(Path.Combine(Labz.Host.MainWindow.DataRoot, "logs"));
        Log.Event("app.started");

        // An unexpected exception must never close the window.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Event("app.exited");
        base.OnExit(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("host.ui.unhandled", e.Exception);
        e.Handled = true;
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error("host.task.unobserved", e.Exception);
        e.SetObserved();
    }
}
