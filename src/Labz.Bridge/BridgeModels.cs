namespace Labz.Bridge;

public abstract record BridgeCommand(string Id);

public sealed record AddComponentCommand(string Id, string ComponentType, double X, double Y) : BridgeCommand(Id);

public sealed record MoveComponentCommand(string Id, string ComponentId, double X, double Y) : BridgeCommand(Id);

public sealed record DeleteComponentCommand(string Id, string ComponentId) : BridgeCommand(Id);

public sealed record ConnectPinsCommand(
    string Id,
    string FromComponentId,
    string FromPin,
    string ToComponentId,
    string ToPin) : BridgeCommand(Id);

public sealed record DeleteWireCommand(string Id, string WireId) : BridgeCommand(Id);

public sealed record RequestSolveCommand(string Id) : BridgeCommand(Id);

public sealed class ParamView
{
    public required string Name { get; init; }

    public required string Display { get; init; }
}

public sealed class PinView
{
    public required string Name { get; init; }

    public double X { get; init; }

    public double Y { get; init; }
}

public sealed class ComponentView
{
    public required string Id { get; init; }

    public required string Type { get; init; }

    public double X { get; init; }

    public double Y { get; init; }

    public int Rotation { get; init; }

    public required string Label { get; init; }

    public required IReadOnlyList<ParamView> Params { get; init; }

    public required IReadOnlyList<PinView> Pins { get; init; }
}

public sealed class WireEndpointView
{
    public required string ComponentId { get; init; }

    public required string Pin { get; init; }
}

public sealed class PointView
{
    public double X { get; init; }

    public double Y { get; init; }
}

public sealed class WireView
{
    public required string Id { get; init; }

    public required string NetId { get; init; }

    public required IReadOnlyList<WireEndpointView> Endpoints { get; init; }

    public required IReadOnlyList<PointView> Points { get; init; }
}

public sealed class NetView
{
    public required string Id { get; init; }

    public required IReadOnlyList<WireEndpointView> Connections { get; init; }
}

public sealed class ProblemView
{
    public required string Message { get; init; }

    public required IReadOnlyList<string> ComponentIds { get; init; }
}

public sealed class StateChangedPayload
{
    public required IReadOnlyList<ComponentView> Components { get; init; }

    public required IReadOnlyList<WireView> Wires { get; init; }

    public required IReadOnlyList<NetView> Nets { get; init; }

    public required IReadOnlyList<ProblemView> Problems { get; init; }
}

public sealed class StatePatchPayload
{
    public IReadOnlyList<ComponentView>? Components { get; init; }

    public IReadOnlyList<string>? RemovedComponentIds { get; init; }

    public IReadOnlyList<WireView>? Wires { get; init; }

    public IReadOnlyList<string>? RemovedWireIds { get; init; }

    public IReadOnlyList<NetView>? Nets { get; init; }

    public IReadOnlyList<string>? RemovedNetIds { get; init; }

    public IReadOnlyList<ProblemView>? Problems { get; init; }
}

public sealed class QuantityView
{
    public required string Id { get; init; }

    public double Value { get; init; }

    public required string Unit { get; init; }

    public required string ResultId { get; init; }

    public required string Display { get; init; }
}

public sealed class SolveResultPayload
{
    public required IReadOnlyList<QuantityView> Nodes { get; init; }

    public required IReadOnlyList<QuantityView> Components { get; init; }
}

public sealed class ErrorPayload
{
    public required string Message { get; init; }

    public required string Code { get; init; }
}
