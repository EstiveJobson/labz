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
        try
        {
            switch (command)
            {
                case AddComponentCommand add:
                    Schematic.Place(add.ComponentType, add.X, add.Y);
                    return [StateChangedEvent(add.Id)];
                case MoveComponentCommand move:
                    Schematic.Move(move.ComponentId, move.X, move.Y);
                    return [StateChangedEvent(move.Id)];
                case DeleteComponentCommand delete:
                    Schematic.Delete(delete.ComponentId);
                    return [StateChangedEvent(delete.Id)];
                case ConnectPinsCommand connect:
                    Schematic.ConnectPins(
                        connect.FromComponentId,
                        connect.FromPin,
                        connect.ToComponentId,
                        connect.ToPin);
                    return [StateChangedEvent(connect.Id)];
                case DeleteWireCommand wire:
                    DeleteExistingWire(wire.WireId);
                    return [StateChangedEvent(wire.Id)];
                case RequestSolveCommand solve:
                    return Solve(solve.Id);
                default:
                    throw new InvalidOperationException($"Unhandled bridge command '{command.GetType().Name}'.");
            }
        }
        catch (Exception exception) when (exception is ArgumentException or CircuitSolverException)
        {
            before.Restore(Schematic.State);
            var message = string.IsNullOrWhiteSpace(exception.Message) ? Strings.ActionFailed : exception.Message;
            return [ErrorEvent(command.Id, BridgeKinds.InvalidAction, message)];
        }
    }

    public string StateChangedEvent(string? replyTo = null) =>
        Write("stateChanged", replyTo, StateProjection.Project(Schematic.State));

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
            return [stateEvent, ErrorEvent(replyTo, BridgeKinds.InvalidAction, exception.Message)];
        }

        var problems = CircuitDiagnostics.Check(circuit);
        if (problems.Count > 0)
        {
            return [stateEvent, ErrorEvent(replyTo, BridgeKinds.InvalidAction, problems[0].Message)];
        }

        try
        {
            var solution = new DcSolver().Solve(circuit, CircuitMapper.ToEnergy(Schematic.State));
            var payload = SolveProjection.Project(Schematic.State, solution, SignificantDigits);
            return [stateEvent, Write("solveResult", replyTo, payload)];
        }
        catch (CircuitSolverException exception)
        {
            return [stateEvent, ErrorEvent(replyTo, BridgeKinds.InvalidAction, exception.Message)];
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
