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

    public static StatePatchPayload ProjectMove(SchematicState state, string componentId, StateChangedPayload picture)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(picture);
        var component = state.Find(componentId)
            ?? throw new ArgumentException(Strings.UnknownComponent(componentId));
        var wires = SceneBuilder.WiresTouching(state, componentId).Select(wire => ToWire(state, wire)).ToArray();
        var touched = new HashSet<string>(StringComparer.Ordinal);
        foreach (var net in state.Nets)
        {
            foreach (var connection in net.Connections)
            {
                if (string.Equals(connection.ComponentId, componentId, StringComparison.Ordinal))
                {
                    touched.Add(net.Id);
                    break;
                }
            }
        }

        var live = new HashSet<string>(wires.Select(wire => wire.Id), StringComparer.Ordinal);
        var removed = picture.Wires
            .Where(wire => touched.Contains(wire.NetId) && !live.Contains(wire.Id))
            .Select(wire => wire.Id)
            .ToArray();
        return new StatePatchPayload
        {
            Components = [ProjectComponent(component)],
            Wires = wires.Length == 0 ? null : wires,
            RemovedWireIds = removed.Length == 0 ? null : removed,
        };
    }

    public static StatePatchPayload AsPatch(StateChangedPayload picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return new StatePatchPayload
        {
            Components = picture.Components,
            Wires = picture.Wires,
            Nets = picture.Nets,
            Problems = picture.Problems,
        };
    }

    public static StateChangedPayload Apply(StateChangedPayload picture, StatePatchPayload patch)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(patch);
        return new StateChangedPayload
        {
            Components = Merge(picture.Components, patch.Components, patch.RemovedComponentIds, component => component.Id),
            Wires = Merge(picture.Wires, patch.Wires, patch.RemovedWireIds, wire => wire.Id),
            Nets = Merge(picture.Nets, patch.Nets, patch.RemovedNetIds, net => net.Id),
            Problems = patch.Problems ?? picture.Problems,
        };
    }

    public static StatePatchPayload Diff(StateChangedPayload before, StateChangedPayload after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var components = Changed(before.Components, after.Components, component => component.Id, SameComponent);
        var wires = Changed(before.Wires, after.Wires, wire => wire.Id, SameWire);
        var nets = Changed(before.Nets, after.Nets, net => net.Id, SameNet);
        return new StatePatchPayload
        {
            Components = components.Upsert,
            RemovedComponentIds = components.Removed,
            Wires = wires.Upsert,
            RemovedWireIds = wires.Removed,
            Nets = nets.Upsert,
            RemovedNetIds = nets.Removed,
            Problems = SameProblems(before.Problems, after.Problems) ? null : after.Problems,
        };
    }

    private static IReadOnlyList<WireView> ProjectWires(SchematicState state)
    {
        var scene = SceneBuilder.Build(state, null, null);
        return scene.Wires.Select(wire => ToWire(state, wire)).ToArray();
    }

    private static WireView ToWire(SchematicState state, SceneWire wire) => new()
    {
        Id = WireId(wire),
        NetId = wire.NetId,
        Endpoints = Endpoints(state, wire),
        Points = wire.Points.Select(point => new PointView { X = point.X, Y = point.Y }).ToArray(),
    };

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
                    Message = EditorSession.ForDisplay(problem.Message),
                    ComponentIds = problem.ComponentIds.ToArray(),
                })
                .ToArray();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return [new ProblemView { Message = EditorSession.ForDisplay(exception.Message), ComponentIds = [] }];
        }
    }

    private readonly record struct ChangeSet<T>(IReadOnlyList<T>? Upsert, IReadOnlyList<string>? Removed);

    private static ChangeSet<T> Changed<T>(
        IReadOnlyList<T> before,
        IReadOnlyList<T> after,
        Func<T, string> id,
        Func<T, T, bool> same)
    {
        var previous = before.ToDictionary(id, StringComparer.Ordinal);
        var live = new HashSet<string>(StringComparer.Ordinal);
        var upsert = new List<T>();
        foreach (var item in after)
        {
            var key = id(item);
            live.Add(key);
            if (!previous.TryGetValue(key, out var existing) || !same(existing, item))
            {
                upsert.Add(item);
            }
        }

        var removed = before.Select(id).Where(key => !live.Contains(key)).ToArray();
        return new ChangeSet<T>(upsert.Count == 0 ? null : upsert, removed.Length == 0 ? null : removed);
    }

    private static IReadOnlyList<T> Merge<T>(
        IReadOnlyList<T> current,
        IReadOnlyList<T>? upsert,
        IReadOnlyList<string>? removed,
        Func<T, string> id)
    {
        if (upsert is null && removed is null)
        {
            return current;
        }

        var remove = removed is null ? null : new HashSet<string>(removed, StringComparer.Ordinal);
        var replace = upsert?.ToDictionary(id, StringComparer.Ordinal);
        var result = new List<T>(current.Count + (upsert?.Count ?? 0));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in current)
        {
            var key = id(item);
            if (remove is not null && remove.Contains(key))
            {
                continue;
            }

            if (replace is not null && replace.TryGetValue(key, out var updated))
            {
                result.Add(updated);
                seen.Add(key);
            }
            else
            {
                result.Add(item);
            }
        }

        if (upsert is not null)
        {
            foreach (var item in upsert)
            {
                var key = id(item);
                if (!seen.Contains(key) && (remove is null || !remove.Contains(key)))
                {
                    result.Add(item);
                }
            }
        }

        return result;
    }

    private static bool SameComponent(ComponentView left, ComponentView right) =>
        left.Id == right.Id
        && left.Type == right.Type
        && left.X == right.X
        && left.Y == right.Y
        && left.Rotation == right.Rotation
        && left.Label == right.Label
        && SameParams(left.Params, right.Params)
        && SamePins(left.Pins, right.Pins);

    private static bool SameParams(IReadOnlyList<ParamView> left, IReadOnlyList<ParamView> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (left[index].Name != right[index].Name || left[index].Display != right[index].Display)
            {
                return false;
            }
        }

        return true;
    }

    private static bool SamePins(IReadOnlyList<PinView> left, IReadOnlyList<PinView> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (left[index].Name != right[index].Name || left[index].X != right[index].X || left[index].Y != right[index].Y)
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameWire(WireView left, WireView right) =>
        left.Id == right.Id
        && left.NetId == right.NetId
        && SameEndpoints(left.Endpoints, right.Endpoints)
        && SamePoints(left.Points, right.Points);

    private static bool SameEndpoints(IReadOnlyList<WireEndpointView> left, IReadOnlyList<WireEndpointView> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (left[index].ComponentId != right[index].ComponentId || left[index].Pin != right[index].Pin)
            {
                return false;
            }
        }

        return true;
    }

    private static bool SamePoints(IReadOnlyList<PointView> left, IReadOnlyList<PointView> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (left[index].X != right[index].X || left[index].Y != right[index].Y)
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameNet(NetView left, NetView right) =>
        left.Id == right.Id && SameEndpoints(left.Connections, right.Connections);

    private static bool SameProblems(IReadOnlyList<ProblemView> left, IReadOnlyList<ProblemView> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (left[index].Message != right[index].Message)
            {
                return false;
            }

            if (!left[index].ComponentIds.SequenceEqual(right[index].ComponentIds, StringComparer.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
