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

    /// <summary>Logs, snapshots and reports exceptions nobody caught (PKG-3).</summary>
    internal static CrashReporter Crashes { get; private set; } = new(NullLog.Instance, _ => { });

    protected override void OnStartup(StartupEventArgs e)
    {
        var ptBR = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = ptBR;
        CultureInfo.DefaultThreadCurrentUICulture = ptBR;
        CultureInfo.CurrentCulture = ptBR;
        CultureInfo.CurrentUICulture = ptBR;

        Log = new FileLog(Path.Combine(Labz.Host.MainWindow.DataRoot, "logs"));
        Log.Event("app.started");
        Crashes = new CrashReporter(Log, message =>
            MessageBox.Show(message, Strings.CrashTitle, MessageBoxButton.OK, MessageBoxImage.Warning));

        // An unexpected exception on the UI thread must never close the window. One on another
        // thread ends the process, so the snapshot is written before it goes.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Event("app.exited");
        base.OnExit(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        Crashes.Report("host.ui.unhandled", e.Exception, closing: false);
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            Crashes.Report("host.domain.unhandled", exception, closing: e.IsTerminating);
        }
    }

    // A task nobody awaited failed; the work is already lost, so this only records it.
    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error("host.task.unobserved", e.Exception);
        e.SetObserved();
    }
}
