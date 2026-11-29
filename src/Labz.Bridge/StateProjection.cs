using Labz.Core.Drawing;
using Labz.Modules.Circuits;

namespace Labz.Bridge;

public static class StateProjection
{
    public static StateChangedPayload Project(SchematicState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new StateChangedPayload
        {
            Components = state.Components.Select(ProjectComponent).ToArray(),
            Wires = ProjectWires(state),
            Nets = state.Nets.Select(ProjectNet).ToArray(),
            Problems = ProjectProblems(state),
        };
    }

    public static string WireId(SceneWire wire)
    {
        ArgumentNullException.ThrowIfNull(wire);
        if (!string.IsNullOrEmpty(wire.LeafComponentId) && !string.IsNullOrEmpty(wire.LeafPin))
        {
            return wire.NetId + ":" + wire.LeafComponentId + "." + wire.LeafPin;
        }

        return wire.NetId;
    }

    public static bool TrySplitWireId(string wireId, out string netId, out string? leafComponentId, out string? leafPin)
    {
        var colon = wireId.IndexOf(':');
        if (colon < 0)
        {
            netId = wireId;
            leafComponentId = null;
            leafPin = null;
            return netId.Length > 0;
        }

        netId = wireId[..colon];
        var rest = wireId[(colon + 1)..];
        var dot = rest.IndexOf('.');
        if (colon == 0 || dot <= 0 || dot >= rest.Length - 1)
        {
            leafComponentId = null;
            leafPin = null;
            return false;
        }

        leafComponentId = rest[..dot];
        leafPin = rest[(dot + 1)..];
        return leafComponentId.Length > 0 && leafPin.Length > 0;
    }

    private static ComponentView ProjectComponent(SchematicComponent component)
    {
        var definition = ComponentLibrary.Get(component.Type);
        var parameters = new List<ParamView>();
        foreach (var parameter in definition.Params)
        {
            if (component.Params.TryGetValue(parameter.Name, out var display))
            {
                parameters.Add(new ParamView { Name = parameter.Name, Display = display });
            }
        }

        var pins = definition.Symbol.Pins.Select(pin =>
        {
            var world = SymbolTransform.ToWorld(pin.Local, component.X, component.Y, component.Rotation);
            return new PinView { Name = pin.Name, X = world.X, Y = world.Y };
        }).ToArray();

        return new ComponentView
        {
            Id = component.Id,
            Type = component.Type,
            X = component.X,
            Y = component.Y,
            Rotation = SymbolTransform.Normalize(component.Rotation),
            Label = component.Id,
            Params = parameters,
            Pins = pins,
        };
    }

    private static IReadOnlyList<WireView> ProjectWires(SchematicState state)
    {
        var scene = SceneBuilder.Build(state, null, null);
        return scene.Wires.Select(wire => new WireView
        {
            Id = WireId(wire),
            NetId = wire.NetId,
            Endpoints = Endpoints(state, wire),
            Points = wire.Points.Select(point => new PointView { X = point.X, Y = point.Y }).ToArray(),
        }).ToArray();
    }

    private static IReadOnlyList<WireEndpointView> Endpoints(SchematicState state, SceneWire wire)
    {
        if (wire.LeafComponentId is not null && wire.LeafPin is not null)
        {
            return [new WireEndpointView { ComponentId = wire.LeafComponentId, Pin = wire.LeafPin }];
        }

        var net = state.Nets.FirstOrDefault(candidate => candidate.Id == wire.NetId);
        if (net is null)
        {
            return [];
        }

        return net.Connections
            .Select(connection => new WireEndpointView { ComponentId = connection.ComponentId, Pin = connection.Pin })
            .ToArray();
    }

    private static NetView ProjectNet(SchematicNet net) => new()
    {
        Id = net.Id,
        Connections = net.Connections
            .Select(connection => new WireEndpointView { ComponentId = connection.ComponentId, Pin = connection.Pin })
            .ToArray(),
    };

    private static IReadOnlyList<ProblemView> ProjectProblems(SchematicState state)
    {
        try
        {
            var circuit = CircuitMapper.ToCircuit(state);
            return CircuitDiagnostics.Check(circuit)
                .Select(problem => new ProblemView
                {
                    Message = problem.Message,
                    ComponentIds = problem.ComponentIds.ToArray(),
                })
                .ToArray();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            var message = string.IsNullOrWhiteSpace(exception.Message) ? Strings.ActionFailed : exception.Message;
            return [new ProblemView { Message = message, ComponentIds = [] }];
        }
    }
}
