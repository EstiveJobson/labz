using Labz.Core.Logging;
using Labz.Core.Project;
using static Labz.Bridge.Tests.EditorBridgeTests;
using static Labz.Bridge.Tests.ProjectFilesTests;

namespace Labz.Bridge.Tests;

public sealed class LogAndCrashTests : IDisposable
{
    // The CI scan step sets this, so the logs written here are scanned again by tools/log-scan.
    private static readonly string? ScanRoot = Environment.GetEnvironmentVariable("LABZ_LOG_SCAN_DIR");

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("labz-logs-");
    private readonly FakeDialogs _dialogs = new();

    public void Dispose() => _folder.Delete(recursive: true);

    [Theory]
    [InlineData("key xai-abc123")]
    [InlineData("token sk-live123")]
    [InlineData("Authorization: Bearer abc.def")]
    [InlineData("PASSWORD=hunter2")]
    [InlineData("api_key=1")]
    [InlineData("API-KEY 3")]
    [InlineData(@"   at Labz.X() in C:\Users\someone\labz\X.cs:line 3")]
    public void The_scanner_finds_each_forbidden_pattern(string line)
    {
        Assert.Single(LogScanner.Scan(line));
    }

    [Fact]
    public void The_scanner_lets_a_scrubbed_stack_trace_through()
    {
        Assert.Empty(LogScanner.Scan(
            "System.InvalidOperationException\n" +
            @"   at Labz.Bridge.BridgeDispatcher.HandleLocked(String text) in %USERPROFILE%\Desktop\labz\core\Labz.Bridge\BridgeDispatcher.cs:line 130" + "\n" +
            @"   at Labz.X() in D:\a\labz\labz\core\X.cs:line 1"));
    }

