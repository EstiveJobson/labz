using System.Text;
using System.Text.Json;
using Labz.Core;
using Labz.Core.Logging;
using Labz.Core.Modules;
using Labz.Core.Project;
using Labz.Core.Units;
using Labz.Modules.Circuits;
using Labz.Modules.Circuits.Assistant;
using Labz.Modules.Circuits.Editing;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Project;
using Labz.Modules.Circuits.Spice;
using Labz.Spice;

namespace Labz.Bridge;

/// <summary>
/// Turns one inbound message into the outbound messages that answer it. It never throws:
/// a refused message becomes an <c>error</c> event and the session stays as it was.
/// Edits answer with a <c>statePatch</c>; open, new, undo and redo answer with the whole
/// <c>stateChanged</c>, split into parts when it is larger than one message.
/// </summary>
public sealed class BridgeDispatcher
{
    public const string Ref1Example = "REF-1";
    public const string ProjectExtension = ".labz.json";

    private readonly Lock _gate = new();
    private readonly Func<BridgeCommand, BridgeSession, string, IReadOnlyList<string>>? _faultInjection;
    private readonly Func<CircuitModel, CancellationToken, ModuleCalculation> _calculate;
    private readonly SimulationService.Simulate _simulate;
    private readonly IFileDialogs? _dialogs;
    private readonly AutosaveService? _autosave;
    private readonly ILog _log;
    private long _nextId;
    private long _nextSimulationId;
    private long _nextAssistantRequest;
    private (CircuitEditor Editor, long Version)? _snapshot;

    public BridgeDispatcher(BridgeSession? session = null)
        : this(new BridgeOptions { Session = session })
    {
    }

    public BridgeDispatcher(BridgeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Session = options.Session ?? new BridgeSession();
        _faultInjection = options.FaultInjection;
        _dialogs = options.Dialogs;
        _autosave = options.Autosave;
        _log = options.Log ?? NullLog.Instance;
        var module = new CircuitsModule();
        _calculate = options.Calculate ?? ((model, token) => module.Calculate(model, token));
        Solver = options.Publish is null ? null : new SolveService(options.Publish, options.SolveDelay, _calculate, _log);
        if (options.Simulate is { } simulate)
        {
            _simulate = simulate;
        }
        else
        {
            var simulator = new CircuitSimulator(options.NgspicePath is null ? null : new NgspiceSession(options.NgspicePath));
            _simulate = simulator.Simulate;
        }

        Simulator = options.Publish is null ? null : new SimulationService(options.Publish, _simulate, _calculate, _log);
        Assistant = options.Assistant is null || options.Publish is null ? null : new AssistantService(options.Assistant, options.Publish, _log);
        if (_autosave is not null)
        {
            Session.AutosaveMinutes = _autosave.LoadMinutes();
        }
    }

    /// <summary>Raised, on the calling thread, after the autosave interval changes.</summary>
    public event EventHandler? AutosaveIntervalChanged;

    public BridgeSession Session { get; }

    /// <summary>The background solver, or null when there is no publisher to send results through.</summary>
    public SolveService? Solver { get; }

    /// <summary>The background simulator, or null when there is no publisher to send results through.</summary>
    public SimulationService? Simulator { get; }

    /// <summary>The Grok assistant, or null when the host gave no assistant options or no publisher (R6).</summary>
    public AssistantService? Assistant { get; }

    /// <summary>
    /// For app exit: cancels the simulation in flight and gives ngspice at most <paramref name="bound"/> to
    /// halt. ngspice is never unloaded while its thread runs (PR16-P2-crash); the process is ending anyway.
    /// </summary>
    public void Shutdown(TimeSpan bound)
    {
        Simulator?.Cancel();
        NgspiceSession.Shutdown(bound);
    }

    /// <summary>Handles one message from the web UI. Safe to call from any thread.</summary>
    public IReadOnlyList<string> Handle(string? text)
    {
        var intervalChanged = false;
        IReadOnlyList<string> replies;
        lock (_gate)
        {
            var minutes = Session.AutosaveMinutes;
            replies = HandleLocked(text);
            intervalChanged = minutes != Session.AutosaveMinutes;
        }

        if (intervalChanged)
        {
            AutosaveIntervalChanged?.Invoke(this, EventArgs.Empty);
        }

        return replies;
    }

