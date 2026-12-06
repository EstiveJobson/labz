using System.Text;
using System.Text.Json;
using Labz.Core;
using Labz.Core.Modules;
using Labz.Core.Project;
using Labz.Core.Units;
using Labz.Modules.Circuits;
using Labz.Modules.Circuits.Editing;
using Labz.Modules.Circuits.Model;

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
    private readonly IFileDialogs? _dialogs;
    private readonly AutosaveService? _autosave;
    private long _nextId;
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
        var module = new CircuitsModule();
        _calculate = options.Calculate ?? ((model, token) => module.Calculate(model, token));
        Solver = options.Publish is null ? null : new SolveService(options.Publish, options.SolveDelay, _calculate);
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
            var current = (Session.Editor, Session.Editor.Version);
            if (_autosave is null || (!force && (_snapshot == current || !Session.Editor.IsDirty)))
            {
                return null;
            }

            var path = _autosave.Snapshot(Session.Project, Session.FilePath);
            if (path is not null)
            {
                _snapshot = current;
            }

            return path;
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
                return [Error(rejection!.ReplyTo, rejection.Code, rejection.Message)];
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
        catch (Exception)
        {
            return [Error(replyTo, ErrorCodes.InvalidAction, Strings.ActionFailed)];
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

                Session.Load(Session.TestSchematicDocument(payload.GetProperty("count").GetInt32()), null);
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
            case MessageTypes.SummarizeDiagnostics:
                var samples = payload.GetProperty("samplesMs").EnumerateArray().Select(sample => sample.GetDouble()).ToList();
                var summary = DiagnosticsSummary.Summarize(Text(payload, "kind"), samples);
                return [BridgeJson.Write(MessageTypes.DiagnosticsSummary, NextId(), command.Id, summary)];
            default:
                return [Error(command.Id, ErrorCodes.InvalidAction, Strings.ActionFailed)];
        }
    }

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
            Session.Load(LoadRef1(), null);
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
            return [Error(command.Id, ErrorCodes.InvalidAction, Strings.OpenUnreadable(name))];
        }

        var loaded = ProjectLoader.Load(text);
        if (loaded.Document is null)
        {
            return [Error(command.Id, ErrorCodes.InvalidAction, Strings.OpenFailed(name, loaded.Error ?? string.Empty))];
        }

        Session.Load(loaded.Document, path);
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
            Session.SaveFailed = true;
            var failed = BridgeJson.Write(MessageTypes.StatePatch, NextId(), null, Session.DocumentPatch());
            return [failed, Error(command.Id, ErrorCodes.InvalidAction, Strings.SaveFailed(Path.GetFileName(path)))];
        }

        Session.MarkSaved(path);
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