    // PKG-2: open, save, refused files, a refused message and crashes leave only event codes,
    // exception types and stack traces; no secret, path, file name or project text.
    [Fact]
    public void The_log_holds_codes_and_never_secrets_paths_or_project_content()
    {
        var logs = LogFolder("pkg-2");
        var log = new FileLog(logs);
        var autosave = new AutosaveService(_folder.FullName, new StepClock());
        var dispatcher = new BridgeDispatcher(new BridgeOptions { Dialogs = _dialogs, Autosave = autosave, Log = log });
        var secretFolder = Path.Combine(_folder.FullName, "password api_key segredo");
        Directory.CreateDirectory(secretFolder);

        dispatcher.Handle(Command("openProject", """{ "example": "REF-1" }"""));
        dispatcher.Handle(Command("setParam", """{ "componentId": "R1", "name": "resistance", "text": "sk-segredo123 password" }"""));
        _dialogs.SavePaths.Enqueue(Path.Combine(secretFolder, "Bearer abc segredo.labz.json"));
        dispatcher.Handle(Command("saveProject", "{}"));
        _dialogs.SavePaths.Enqueue(Path.Combine(_folder.FullName, "xai-segredo", "x.labz.json"));
        dispatcher.Handle(Command("saveProject", """{ "saveAs": true }"""));
        var bad = Path.Combine(secretFolder, "ruim segredo.labz.json");
        File.WriteAllText(bad, "sk-segredo123 password");
        _dialogs.OpenPaths.Enqueue(bad);
        dispatcher.Handle(Command("openProject", "{}"));
        _dialogs.OpenPaths.Enqueue(secretFolder);
        dispatcher.Handle(Command("openProject", "{}"));
        dispatcher.Handle("""{ "password": "segredo", "apiKey": "sk-segredo123" }""");
        dispatcher.Handle(Command("rotateComponent", """{ "componentId": "R1" }"""));
        Assert.NotNull(dispatcher.AutosaveNow());
        dispatcher.RecordCrash("host.ui.unhandled", new InvalidOperationException($"Bearer segredo {secretFolder}"));
        var crashing = new BridgeDispatcher(new BridgeOptions
        {
            Autosave = autosave,
            Log = log,
            FaultInjection = (_, _, _) => throw new InvalidOperationException($"xai-segredo password {secretFolder}"),
        });
        crashing.Handle(Command("ping", "{}"));

        var text = string.Join("\n", Directory.GetFiles(logs, "*.log").Select(File.ReadAllText));
        Assert.Empty(LogScanner.Scan(text));
        Assert.DoesNotContain("segredo", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_folder.Name, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("REF-1", text, StringComparison.Ordinal);
        foreach (var code in new[]
        {
            "INFO project.opened.example",
            "INFO project.saved",
            "ERROR project.save.failed",
            "INFO project.open.refused.invalid",
            "ERROR project.open.unreadable",
            "INFO message.rejected.",
            "INFO autosave.saved",
            "ERROR host.ui.unhandled",
            "ERROR dispatcher.failed",
            "INFO autosave.emergency",
            "System.InvalidOperationException",
            "System.IO.DirectoryNotFoundException",
        })
        {
            Assert.Contains(code, text, StringComparison.Ordinal);
        }
    }

    // PKG-3 (core part): an unexpected failure answers in pt-BR and leaves a snapshot that holds
    // the project as it was when the failure happened.
    [Fact]
    public void An_unexpected_failure_answers_in_ptbr_and_keeps_a_snapshot_of_the_project()
    {
        var session = new BridgeSession();
        session.Load(BridgeDispatcher.LoadRef1(), null);
        session.Editor.MoveComponent("BAT1", 460, 360, dragging: false);
        var logs = LogFolder("pkg-3");
        var dispatcher = new BridgeDispatcher(new BridgeOptions
        {
            Session = session,
            Autosave = new AutosaveService(_folder.FullName, new StepClock()),
            Log = new FileLog(logs),
            FaultInjection = (_, _, _) => throw new InvalidOperationException("boom"),
        });

        var error = BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("rotateComponent", """{ "componentId": "R1" }""", "web-7"))), MessageTypes.Error);

        Assert.Equal("web-7", error["replyTo"]!.GetValue<string>());
        Assert.Equal(
            "Ocorreu um erro inesperado e a ação não foi feita. Uma cópia do projeto foi guardada no histórico de autosave.",
            error["payload"]!["message"]!.GetValue<string>());
        var snapshot = Assert.Single(Directory.GetFiles(_folder.FullName, "*" + AutosaveService.SnapshotExtension, SearchOption.AllDirectories));
        var saved = ProjectLoader.Load(File.ReadAllText(snapshot));
        Assert.Equal(ProjectLoadStatus.Success, saved.Status);
        Assert.Equal(ProjectJson.Serialize(session.Project), ProjectJson.Serialize(saved.Document!));
        Assert.Contains("ERROR dispatcher.failed", File.ReadAllText(Assert.Single(Directory.GetFiles(logs, "*.log"))), StringComparison.Ordinal);
    }

    // PKG-3: when the web UI fails it tells the core, which logs only a code and keeps a snapshot.
    [Fact]
    public void A_ui_failure_report_keeps_a_snapshot_and_changes_nothing()
    {
        var logs = LogFolder("ui-failure");
        var dispatcher = new BridgeDispatcher(new BridgeOptions
        {
            Autosave = new AutosaveService(_folder.FullName, new StepClock()),
            Log = new FileLog(logs),
        });
        dispatcher.Handle(Command("openProject", """{ "example": "REF-1" }"""));
        dispatcher.Handle(Command("rotateComponent", """{ "componentId": "R1" }"""));
        var revision = dispatcher.Session.Revision;

        var patch = BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("reportUiError", "{}"))), MessageTypes.StatePatch)["payload"]!;

        Assert.Equal(revision, patch["revision"]!.GetValue<long>());
        Assert.Equal(revision, dispatcher.Session.Revision);
        var snapshot = Assert.Single(Directory.GetFiles(_folder.FullName, "*" + AutosaveService.SnapshotExtension, SearchOption.AllDirectories));
        Assert.Equal(ProjectJson.Serialize(dispatcher.Session.Project), ProjectJson.Serialize(ProjectLoader.Load(File.ReadAllText(snapshot)).Document!));
        Assert.Contains("INFO ui.failed", File.ReadAllText(Assert.Single(Directory.GetFiles(logs, "*.log"))), StringComparison.Ordinal);
    }

    [Fact]
    public void A_failure_without_autosave_still_answers_in_ptbr()
    {
        var dispatcher = new BridgeDispatcher(new BridgeOptions { FaultInjection = (_, _, _) => throw new InvalidOperationException("boom") });

        var error = BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command("ping", "{}"))), MessageTypes.Error);

        Assert.Equal("Não foi possível executar a ação.", error["payload"]!["message"]!.GetValue<string>());
    }

    [Fact]
    public void A_host_crash_is_logged_and_snapshotted()
    {
        var logs = LogFolder("host-crash");
        var dispatcher = new BridgeDispatcher(new BridgeOptions
        {
            Autosave = new AutosaveService(_folder.FullName, new StepClock()),
            Log = new FileLog(logs),
        });
        dispatcher.Handle(Command("addComponent", """{ "componentType": "resistor", "x": 0, "y": 0 }"""));

        var snapshot = dispatcher.RecordCrash("host.ui.unhandled", new InvalidOperationException("boom"));

        Assert.NotNull(snapshot);
        var saved = ProjectLoader.Load(File.ReadAllText(snapshot));
        Assert.Single(saved.Document!.Modules.Circuits.Components);
        var text = File.ReadAllText(Assert.Single(Directory.GetFiles(logs, "*.log")));
        Assert.Contains("ERROR host.ui.unhandled", text, StringComparison.Ordinal);
        Assert.Contains("INFO autosave.emergency", text, StringComparison.Ordinal);
    }

    private string LogFolder(string name)
    {
        if (ScanRoot is null)
        {
            return Path.Combine(_folder.FullName, "logs", name);
        }

        var folder = Path.Combine(ScanRoot, name);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        return folder;
    }
}
