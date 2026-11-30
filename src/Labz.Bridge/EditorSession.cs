using Labz.Core.Project;
using Labz.Modules.Circuits;

namespace Labz.Bridge;

/// <summary>
/// In-memory editor session. The host passes raw JSON in and posts the returned JSON events back.
/// All circuit edits go through <see cref="SchematicSession"/>.
/// </summary>
public sealed class EditorSession
{
    private readonly TimeProvider _clock;
    private StateChangedPayload? _picture;

    private EditorSession(SchematicSession schematic, TimeProvider clock)
    {
        Schematic = schematic;
        _clock = clock;
    }

    public SchematicSession Schematic { get; private set; }

    public string? Folder { get; private set; }

    public int SignificantDigits { get; set; } = UserSettings.DefaultSignificantDigits;

    public static EditorSession CreateBlank(TimeProvider? clock = null)
    {
        var time = clock ?? TimeProvider.System;
        var schematic = SchematicSession.CreateBlank(Strings.BlankName, time.GetUtcNow(), clock: time);
        return new EditorSession(schematic, time);
    }

    public static EditorSession FromDocument(ProjectDocument document, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var time = clock ?? TimeProvider.System;
        return new EditorSession(SchematicSession.FromDocument(document, time), time);
    }

    public static EditorSession Open(string folder, TimeProvider? clock = null)
    {
        var opened = ProjectStore.Open(folder);
        if (opened.Document is null)
        {
            throw new InvalidOperationException(opened.Error ?? Strings.ActionFailed);
        }

        var session = FromDocument(opened.Document, clock);
        session.Folder = folder;
        return session;
    }

    public void LoadDocument(ProjectDocument document, string? folder)
    {
        ArgumentNullException.ThrowIfNull(document);
        Schematic = SchematicSession.FromDocument(document, _clock);
        Folder = folder;
        _picture = null;
    }

    public void Save(string folder)
    {
        ProjectStore.Save(folder, Schematic.ToDocument());
        Folder = folder;
    }

    public SchematicMemento Capture() => Schematic.State.Capture();

    public IReadOnlyList<string> Handle(string json)
    {
        if (!BridgeReader.TryRead(json, out var command, out var errorJson) || command is null)
        {
            return [errorJson ?? ErrorEvent(null, BridgeKinds.MalformedJson, Strings.MalformedJson)];
        }

        var before = Schematic.State.Capture();
        var undoStamp = Schematic.UndoStamp;
        try
        {
            switch (command)
            {
                case AddComponentCommand add:
                    Schematic.Place(add.ComponentType, add.X, add.Y);
                    return [PatchEvent(add.Id, movedComponentId: null)];
                case MoveComponentCommand move:
                    if (UnknownComponent(move.ComponentId) is { } unknownMove)
                    {
                        return [ErrorEvent(move.Id, BridgeKinds.InvalidAction, unknownMove)];
                    }

                    Schematic.Move(move.ComponentId, move.X, move.Y);
                    return [PatchEvent(move.Id, move.ComponentId)];
                case DeleteComponentCommand delete:
                    if (UnknownComponent(delete.ComponentId) is { } unknownDelete)
                    {
                        return [ErrorEvent(delete.Id, BridgeKinds.InvalidAction, unknownDelete)];
                    }

                    Schematic.Delete(delete.ComponentId);
                    return [PatchEvent(delete.Id, movedComponentId: null)];
                case ConnectPinsCommand connect:
                    if (UnknownPin(connect.FromComponentId, connect.FromPin) is { } unknownFrom)
                    {
                        return [ErrorEvent(connect.Id, BridgeKinds.InvalidAction, unknownFrom)];
                    }

                    if (UnknownPin(connect.ToComponentId, connect.ToPin) is { } unknownTo)
                    {
                        return [ErrorEvent(connect.Id, BridgeKinds.InvalidAction, unknownTo)];
                    }

                    Schematic.ConnectPins(
                        connect.FromComponentId,
                        connect.FromPin,
                        connect.ToComponentId,
                        connect.ToPin);
                    return [PatchEvent(connect.Id, movedComponentId: null)];
                case DeleteWireCommand wire:
                    DeleteExistingWire(wire.WireId);
                    return [PatchEvent(wire.Id, movedComponentId: null)];
                case RequestSolveCommand solve:
                    return Solve(solve.Id);
                default:
                    throw new InvalidOperationException($"Unhandled bridge command '{command.GetType().Name}'.");
            }
        }
        catch (Exception exception)
        {
            before.Restore(Schematic.State);
            if (Schematic.UndoStamp != undoStamp)
            {
                Schematic.DiscardNewestUndo();
            }

            return [ErrorEvent(command.Id, BridgeKinds.InvalidAction, FailureMessage(exception))];
        }
    }