    /// <summary>
    /// Writes an autosave snapshot if the circuit changed since the last one, or always when
    /// <paramref name="force"/> is set. Returns the snapshot path, or null if none was written.
    /// </summary>
    public string? AutosaveNow(bool force = false)
    {
        lock (_gate)
        {
            return SnapshotLocked(force);
        }
    }

    /// <summary>
    /// After an unexpected failure anywhere in the app (PKG-3): logs it and writes a snapshot of the
    /// project as it is now. Returns the snapshot path, or null if none could be written. Never throws.
    /// It waits at most <paramref name="wait"/> for the core: the failure may have happened on the UI
    /// thread while the core waits for that thread behind a file dialog.
    /// </summary>
    public string? RecordCrash(string code, Exception exception, TimeSpan? wait = null)
    {
        _log.Error(code, exception);
        if (!_gate.TryEnter(wait ?? TimeSpan.FromSeconds(2)))
        {
            _log.Event("autosave.emergency.busy");
            return null;
        }

        try
        {
            return EmergencySnapshotLocked();
        }
        finally
        {
            _gate.Exit();
        }
    }

    /// <summary>The REF-1 sample project, embedded from <c>samples/</c>.</summary>
    public static ProjectDocument LoadRef1()
    {
        using var stream = typeof(BridgeDispatcher).Assembly.GetManifestResourceStream("Labz.Bridge.REF-1.project.labz.json")
            ?? throw new InvalidOperationException("The REF-1 sample is not embedded.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var loaded = ProjectLoader.Load(reader.ReadToEnd());
        return loaded.Document ?? throw new InvalidOperationException("The embedded REF-1 sample does not load.");
    }

    private IReadOnlyList<string> HandleLocked(string? text)
    {
        string? replyTo = null;
        try
        {
            if (!BridgeReader.TryRead(text, out var command, out var rejection))
            {
                _log.Event("message.rejected." + rejection!.Code);
                return [Error(rejection.ReplyTo, rejection.Code, rejection.Message)];
            }

            replyTo = command!.Id;
            if (_faultInjection is not null)
            {
                return _faultInjection(command, Session, NextId());
            }

            return Execute(command);
        }
        catch (EditException exception)
        {
            return [Error(replyTo, ErrorCodes.InvalidAction, exception.Message)];
        }
        catch (Exception exception)
        {
            // An unexpected failure: keep a copy of the project before anything else can go wrong.
            _log.Error("dispatcher.failed", exception);
            var snapshot = EmergencySnapshotLocked();
            return [Error(replyTo, ErrorCodes.InvalidAction, snapshot is null ? Strings.ActionFailed : Strings.ActionFailedSnapshot)];
        }
    }

    private string? SnapshotLocked(bool force)
    {
        var current = (Session.Editor, Session.Editor.Version);
        if (_autosave is null || (!force && (_snapshot == current || !Session.Editor.IsDirty)))
        {
            return null;
        }

        var path = _autosave.Snapshot(Session.Project, Session.FilePath);
        if (path is null)
        {
            _log.Event("autosave.failed");
            return null;
        }

        _snapshot = current;
        _log.Event(force ? "autosave.emergency" : "autosave.saved");
        return path;
    }

    private string? EmergencySnapshotLocked()
    {
        try
        {
            return SnapshotLocked(force: true);
        }
        catch (Exception exception)
        {
            _log.Error("autosave.emergency.failed", exception);
            return null;
        }
    }

    private IReadOnlyList<string> Execute(BridgeCommand command)
    {
        var payload = command.Payload;
        var editor = Session.Editor;
        switch (command.Type)
        {
            case MessageTypes.Ping:
                return [BridgeJson.Write(MessageTypes.Pong, NextId(), command.Id, new PongPayload(CoreInfo.Version, BridgeContract.Version))];
            case MessageTypes.AddComponent:
                return Patch(command, editor.AddComponent(Text(payload, "componentType"), Number(payload, "x"), Number(payload, "y")));
            case MessageTypes.MoveComponent:
                var dragging = payload.TryGetProperty("dragging", out var flag) && flag.GetBoolean();
                return Patch(command, editor.MoveComponent(Text(payload, "componentId"), Number(payload, "x"), Number(payload, "y"), dragging));
            case MessageTypes.RotateComponent:
                return Patch(command, editor.RotateComponent(Text(payload, "componentId")));
            case MessageTypes.DeleteComponent:
                return Patch(command, editor.DeleteComponent(Text(payload, "componentId")));
            case MessageTypes.ConnectPins:
                return Patch(command, editor.ConnectPins(Pin(payload, "from"), Pin(payload, "to")));
            case MessageTypes.DeleteWire:
                return Patch(command, editor.DeleteWire(Text(payload, "wireId")));
            case MessageTypes.SetParam:
                return Patch(command, editor.SetParam(Text(payload, "componentId"), Text(payload, "name"), Text(payload, "text")));
            case MessageTypes.SetUsage:
                return Patch(command, editor.SetUsage(Text(payload, "target"), Text(payload, "text")));
            case MessageTypes.SetScenario:
                return SetScenario(command, Text(payload, "scenario"));
            case MessageTypes.Undo:
                editor.Undo();
                return Full(command);
            case MessageTypes.Redo:
                editor.Redo();
                return Full(command);
            case MessageTypes.RequestState:
                return Full(command);
            case MessageTypes.NewProject:
                if (!MayDiscard())
                {
                    return Unchanged(command);
                }

                Session.NewProject();
                Assistant?.ClearPending();
                _log.Event("project.new");
                return Full(command);
            case MessageTypes.OpenProject:
                return Open(command, payload.TryGetProperty("example", out var example) ? example.GetString() : null);
            case MessageTypes.SaveProject:
                return Save(command, payload.TryGetProperty("saveAs", out var saveAs) && saveAs.GetBoolean());
            case MessageTypes.SetAutosaveInterval:
                Session.AutosaveMinutes = ReadMinutes(Text(payload, "text"));
                _autosave?.SaveMinutes(Session.AutosaveMinutes);
                return DocumentPatch(command);
            case MessageTypes.GenerateTestSchematic:
                if (!MayDiscard())
                {
                    return Unchanged(command);
                }

                LoadProject(Session.TestSchematicDocument(payload.GetProperty("count").GetInt32()), null);
                return Full(command);
            case MessageTypes.RequestSolve when Solver is null:
                var solved = SolveService.Solve(SolveSnapshot(), Session.Revision, _calculate, CancellationToken.None);
                return [BridgeJson.Write(MessageTypes.SolveResult, NextId(), command.Id, solved)];
            case MessageTypes.RequestSolve:
                Solver.Schedule(SolveSnapshot(), Session.Revision, immediate: true);
                return [BridgeJson.Write(MessageTypes.SolveStatus, NextId(), command.Id, new SolveStatusPayload(Session.Revision, "scheduled"))];
            case MessageTypes.CancelSolve:
                var cancelled = Solver?.Cancel() ?? Session.Revision;
                return [BridgeJson.Write(MessageTypes.SolveStatus, NextId(), command.Id, new SolveStatusPayload(cancelled, "cancelled"))];
            case MessageTypes.RequestSimulation:
                return RequestSimulation(command, payload);
            case MessageTypes.CancelSimulation:
                return CancelSimulation(command);
            case MessageTypes.RequestAssistantStatus:
                return [BridgeJson.Write(MessageTypes.AssistantStatus, NextId(), command.Id, Assistant?.Status() ?? AssistantService.Off())];
            case MessageTypes.SetAssistantSettings:
                return SetAssistantSettings(command, payload);
            case MessageTypes.AskAssistant:
                return AskAssistant(command, payload);
            case MessageTypes.CancelAssistant:
                var stopped = Assistant?.Cancel() ?? throw new EditException(Strings.AssistantNothingToCancel);
                return [BridgeJson.Write(MessageTypes.AssistantProgress, NextId(), command.Id, stopped)];
            case MessageTypes.DecideProposal:
                return DecideProposal(command, payload.GetProperty("proposalId").GetInt64(), Text(payload, "decision") == "accept");
            case MessageTypes.SummarizeDiagnostics:
                var samples = payload.GetProperty("samplesMs").EnumerateArray().Select(sample => sample.GetDouble()).ToList();
                var summary = DiagnosticsSummary.Summarize(Text(payload, "kind"), samples);
                return [BridgeJson.Write(MessageTypes.DiagnosticsSummary, NextId(), command.Id, summary)];
            case MessageTypes.ReportUiError:
                // The page keeps its error details to itself; the log gets only the code (PKG-2).
                _log.Event("ui.failed");
                EmergencySnapshotLocked();
                return Unchanged(command);
            default:
                return [Error(command.Id, ErrorCodes.InvalidAction, Strings.ActionFailed)];
        }
    }

    /// <summary>
    /// Checks the settings first, so a bad one is refused with invalid_action and nothing starts (G8);
    /// then simulates a copy of the circuit in the background and replies with scheduled.
    /// </summary>
    private IReadOnlyList<string> RequestSimulation(BridgeCommand command, JsonElement payload)
    {
        var analysis = SimulationProjector.ParseAnalysis(Text(payload, "analysis"));
        var settings = payload.GetProperty("settings").EnumerateObject()
            .ToDictionary(setting => setting.Name, setting => setting.Value.GetString() ?? string.Empty, StringComparer.Ordinal);
        var request = new SimulationRequest(analysis, settings);
        var mapped = CircuitProjectMapper.Map(SolveSnapshot());
        if (mapped.Model is null)
        {
            throw new EditException(Strings.ActionFailed);
        }

        var (parsed, problems) = SimulationSettings.Parse(request, mapped.Model);
        if (parsed is null)
        {
            throw new EditException(problems[0]);
        }

        var simulationId = ++_nextSimulationId;
        var revision = Session.Revision;
        if (Simulator is null)
        {
            var result = SimulationService.SimulateNow(simulationId, revision, mapped.Model, request, _simulate, _calculate, null, CancellationToken.None);
            var final = new SimulationProgressPayload(simulationId, revision, result.Analysis, result.Status);
            return [.. SimulationService.Split(result, NextId, command.Id), BridgeJson.Write(MessageTypes.SimulationProgress, NextId(), command.Id, final)];
        }

        Simulator.Schedule(simulationId, revision, mapped.Model, request);
        var scheduled = new SimulationProgressPayload(simulationId, revision, SimulationProjector.AnalysisName(analysis), "scheduled");
        return [BridgeJson.Write(MessageTypes.SimulationProgress, NextId(), command.Id, scheduled)];
    }

    /// <summary>Stops the simulation in flight. The project is not touched, so its revision stays (SIM-7).</summary>
    private IReadOnlyList<string> CancelSimulation(BridgeCommand command)
    {
        var cancelled = Simulator?.Cancel();
        if (cancelled is null)
        {
            throw new EditException(Strings.SimNothingToCancel);
        }

        return [BridgeJson.Write(MessageTypes.SimulationProgress, NextId(), command.Id, cancelled)];
    }

    /// <summary>Saves or removes the key and picks the model. The reply never holds the key (BRG-6).</summary>
    private IReadOnlyList<string> SetAssistantSettings(BridgeCommand command, JsonElement payload)
    {
        if (Assistant is null)
        {
            throw new EditException(Strings.AssistantOff);
        }

        var key = payload.TryGetProperty("key", out var typed) ? typed.GetString() : null;
        var clear = payload.TryGetProperty("clearKey", out var flag) && flag.GetBoolean();
        var model = payload.TryGetProperty("model", out var picked) ? picked.GetString() : null;
        var status = Assistant.ApplySettings(key, clear, model);
        return [BridgeJson.Write(MessageTypes.AssistantStatus, NextId(), command.Id, status)];
    }

    /// <summary>Sends an idea or a question about a copy of the project; replies scheduled, or unavailable in pt-BR (AI-8).</summary>
    private IReadOnlyList<string> AskAssistant(BridgeCommand command, JsonElement payload)
    {
        var mode = Text(payload, "mode");
        AssistantProgressPayload progress;
        if (Assistant is null)
        {
            progress = new AssistantProgressPayload(++_nextAssistantRequest, mode, "unavailable", Strings.AssistantOff);
        }
        else
        {
            var snapshot = ProjectLoader.Load(ProjectLoader.Save(Session.Project)).Document ?? SolveSnapshot();
            progress = Assistant.Ask(mode, Text(payload, "text"), snapshot);
        }

        return [BridgeJson.Write(MessageTypes.AssistantProgress, NextId(), command.Id, progress)];
    }

    /// <summary>
    /// Accepts or rejects a proposal, all or nothing (AI-7). A change is read again against the project as it is
    /// now, applied as one undo step with history source grok, and recalculated; a circuit opens as a new project.
    /// Rejecting changes nothing.
    /// </summary>
    private IReadOnlyList<string> DecideProposal(BridgeCommand command, long proposalId, bool accept)
    {
        var pending = Assistant?.Find(proposalId);
        if (pending is null)
        {
            return [Updated(command, proposalId, "stale", Strings.ProposalUnknown)];
        }

        if (!accept)
        {
            Assistant!.Remove(proposalId);
            _log.Event("assistant.proposal.rejected");
            return [Updated(command, proposalId, "rejected")];
        }

        var at = Assistant!.Now;
        if (pending.Circuit is { } circuit)
        {
            if (!MayDiscard())
            {
                return Unchanged(command);
            }

            Assistant.Remove(proposalId);
            var name = Strings.IdeaProjectName(StateProjector.Clip(pending.Idea, 60));
            LoadProject(AssistantHistory.NewProject(circuit, pending.Idea, name, Guid.NewGuid().ToString(), at), null);
            _log.Event("assistant.proposal.accepted");
            return [.. Full(command), Updated(command, proposalId, "accepted")];
        }

        Assistant.Remove(proposalId);
        var read = ChangeProposalReader.Read(pending.ChangeReply, Session.Editor.Circuit);
        if (read.Proposal is not { } proposal)
        {
            _log.Event("assistant.proposal.stale");
            return [Updated(command, proposalId, "stale", Strings.ProposalStale(read.Reasons[0].Message))];
        }

        // The values still fit, but the answer was about another project or another circuit: moving a
        // component changes neither, any other edit does (PR17-P2-1).
        if (pending.ProjectId != Session.Project.Id || pending.CircuitHash != CircuitFingerprint.Of(Session.Project.Modules.Circuits))
        {
            _log.Event("assistant.proposal.stale");
            return [Updated(command, proposalId, "stale", Strings.ProposalStale(Strings.ProposalProjectChanged))];
        }

        var scope = Session.Editor.ApplyParams([.. proposal.Changes.Select(change => (change.ComponentId, change.Parameter, change.To))]);
        AssistantHistory.RecordChanges(Session.Project, proposal.Changes, at);
        _log.Event("assistant.proposal.accepted");
        return [.. Patch(command, scope), Updated(command, proposalId, "accepted")];
    }

    /// <summary>Sets S1 and S2 for a REF-1 scenario in one undo step (PR15-P3-11).</summary>
    private IReadOnlyList<string> SetScenario(BridgeCommand command, string scenario)
    {
        if (!Ref1Scenarios.Apply(Session.Project.Id, Session.Editor.Circuit) || Ref1Scenarios.StatesOf(scenario) is not { } states)
        {
            throw new EditException(Strings.ScenarioUnavailable);
        }

        return Patch(command, Session.Editor.ApplyParams([("S1", "state", states.S1), ("S2", "state", states.S2)]));
    }

    /// <summary>Replaces the project; proposals about the previous one are forgotten (PR17-P2-1).</summary>
    private void LoadProject(ProjectDocument project, string? path)
    {
        Session.Load(project, path);
        Assistant?.ClearPending();
    }

    private string Updated(BridgeCommand command, long proposalId, string status, string? message = null) =>
        BridgeJson.Write(MessageTypes.ProposalUpdated, NextId(), command.Id, new ProposalUpdatedPayload(proposalId, status, message));

    private IReadOnlyList<string> Open(BridgeCommand command, string? example)
    {
        if (example is null && _dialogs is null)
        {
            return [Error(command.Id, ErrorCodes.InvalidAction, Strings.FilesUnavailable)];
        }

        if (!MayDiscard())
        {
            return Unchanged(command);
        }

        if (example == Ref1Example)
        {
            LoadProject(LoadRef1(), null);
            _log.Event("project.opened.example");
            return Full(command);
        }

        var path = _dialogs!.PickOpenPath();
        if (path is null)
        {
            return Unchanged(command);
        }

        var name = Path.GetFileName(path);
        string text;
        try
        {
            text = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _log.Error("project.open.unreadable", exception);
            return [Error(command.Id, ErrorCodes.InvalidAction, Strings.OpenUnreadable(name))];
        }

        var loaded = ProjectLoader.Load(text);
        if (loaded.Document is null)
        {
            _log.Event("project.open.refused." + loaded.Status.ToString().ToLowerInvariant());
            return [Error(command.Id, ErrorCodes.InvalidAction, Strings.OpenFailed(name, loaded.Error ?? string.Empty))];
        }

        LoadProject(loaded.Document, path);
        _log.Event("project.opened");
        return Full(command);
    }

    private IReadOnlyList<string> Save(BridgeCommand command, bool saveAs)
    {
        if (_dialogs is null)
        {
            return [Error(command.Id, ErrorCodes.InvalidAction, Strings.FilesUnavailable)];
        }

        var path = Session.FilePath;
        if (saveAs || path is null)
        {
            path = _dialogs.PickSavePath(SuggestedFileName(Session.Project.Name));
            if (path is null)
            {
                return Unchanged(command);
            }
        }

        try
        {
            AutosaveService.WriteAtomically(path, ProjectLoader.Save(Session.Project));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _log.Error("project.save.failed", exception);
            Session.SaveFailed = true;
            var failed = BridgeJson.Write(MessageTypes.StatePatch, NextId(), null, Session.DocumentPatch());
            return [failed, Error(command.Id, ErrorCodes.InvalidAction, Strings.SaveFailed(Path.GetFileName(path)))];
        }

        Session.MarkSaved(path);
        _log.Event("project.saved");
        return DocumentPatch(command);
    }

    // Before new or open, unsaved changes are dropped only if the person agrees. With no dialogs
    // (tests, or a host without them) the autosave snapshots are the safety net.
    private bool MayDiscard() => _dialogs is null || !Session.Editor.IsDirty || _dialogs.ConfirmDiscardChanges();

    private static int ReadMinutes(string text)
    {
        var value = text.Trim();
        double minutes;
        try
        {
            minutes = value.Any(char.IsLetter)
                ? QuantityParser.Parse(value, Dimension.Time).In(KnownUnits.Minute)
                : QuantityParser.Parse(value, Dimension.None).Value;
        }
        catch (QuantityFormatException exception)
        {
            throw new EditException(Strings.AutosaveBadText(exception.Message));
        }

        if (minutes != Math.Round(minutes) || minutes is < AutosaveService.MinMinutes or > AutosaveService.MaxMinutes)
        {
            throw new EditException(Strings.AutosaveRange);
        }

        return (int)minutes;
    }

    private static string SuggestedFileName(string projectName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string([.. projectName.Trim().Select(character => invalid.Contains(character) ? '_' : character)]);
        return (name.Length == 0 ? Strings.UntitledProject : name) + ProjectExtension;
    }

    private IReadOnlyList<string> Patch(BridgeCommand command, EditScope scope)
    {
        var patch = BridgeJson.Write(MessageTypes.StatePatch, NextId(), command.Id, Session.Patch(scope));

        // A patch has no parts. One that would pass the cap, such as a merge of two large nets,
        // is answered with the whole picture instead, which can be split.
        if (Encoding.UTF8.GetByteCount(patch) > BridgeContract.MaxMessageBytes)
        {
            return Full(command);
        }

        Solver?.Schedule(SolveSnapshot(), Session.Revision);
        return [patch];
    }

    private IReadOnlyList<string> DocumentPatch(BridgeCommand command) =>
        [BridgeJson.Write(MessageTypes.StatePatch, NextId(), command.Id, Session.DocumentPatch())];

    // A cancelled dialog changes nothing; the reply still answers the command.
    private IReadOnlyList<string> Unchanged(BridgeCommand command) =>
        [BridgeJson.Write(MessageTypes.StatePatch, NextId(), command.Id, new StatePatchPayload(Session.Revision))];

    /// <summary>A copy of the circuit that later edits cannot touch, for a background solve.</summary>
    private ProjectDocument SolveSnapshot() => new()
    {
        Id = Session.Project.Id,
        Name = Session.Project.Name,
        CreatedAt = Session.Project.CreatedAt,
        Modules = new ProjectModules { Circuits = CircuitCloner.Clone(Session.Project.Modules.Circuits) },
    };

    private IReadOnlyList<string> Full(BridgeCommand command)
    {
        var state = Session.FullState();
        Solver?.Schedule(SolveSnapshot(), Session.Revision);
        return MessageSplitter.Write(
            MessageTypes.StateChanged,
            NextId,
            command.Id,
            [state.Components, state.Wires, state.Problems],
            (part, arrays) => part is null ? state : state with
            {
                Part = part,
                Components = [.. arrays[0].Cast<ComponentView>()],
                Wires = [.. arrays[1].Cast<WireView>()],
                Problems = [.. arrays[2].Cast<ProblemView>()],
            });
    }

    private static string Text(JsonElement payload, string name) => payload.GetProperty(name).GetString()!;

    private static double Number(JsonElement payload, string name) => payload.GetProperty(name).GetDouble();

    private static PinRef Pin(JsonElement payload, string name)
    {
        var pin = payload.GetProperty(name);
        return new PinRef(Text(pin, "componentId"), Text(pin, "pin"));
    }

    private string Error(string? replyTo, string code, string message) =>
        BridgeJson.Write(MessageTypes.Error, NextId(), replyTo, new ErrorPayload(code, message));

    private string NextId() => $"core-{++_nextId}";
}
