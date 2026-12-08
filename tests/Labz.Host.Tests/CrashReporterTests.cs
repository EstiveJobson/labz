using Labz.Bridge;
using Labz.Core.Logging;

namespace Labz.Host.Tests;

// PKG-3 (host part): an exception nobody caught is logged, snapshotted and reported in pt-BR.
public sealed class CrashReporterTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("labz-crash-");
    private readonly RecordingLog _log = new();
    private readonly List<string> _shown = [];

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void A_ui_failure_keeps_a_snapshot_and_says_so_in_ptbr()
    {
        var reporter = new CrashReporter(_log, _shown.Add) { Dispatcher = DispatcherWithAResistor() };

        var snapshot = reporter.Report("host.ui.unhandled", new InvalidOperationException("boom"), closing: false);

        Assert.NotNull(snapshot);
        Assert.Contains("resistor", File.ReadAllText(snapshot), StringComparison.Ordinal);
        Assert.Equal([Strings.CrashContinueSaved], _shown);
        Assert.StartsWith("Ocorreu um erro inesperado no LABZ. O projeto foi guardado nas cópias automáticas.", _shown[0], StringComparison.Ordinal);
        Assert.Contains("ERROR host.ui.unhandled System.InvalidOperationException", _log.Lines);
        Assert.Contains("INFO autosave.emergency", _log.Lines);
    }

    [Fact]
    public void A_failure_that_closes_the_app_says_so()
    {
        var reporter = new CrashReporter(_log, _shown.Add) { Dispatcher = DispatcherWithAResistor() };

        reporter.Report("host.domain.unhandled", new InvalidOperationException(), closing: true);

        Assert.Equal(["O LABZ encontrou um erro inesperado e precisa fechar. O projeto foi guardado nas cópias automáticas."], _shown);
    }

    [Fact]
    public void Before_the_core_exists_the_failure_is_only_logged()
    {
        var reporter = new CrashReporter(_log, _shown.Add);

        Assert.Null(reporter.Report("host.ui.unhandled", new InvalidOperationException(), closing: false));
        reporter.Report("host.domain.unhandled", new InvalidOperationException(), closing: true);

        Assert.Equal([Strings.CrashContinue, Strings.CrashClosing], _shown);
        Assert.Equal(2, _log.Lines.Count);
    }

    [Fact]
    public void A_failure_while_the_message_shows_does_not_show_another()
    {
        CrashReporter? reporter = null;
        reporter = new CrashReporter(_log, message =>
        {
            _shown.Add(message);
            reporter!.Report("host.ui.unhandled", new InvalidOperationException(), closing: false);
        });

        reporter.Report("host.ui.unhandled", new InvalidOperationException(), closing: false);
        reporter.Report("host.ui.unhandled", new InvalidOperationException(), closing: false);

        Assert.Equal(2, _shown.Count);
        Assert.Equal(4, _log.Lines.Count(line => line.StartsWith("ERROR host.ui.unhandled", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_message_that_cannot_show_is_logged_instead_of_thrown()
    {
        var reporter = new CrashReporter(_log, _ => throw new InvalidOperationException());

        reporter.Report("host.ui.unhandled", new InvalidOperationException(), closing: false);

        Assert.Contains("ERROR host.crash_message.failed System.InvalidOperationException", _log.Lines);
    }

    private BridgeDispatcher DispatcherWithAResistor()
    {
        var dispatcher = new BridgeDispatcher(new BridgeOptions { Autosave = new AutosaveService(_folder.FullName), Log = _log });
        dispatcher.Handle("""{ "v": 1, "type": "addComponent", "id": "web-1", "payload": { "componentType": "resistor", "x": 0, "y": 0 } }""");
        return dispatcher;
    }

    private sealed class RecordingLog : ILog
    {
        public List<string> Lines { get; } = [];

        public void Event(string code) => Lines.Add("INFO " + code);

        public void Error(string code, Exception exception) => Lines.Add($"ERROR {code} {exception.GetType().FullName}");
    }
}
