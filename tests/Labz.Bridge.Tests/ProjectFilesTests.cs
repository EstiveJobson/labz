using System.Text.Json;
using System.Text.Json.Nodes;
using Labz.Core.Project;
using static Labz.Bridge.Tests.EditorBridgeTests;

namespace Labz.Bridge.Tests;

public sealed class ProjectFilesTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("labz-files-");
    private readonly FakeDialogs _dialogs = new();

    public void Dispose() => _folder.Delete(recursive: true);

    // CORE-4 (core part): save, close and reopen restore the same schematic.
    [Fact]
    public void Save_new_and_reopen_restore_the_same_schematic()
    {
        var dispatcher = Dispatcher();
        dispatcher.Handle(Command("openProject", """{ "example": "REF-1" }"""));
        dispatcher.Handle(Command("moveComponent", """{ "componentId": "BAT1", "x": 460, "y": 360 }"""));
        dispatcher.Handle(Command("setParam", """{ "componentId": "R1", "name": "resistance", "text": "120 Ω" }"""));
        dispatcher.Handle(Command("connectPins", """{ "from": { "componentId": "S1", "pin": "1" }, "to": { "componentId": "S2", "pin": "2" } }"""));
        var before = Picture(dispatcher);
        var path = Path.Combine(_folder.FullName, "meu circuito.labz.json");
        _dialogs.SavePaths.Enqueue(path);

        var saved = Single(dispatcher, "saveProject", "{}", MessageTypes.StatePatch)["payload"]!;
        Assert.Equal("saved", saved["document"]!["saveState"]!.GetValue<string>());
        Assert.Equal("Salvo", saved["document"]!["status"]!.GetValue<string>());
        Assert.Equal(["REF-1 painel solar, bateria e LEDs.labz.json"], _dialogs.Suggested);

        Single(dispatcher, "newProject", "{}", MessageTypes.StateChanged);
        Assert.Empty(dispatcher.Session.Project.Modules.Circuits.Components);
        _dialogs.OpenPaths.Enqueue(path);
        var reopened = Single(dispatcher, "openProject", "{}", MessageTypes.StateChanged)["payload"]!;

        Assert.Equal(before, Picture(dispatcher));
        Assert.Equal("Salvo", reopened["document"]!["status"]!.GetValue<string>());
        Assert.Equal(path, dispatcher.Session.FilePath);
        Assert.Equal(0, _dialogs.DiscardQuestions);
    }

    [Fact]
    public void Save_asks_for_a_path_only_the_first_time_or_for_save_as()
    {
        var dispatcher = Dispatcher();
        dispatcher.Handle(Command("addComponent", """{ "componentType": "resistor", "x": 0, "y": 0 }"""));
        _dialogs.SavePaths.Enqueue(Path.Combine(_folder.FullName, "a.labz.json"));
        _dialogs.SavePaths.Enqueue(Path.Combine(_folder.FullName, "b.labz.json"));

        dispatcher.Handle(Command("saveProject", "{}"));
        dispatcher.Handle(Command("rotateComponent", """{ "componentId": "R1" }"""));
        dispatcher.Handle(Command("saveProject", "{}"));
        Assert.Single(_dialogs.Suggested);

        dispatcher.Handle(Command("saveProject", """{ "saveAs": true }"""));
        Assert.Equal(2, _dialogs.Suggested.Count);
        Assert.Equal(Path.Combine(_folder.FullName, "b.labz.json"), dispatcher.Session.FilePath);
        Assert.Equal(ProjectLoadStatus.Success, ProjectLoader.Load(File.ReadAllText(Path.Combine(_folder.FullName, "a.labz.json"))).Status);
    }

    [Fact]
    public void A_cancelled_dialog_changes_nothing()
    {
        var dispatcher = Dispatcher();
        dispatcher.Handle(Command("addComponent", """{ "componentType": "resistor", "x": 0, "y": 0 }"""));
        var revision = dispatcher.Session.Revision;

        var patch = Single(dispatcher, "saveProject", "{}", MessageTypes.StatePatch)["payload"]!;
        var opened = Single(dispatcher, "openProject", "{}", MessageTypes.StatePatch)["payload"]!;

        Assert.Null(patch["document"]);
        Assert.Null(opened["document"]);
        Assert.Equal(revision, dispatcher.Session.Revision);
        Assert.True(dispatcher.Session.Editor.IsDirty);
    }

    // CORE-5 (core part): a bad file shows a pt-BR error and keeps the project that was open.
    [Theory]
    [InlineData("isto não é json", "Não foi possível abrir ruim.labz.json. O arquivo do projeto não é válido.")]
    [InlineData("""{ "schemaVersion": "9.0" }""", "Não foi possível abrir ruim.labz.json. Este projeto foi criado por uma versão mais nova do LABZ e não pode ser aberto.")]
    public void A_bad_file_is_refused_in_ptbr_and_the_project_stays(string text, string message)
    {
        var dispatcher = Dispatcher();
        dispatcher.Handle(Command("openProject", """{ "example": "REF-1" }"""));
        var before = ProjectJson.Serialize(dispatcher.Session.Project);
        var revision = dispatcher.Session.Revision;
        var path = Path.Combine(_folder.FullName, "ruim.labz.json");
        File.WriteAllText(path, text);
        _dialogs.OpenPaths.Enqueue(path);

        var error = Single(dispatcher, "openProject", "{}", MessageTypes.Error);

        Assert.Equal(ErrorCodes.InvalidAction, error["payload"]!["code"]!.GetValue<string>());
        Assert.Equal(message, error["payload"]!["message"]!.GetValue<string>());
        Assert.Equal(before, ProjectJson.Serialize(dispatcher.Session.Project));
        Assert.Equal(revision, dispatcher.Session.Revision);
    }

    [Fact]
    public void A_missing_file_is_refused_in_ptbr()
    {
        var dispatcher = Dispatcher();
        _dialogs.OpenPaths.Enqueue(Path.Combine(_folder.FullName, "sumiu.labz.json"));

        var error = Single(dispatcher, "openProject", "{}", MessageTypes.Error);

        Assert.Equal("Não foi possível ler o arquivo sumiu.labz.json.", error["payload"]!["message"]!.GetValue<string>());
    }

    [Fact]
    public void A_failed_save_reports_it_and_keeps_the_changes()
    {
        var dispatcher = Dispatcher();
        dispatcher.Handle(Command("addComponent", """{ "componentType": "resistor", "x": 0, "y": 0 }"""));
        _dialogs.SavePaths.Enqueue(Path.Combine(_folder.FullName, "não existe", "x.labz.json"));

        var replies = dispatcher.Handle(Command("saveProject", "{}"));

        Assert.Equal(2, replies.Count);
        var patch = BridgeAssert.Event(replies[0], MessageTypes.StatePatch)["payload"]!;
        Assert.Equal("failed", patch["document"]!["saveState"]!.GetValue<string>());
        Assert.Equal("Não foi possível salvar", patch["document"]!["status"]!.GetValue<string>());
        var error = BridgeAssert.Event(replies[1], MessageTypes.Error);
        Assert.StartsWith("Não foi possível salvar x.labz.json.", error["payload"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.True(dispatcher.Session.Editor.IsDirty);
        Assert.Null(dispatcher.Session.FilePath);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void Unsaved_changes_are_dropped_only_if_the_person_agrees(bool agree, int components)
    {
        var dispatcher = Dispatcher();
        dispatcher.Handle(Command("addComponent", """{ "componentType": "resistor", "x": 0, "y": 0 }"""));
        _dialogs.Discard = agree;

        dispatcher.Handle(Command("newProject", "{}"));

        Assert.Equal(1, _dialogs.DiscardQuestions);
        Assert.Equal(components, dispatcher.Session.Project.Modules.Circuits.Components.Count);
    }

    // CORE-9: the autosave interval is 1 to 60 minutes and is kept in the settings file.
    [Theory]
    [InlineData("5", 5, "5 min")]
    [InlineData("1", 1, "1 min")]
    [InlineData("60 min", 60, "60 min")]
    [InlineData("1 h", 60, "60 min")]
    public void The_autosave_interval_is_saved_and_shown(string text, int minutes, string display)
    {
        var dispatcher = Dispatcher();
        var changed = 0;
        dispatcher.AutosaveIntervalChanged += (_, _) => changed++;

        var patch = Single(dispatcher, "setAutosaveInterval", $$"""{ "text": "{{text}}" }""", MessageTypes.StatePatch)["payload"]!;

        Assert.Equal(display, patch["document"]!["autosave"]!.GetValue<string>());
        Assert.Equal(minutes, dispatcher.Session.AutosaveMinutes);
        Assert.Equal(minutes, new AutosaveService(_folder.FullName).LoadMinutes());
        Assert.Equal(minutes, Dispatcher().Session.AutosaveMinutes);
        Assert.Equal(minutes == AutosaveService.DefaultMinutes ? 0 : 1, changed);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("61")]
    [InlineData("2,5")]
    [InlineData("-1")]
    [InlineData("2 h")]
    public void An_interval_outside_1_to_60_minutes_is_refused(string text)
    {
        var dispatcher = Dispatcher();

        var error = Single(dispatcher, "setAutosaveInterval", $$"""{ "text": "{{text}}" }""", MessageTypes.Error);

        Assert.Equal("O intervalo do salvamento automático deve ser um número inteiro de 1 a 60 minutos.", error["payload"]!["message"]!.GetValue<string>());
        Assert.Equal(AutosaveService.DefaultMinutes, dispatcher.Session.AutosaveMinutes);
    }

    [Fact]
    public void Unreadable_interval_text_explains_why()
    {
        var error = Single(Dispatcher(), "setAutosaveInterval", """{ "text": "cinco" }""", MessageTypes.Error);

        Assert.StartsWith("Não foi possível ler o intervalo: ", error["payload"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void Broken_settings_fall_back_to_two_minutes()
    {
        File.WriteAllText(Path.Combine(_folder.FullName, "settings.json"), """{ "autosaveMinutes": 500 }""");
        Assert.Equal(2, new AutosaveService(_folder.FullName).LoadMinutes());

        File.WriteAllText(Path.Combine(_folder.FullName, "settings.json"), "{");
        Assert.Equal(2, new AutosaveService(_folder.FullName).LoadMinutes());
    }

    // CORE-9: autosave keeps the last 20 snapshots of an unsaved project in the app's data folder.
    [Fact]
    public void An_unsaved_project_keeps_its_last_20_snapshots()
    {
        var dispatcher = Dispatcher();
        dispatcher.Handle(Command("addComponent", """{ "componentType": "resistor", "x": 0, "y": 0 }"""));
        string? last = null;
        for (var step = 0; step < 25; step++)
        {
            dispatcher.Handle(Command("moveComponent", $$"""{ "componentId": "R1", "x": {{step * 20}}, "y": 0 }"""));
            last = dispatcher.AutosaveNow() ?? last;
        }

        var autosave = new AutosaveService(_folder.FullName);
        var snapshots = autosave.Snapshots(dispatcher.Session.Project, null);
        Assert.Equal(20, snapshots.Count);
        Assert.Equal(last, snapshots[^1]);
        Assert.StartsWith(Path.Combine(_folder.FullName, "unsaved", dispatcher.Session.Project.Id, "history"), last, StringComparison.Ordinal);
        var snapshot = ProjectLoader.Load(File.ReadAllText(last!));
        Assert.Equal(480, snapshot.Document!.Modules.Circuits.Components[0].Layout.X);
    }

    [Fact]
    public void A_saved_project_keeps_snapshots_next_to_its_file_and_skips_unchanged_ones()
    {
        var dispatcher = Dispatcher();
        dispatcher.Handle(Command("addComponent", """{ "componentType": "resistor", "x": 0, "y": 0 }"""));
        var path = Path.Combine(_folder.FullName, "projetos", "lab.labz.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _dialogs.SavePaths.Enqueue(path);
        dispatcher.Handle(Command("saveProject", "{}"));

        Assert.Null(dispatcher.AutosaveNow());
        dispatcher.Handle(Command("rotateComponent", """{ "componentId": "R1" }"""));
        var snapshot = dispatcher.AutosaveNow();
        Assert.Null(dispatcher.AutosaveNow());

        Assert.NotNull(snapshot);
        Assert.Equal(Path.Combine(_folder.FullName, "projetos", "history"), Path.GetDirectoryName(snapshot));
        Assert.StartsWith("lab-", Path.GetFileName(snapshot), StringComparison.Ordinal);
        Assert.NotNull(dispatcher.AutosaveNow(force: true));
    }

    private BridgeDispatcher Dispatcher() => new(new BridgeOptions
    {
        Dialogs = _dialogs,
        Autosave = new AutosaveService(_folder.FullName, new StepClock()),
    });

    private static JsonNode Single(BridgeDispatcher dispatcher, string type, string payload, string expected) =>
        BridgeAssert.Event(Assert.Single(dispatcher.Handle(Command(type, payload))), expected);

    // Everything the schematic shows, without revision, document and history.
    private static string Picture(BridgeDispatcher dispatcher)
    {
        var state = dispatcher.Session.FullState();
        return JsonSerializer.Serialize(new { state.Components, state.Wires, state.Usage, state.Problems }, BridgeJson.Options);
    }

    internal sealed class FakeDialogs : IFileDialogs
    {
        public Queue<string> OpenPaths { get; } = new();

        public Queue<string> SavePaths { get; } = new();

        public List<string> Suggested { get; } = [];

        public bool Discard { get; set; } = true;

        public int DiscardQuestions { get; private set; }

        public string? PickOpenPath() => OpenPaths.TryDequeue(out var path) ? path : null;

        public string? PickSavePath(string suggestedFileName)
        {
            Suggested.Add(suggestedFileName);
            return SavePaths.TryDequeue(out var path) ? path : null;
        }

        public bool ConfirmDiscardChanges()
        {
            DiscardQuestions++;
            return Discard;
        }
    }

    /// <summary>A clock that moves one second each time it is read, so snapshot names differ.</summary>
    internal sealed class StepClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now = _now.AddSeconds(1);
    }
}
