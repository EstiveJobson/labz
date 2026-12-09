using Labz.Modules.Circuits.Library;

namespace Labz.Modules.Circuits.Model;

/// <summary>
/// The nodes of a circuit. Each net is one node; a pin that is in no net gets a node of its own.
/// Every net that holds a ground pin (a Terra component) is merged into node 0. A net id never makes a
/// ground on its own (PR15-P2-1).
/// </summary>
internal sealed class CircuitGraph
{
    public const int GroundNode = 0;

    /// <summary>The name of node 0. It is not a net id: nets with the id "0" are renamed on load (<see cref="GroundNets"/>).</summary>
    public const string GroundNetId = "0";

    private readonly Dictionary<string, int> _pinNode = new(StringComparer.Ordinal);
    private readonly List<string> _names = [GroundNetId];
    private readonly List<List<PinRef>> _pinsAt = [[]];

    private CircuitGraph(CircuitModel model)
    {
        Model = model;
    }

    public CircuitModel Model { get; }

    /// <summary>True when the circuit has a ground component.</summary>
    public bool HasGround { get; private set; }

    public int NodeCount => _names.Count;

    /// <summary>The net id of a node, or "component.pin" for a pin that is in no net.</summary>
    public string NodeName(int node) => _names[node];

    public IReadOnlyList<PinRef> PinsAt(int node) => _pinsAt[node];

    public int Node(string componentId, string pin) => _pinNode[Key(componentId, pin)];

    public int Node(PinRef pin) => Node(pin.ComponentId, pin.Pin);

    /// <summary>True when a pin is wired to nothing else: it is in no net, or alone in a net that is not ground.</summary>
    public bool IsUnconnected(string componentId, string pin)
    {
        var node = Node(componentId, pin);
        return node != GroundNode && _pinsAt[node].Count < 2;
    }

    /// <summary>The two nodes of a two-pin component, in library pin order (1/2, +/-, A/K).</summary>
    public (int First, int Second) Terminals(Component component) =>
        (Node(component.Id, component.Pins[0]), Node(component.Id, component.Pins[1]));

    public static CircuitGraph Build(CircuitModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var graph = new CircuitGraph(model);
        var groundComponents = model.Components
            .Where(component => component.Type == ComponentLibrary.Ground)
            .Select(component => component.Id)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var net in model.Nets)
        {
            var isGround = net.Pins.Any(pin => groundComponents.Contains(pin.ComponentId));
            var node = isGround ? GroundNode : graph.AddNode(net.Id);
            graph.HasGround |= isGround;
            foreach (var pin in net.Pins)
            {
                graph._pinNode[Key(pin.ComponentId, pin.Pin)] = node;
                graph._pinsAt[node].Add(pin);
            }
        }

        foreach (var component in model.Components)
        {
            foreach (var pin in component.Pins)
            {
                var key = Key(component.Id, pin);
                if (graph._pinNode.ContainsKey(key))
                {
                    continue;
                }

                var isGround = component.Type == ComponentLibrary.Ground;
                var node = isGround ? GroundNode : graph.AddNode(key);
                graph.HasGround |= isGround;
                graph._pinNode[key] = node;
                graph._pinsAt[node].Add(new PinRef(component.Id, pin));
            }
        }

        return graph;
    }

    private int AddNode(string name)
    {
        _names.Add(name);
        _pinsAt.Add([]);
        return _names.Count - 1;
    }

    private static string Key(string componentId, string pin) => componentId + "\u0000" + pin;
}

/// <summary>Union-find over node indexes.</summary>
internal sealed class NodeSets
{
    private readonly int[] _parent;

    public NodeSets(int count)
    {
        _parent = new int[count];
        for (var i = 0; i < count; i++)
        {
            _parent[i] = i;
        }
    }

    public int Find(int node)
    {
        while (_parent[node] != node)
        {
            _parent[node] = _parent[_parent[node]];
            node = _parent[node];
        }

        return node;
    }

    public bool Same(int left, int right) => Find(left) == Find(right);

    /// <summary>Joins two sets; false when they were already one.</summary>
    public bool Union(int left, int right)
    {
        var a = Find(left);
        var b = Find(right);
        if (a == b)
        {
            return false;
        }

        _parent[b] = a;
        return true;
    }
}