    public static string ForDisplay(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || !IsUserText(message))
        {
            return Strings.ActionFailed;
        }

        return message;
    }

    private static string FailureMessage(Exception exception)
    {
        if (exception is CircuitSolverException or ArgumentException)
        {
            return ForDisplay(exception.Message);
        }

        return Strings.ActionFailed;
    }

    private static bool IsUserText(string message) =>
        !message.Contains("(Parameter", StringComparison.Ordinal)
        && !message.Contains(".NET", StringComparison.Ordinal)
        && message.Any(character => character > 127);

    private string? UnknownComponent(string componentId) =>
        Schematic.State.Find(componentId) is null ? Strings.UnknownComponent(componentId) : null;

    private string? UnknownPin(string componentId, string pin)
    {
        if (UnknownComponent(componentId) is { } missing)
        {
            return missing;
        }

        var component = Schematic.State.Find(componentId);
        if (component is null || !ComponentLibrary.Get(component.Type).Pins.Contains(pin, StringComparer.Ordinal))
        {
            return Strings.UnknownPin(componentId, pin);
        }

        return null;
    }

    public string StateChangedEvent(string? replyTo = null)
    {
        _picture = StateProjection.Project(Schematic.State);
        return Write("stateChanged", replyTo, _picture);
    }

    private string PatchEvent(string replyTo, string? movedComponentId)
    {
        StatePatchPayload patch;
        StateChangedPayload next;
        if (movedComponentId is not null && _picture is not null)
        {
            patch = StateProjection.ProjectMove(Schematic.State, movedComponentId, _picture);
            next = StateProjection.Apply(_picture, patch);
        }
        else
        {
            next = StateProjection.Project(Schematic.State);
            patch = _picture is null ? StateProjection.AsPatch(next) : StateProjection.Diff(_picture, next);
        }

        var json = Write("statePatch", replyTo, patch);
        _picture = next;
        return json;
    }

    public static string ErrorEvent(string? replyTo, string code, string message) =>
        Write("error", replyTo, new ErrorPayload { Message = message, Code = code });

    public static string ActionFailedMessage => Strings.ActionFailed;

    private IReadOnlyList<string> Solve(string replyTo)
    {
        var stateEvent = StateChangedEvent(replyTo);
        CircuitModel circuit;
        try
        {
            circuit = CircuitMapper.ToCircuit(Schematic.State);
        }
        catch (ArgumentException exception)
        {
            return [stateEvent, ErrorEvent(replyTo, BridgeKinds.InvalidAction, ForDisplay(exception.Message))];
        }

        var problems = CircuitDiagnostics.Check(circuit);
        if (problems.Count > 0)
        {
            return [stateEvent, ErrorEvent(replyTo, BridgeKinds.InvalidAction, ForDisplay(problems[0].Message))];
        }

        try
        {
            var solution = new DcSolver().Solve(circuit, CircuitMapper.ToEnergy(Schematic.State));
            var payload = SolveProjection.Project(Schematic.State, solution, SignificantDigits);
            return [stateEvent, Write("solveResult", replyTo, payload)];
        }
        catch (CircuitSolverException exception)
        {
            return [stateEvent, ErrorEvent(replyTo, BridgeKinds.InvalidAction, ForDisplay(exception.Message))];
        }
    }

    private void DeleteExistingWire(string wireId)
    {
        if (!StateProjection.TrySplitWireId(wireId, out var netId, out var leafComponentId, out var leafPin))
        {
            throw new ArgumentException(Strings.UnknownWire(wireId));
        }

        var known = SceneBuilder.Build(Schematic.State, null, null).Wires
            .Select(StateProjection.WireId)
            .ToHashSet(StringComparer.Ordinal);
        if (!known.Contains(wireId))
        {
            throw new ArgumentException(Strings.UnknownWire(wireId));
        }

        Schematic.DeleteWire(netId, leafComponentId, leafPin);
    }

    private static string Write<T>(string type, string? replyTo, T payload) =>
        BridgeJson.Write(new BridgeEnvelope<T>
        {
            Type = type,
            Id = Guid.NewGuid().ToString("N"),
            ReplyTo = replyTo,
            Payload = payload,
        });
}
