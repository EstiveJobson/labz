using System.Text;
using System.Text.Json;
using Labz.Core;
using Labz.Core.Modules;
using Labz.Core.Project;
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

    private readonly Lock _gate = new();
    private readonly Func<BridgeCommand, BridgeSession, string, IReadOnlyList<string>>? _faultInjection;
    private readonly Func<CircuitModel, CancellationToken, ModuleCalculation> _calculate;
    private long _nextId;

    public BridgeDispatcher(BridgeSession? session = null)
        : this(session, null)
    {
    }

    /// <summary>
    /// A dispatcher that also recalculates in the background after each edit and sends
    /// <c>solveStatus</c> and <c>solveResult</c> through <paramref name="publish"/>.
    /// </summary>
    public BridgeDispatcher(BridgeSession? session, Action<string>? publish, TimeSpan? solveDelay = null)
        : this(session, null, publish, solveDelay, null)
    {
    }

    // Tests use the fault hook to prove an unexpected exception never escapes, and the calculation
    // hook to stand in for a slow solve.
    internal BridgeDispatcher(
        BridgeSession? session,
        Func<BridgeCommand, BridgeSession, string, IReadOnlyList<string>>? faultInjection,
        Action<string>? publish = null,
        TimeSpan? solveDelay = null,
        Func<CircuitModel, CancellationToken, ModuleCalculation>? calculate = null)
    {
        Session = session ?? new BridgeSession();
        _faultInjection = faultInjection;
        var module = new CircuitsModule();
        _calculate = calculate ?? ((model, token) => module.Calculate(model, token));
        Solver = publish is null ? null : new SolveService(publish, solveDelay, _calculate);
    }

    public BridgeSession Session { get; }

    /// <summary>The background solver, or null when there is no publisher to send results through.</summary>
    public SolveService? Solver { get; }

    /// <summary>Handles one message from the web UI. Safe to call from any thread.</summary>
    public IReadOnlyList<string> Handle(string? text)
    {
        lock (_gate)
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
            case MessageTypes.NewProject:
                Session.NewProject();
                return Full(command);
            case MessageTypes.OpenProject when payload.TryGetProperty("example", out var example) && example.GetString() == Ref1Example:
                Session.Load(LoadRef1(), null);
                return Full(command);
            case MessageTypes.GenerateTestSchematic:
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
            default:
                return [Error(command.Id, ErrorCodes.InvalidAction, Strings.ActionFailed)];
        }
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
