using Labz.Bridge;
using Labz.Core.Logging;

namespace Labz.Host;

/// <summary>
/// What the host does with an exception nobody caught (PKG-3): it logs it, asks the core for an
/// emergency autosave snapshot, and tells the person in pt-BR. Only one message shows at a time, so
/// a failure that repeats cannot pile up dialogs.
/// </summary>
internal sealed class CrashReporter(ILog log, Action<string> show)
{
    private int _showing;

    /// <summary>The core, once the window has made it; until then failures are only logged.</summary>
    public BridgeDispatcher? Dispatcher { get; set; }

    /// <summary>Returns the snapshot path, or null when none was written.</summary>
    public string? Report(string code, Exception exception, bool closing)
    {
        string? snapshot = null;
        if (Dispatcher is { } dispatcher)
        {
            snapshot = dispatcher.RecordCrash(code, exception);
        }
        else
        {
            log.Error(code, exception);
        }

        var message = (closing, snapshot is null) switch
        {
            (true, false) => Strings.CrashClosingSaved,
            (true, true) => Strings.CrashClosing,
            (false, false) => Strings.CrashContinueSaved,
            (false, true) => Strings.CrashContinue,
        };

        if (Interlocked.Exchange(ref _showing, 1) == 0)
        {
            try
            {
                show(message);
            }
            catch (Exception failure)
            {
                log.Error("host.crash_message.failed", failure);
            }
            finally
            {
                Volatile.Write(ref _showing, 0);
            }
        }

        return snapshot;
    }
}
