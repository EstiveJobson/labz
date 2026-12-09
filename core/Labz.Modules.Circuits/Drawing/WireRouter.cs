using Labz.Core.Project;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Drawing;

/// <summary>
/// One drawn wire: an edge of a net's tree, from a pin already in the tree to the pin it adds.
/// The id is <c>{netId}:{componentId}.{pin}</c> of the added pin, which is unique inside a net.
/// </summary>
public sealed record WireRoute(string Id, string NetId, PinRef From, PinRef To, IReadOnlyList<DrawPoint> Points);

/// <summary>
/// Draws each net as a tree of orthogonal wires. The tree is a minimum spanning tree over Manhattan
/// distance, grown from the net's first pin; ties go to the pin listed first, so the same document
/// always gives the same wires. Each wire is a straight line when its pins are aligned, or one bend
/// otherwise, leaving the first pin along that pin's own direction. When that plain path would run
/// through a symbol, <see cref="DetourRouter"/> takes it around through the free channels instead.
/// </summary>
public static class WireRouter
{
    /// <summary>The wires of every net, in net order.</summary>
    public static IReadOnlyList<WireRoute> RouteAll(CircuitDocument circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        var components = Index(circuit);
        var wires = new List<WireRoute>();
        IReadOnlyList<Obstacle>? obstacles = null;
        foreach (var net in circuit.Nets)
        {
            wires.AddRange(Route(net, components, () => obstacles ??= DetourRouter.Obstacles(components.Values)));
        }

        return wires;
    }

    /// <summary>Components by id, for routing several nets of one circuit.</summary>
    public static IReadOnlyDictionary<string, ComponentDocument> Index(CircuitDocument circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        var components = new Dictionary<string, ComponentDocument>(StringComparer.Ordinal);
        foreach (var component in circuit.Components)
        {
            components.TryAdd(component.Id, component);
        }

        return components;
    }

    /// <summary>The wires of one net. Pins of missing components or unknown pins are skipped.</summary>
    public static IReadOnlyList<WireRoute> Route(NetDocument net, IReadOnlyDictionary<string, ComponentDocument> components)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(components);
        IReadOnlyList<Obstacle>? obstacles = null;
        return Route(net, components, () => obstacles ??= DetourRouter.Obstacles(components.Values));
    }

    /// <summary>The wires of one net, with the symbol boxes built at most once for all the nets of a circuit.</summary>
    private static IReadOnlyList<WireRoute> Route(NetDocument net, IReadOnlyDictionary<string, ComponentDocument> components, Func<IReadOnlyList<Obstacle>> obstacles)
    {

        var pins = new List<PinPlacement>(net.Connections.Count);
        var seen = new HashSet<(string, string)>();
        foreach (var connection in net.Connections)
        {
            if (seen.Add((connection.ComponentId, connection.Pin))
                && components.TryGetValue(connection.ComponentId, out var component)
                && Geometry.Pin(component, connection.Pin) is { } placement)
            {
                pins.Add(placement);
            }
        }

        if (pins.Count < 2)
        {
            return [];
        }

        // Prim's algorithm. best[j] is the cheapest distance from the tree to pin j, parent[j] the tree pin.
        var count = pins.Count;
        var inTree = new bool[count];
        var best = new double[count];
        var parent = new int[count];
        Array.Fill(best, double.PositiveInfinity);
        best[0] = 0;
        parent[0] = -1;
        var wires = new List<WireRoute>(count - 1);

        for (var step = 0; step < count; step++)
        {
            var next = -1;
            for (var j = 0; j < count; j++)
            {
                if (!inTree[j] && (next < 0 || best[j] < best[next]))
                {
                    next = j;
                }
            }

            inTree[next] = true;
            if (parent[next] >= 0)
            {
                var from = pins[parent[next]];
                var to = pins[next];
                wires.Add(new WireRoute(
                    WireId(net.Id, to.ComponentId, to.Pin),
                    net.Id,
                    new PinRef(from.ComponentId, from.Pin),
                    new PinRef(to.ComponentId, to.Pin),
                    Path(from, to, net.Id, obstacles)));
            }

            for (var j = 0; j < count; j++)
            {
                if (inTree[j])
                {
                    continue;
                }

                var distance = Manhattan(pins[next].At, pins[j].At);
                if (distance < best[j])
                {
                    best[j] = distance;
                    parent[j] = next;
                }
            }
        }

        return wires;
    }

    public static string WireId(string netId, string componentId, string pin) => $"{netId}:{componentId}.{pin}";

    private static double Manhattan(DrawPoint a, DrawPoint b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    private static DrawPoint[] Path(PinPlacement from, PinPlacement to, string netId, Func<IReadOnlyList<Obstacle>> obstacles)
    {
        var plain = PlainPath(from, to);
        var boxes = obstacles();
        return DetourRouter.IsClear(plain, from, to, boxes) ? plain : DetourRouter.Find(from, to, boxes, netId) ?? plain;
    }

    private static DrawPoint[] PlainPath(PinPlacement from, PinPlacement to)
    {
        var start = from.At;
        var end = to.At;
        if (start.X == end.X || start.Y == end.Y)
        {
            return [start, end];
        }

        var bend = from.Exit.X != 0 ? new DrawPoint(end.X, start.Y) : new DrawPoint(start.X, end.Y);
        return [start, bend, end];
    }
}
