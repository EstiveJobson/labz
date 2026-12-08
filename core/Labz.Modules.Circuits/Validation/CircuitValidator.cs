using Labz.Core.Modules;
using Labz.Core.Units;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Validation;

/// <summary>
/// Checks a circuit before it is solved (CIR-4, old SPEC §7.4 items 5–9): unconnected pins, a missing
/// ground, a shorted source or a loop of ideal elements, an LED with no resistor across a source,
/// floating parts and values out of range. Every problem is blocking, has a pt-BR message and names
/// the components to highlight.
/// </summary>
public static class CircuitValidator
{
    /// <summary>Lowest and highest resistance a resistor may have (old SPEC §7.4 item 9).</summary>
    public const double MinResistance = 1e-3;

    public const double MaxResistance = 1e12;

    public static IReadOnlyList<ModuleProblem> Validate(CircuitModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var graph = CircuitGraph.Build(model);
        var problems = new List<ModuleProblem>();
        CheckPins(graph, problems);
        CheckRanges(model, problems);
        // PR15-P3-4: a blank drawing has nothing to ground yet, so it opens without a blocking problem.
        if (!graph.HasGround && model.Components.Count > 0)
        {
            problems.Add(new ModuleProblem(
                ProblemCodes.MissingGround,
                Strings.MissingGround(),
                model.Components.Select(component => component.Id).ToList()));
        }

        CheckIdealLoops(graph, problems);
        if (graph.HasGround)
        {
            CheckFloating(graph, problems);
            CheckGroundReference(graph, problems);
        }

        return problems;
    }

    /// <summary>Elements with no resistance in DC: a closed switch (D10) and an inductor.</summary>
    internal static bool IsConductor(Component component) =>
        component.IsClosedSwitch || component.Type == ComponentLibrary.Inductor;

    /// <summary>A source: a DC voltage source, a battery or a solar panel.</summary>
    internal static bool IsSource(Component component) =>
        component.Type is ComponentLibrary.DcVoltageSource or ComponentLibrary.Battery or ComponentLibrary.SolarPanel;

    /// <summary>A source with no internal resistance: it fixes the voltage between its pins.</summary>
    internal static bool IsIdealSource(Component component) => component.Type switch
    {
        ComponentLibrary.DcVoltageSource => true,
        ComponentLibrary.Battery => component.Value("internalResistance") == 0,
        ComponentLibrary.SolarPanel => component.Value("seriesResistance") == 0,
        _ => false,
    };

    private static void CheckPins(CircuitGraph graph, List<ModuleProblem> problems)
    {
        foreach (var component in graph.Model.Components)
        {
            foreach (var pin in component.Pins)
            {
                if (graph.IsUnconnected(component.Id, pin))
                {
                    problems.Add(new ModuleProblem(ProblemCodes.UnconnectedPin, Strings.UnconnectedPin(component.Id, pin), [component.Id]));
                }
            }
        }
    }

    private static void CheckRanges(CircuitModel model, List<ModuleProblem> problems)
    {
        foreach (var component in model.Components)
        {
            switch (component.Type)
            {
                case ComponentLibrary.Resistor:
                    Between(component, "resistance", MinResistance, MaxResistance, KnownUnits.Ohm, problems);
                    Positive(component, "powerRating", problems);
                    break;
                case ComponentLibrary.Capacitor:
                    Positive(component, "capacitance", problems);
                    break;
                case ComponentLibrary.Inductor:
                    Positive(component, "inductance", problems);
                    break;
                case ComponentLibrary.Diode:
                    Positive(component, "IS", problems);
                    Positive(component, "N", problems);
                    NotNegative(component, "RS", problems);
                    Positive(component, "BV", problems);
                    break;
                case ComponentLibrary.Led:
                    Positive(component, "forwardVoltage", problems);
                    Positive(component, "forwardCurrent", problems);
                    break;
                case ComponentLibrary.SolarPanel:
                    Positive(component, "openCircuitVoltage", problems);
                    NotNegative(component, "seriesResistance", problems);
                    Positive(component, "ratedPower", problems);
                    break;
                case ComponentLibrary.Battery:
                    Positive(component, "nominalVoltage", problems);
                    NotNegative(component, "internalResistance", problems);
                    Positive(component, "capacity", problems);
                    var depth = component.Value("usableDepthOfDischarge");
                    if (depth <= 0 || depth > 1)
                    {
                        problems.Add(new ModuleProblem(
                            ProblemCodes.OutOfRange,
                            Strings.OutOfRangeDepth(component.Id, Show(component, "usableDepthOfDischarge")),
                            [component.Id]));
                    }

                    break;
            }
        }
    }

    private static void Between(Component component, string name, double min, double max, Unit unit, List<ModuleProblem> problems)
    {
        if (component.HasValue(name) && (component.Value(name) < min || component.Value(name) > max))
        {
            problems.Add(new ModuleProblem(
                ProblemCodes.OutOfRange,
                Strings.OutOfRangeBetween(
                    component.Id,
                    Strings.ParameterLabel(name),
                    Show(component, name),
                    QuantityFormatter.Format(new Quantity(min, unit.Dimension), unit),
                    QuantityFormatter.Format(new Quantity(max, unit.Dimension), unit)),
                [component.Id]));
        }
    }

    private static void Positive(Component component, string name, List<ModuleProblem> problems)
    {
        if (component.HasValue(name) && component.Value(name) <= 0)
        {
            problems.Add(new ModuleProblem(ProblemCodes.OutOfRange, Strings.OutOfRangePositive(component.Id, Strings.ParameterLabel(name), Show(component, name)), [component.Id]));
        }
    }

    private static void NotNegative(Component component, string name, List<ModuleProblem> problems)
    {
        if (component.HasValue(name) && component.Value(name) < 0)
        {
            problems.Add(new ModuleProblem(ProblemCodes.OutOfRange, Strings.OutOfRangeNegative(component.Id, Strings.ParameterLabel(name), Show(component, name)), [component.Id]));
        }
    }

    private static string Show(Component component, string name) => QuantityFormatter.Format(component.Values[name]);

    /// <summary>
    /// Shorts and loops of ideal elements (old SPEC §7.4 item 8). A source whose pins are joined by
    /// conductors is shorted. Ideal sources and conductors must not close a loop among themselves.
    /// An LED that closes a loop through a source has no resistor in series. An LED that is only
    /// bridged by conductors, or a loop of LEDs alone, is allowed: the solver keeps such an LED off.
    /// </summary>
    private static void CheckIdealLoops(CircuitGraph graph, List<ModuleProblem> problems)
    {
        var components = graph.Model.Components;
        var sets = new NodeSets(graph.NodeCount);
        var forest = new IdealForest(graph.NodeCount);
        foreach (var conductor in components.Where(IsConductor))
        {
            Add(conductor);
        }

        var shorted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in components.Where(IsSource))
        {
            var (plus, minus) = graph.Terminals(source);
            if (sets.Same(plus, minus))
            {
                shorted.Add(source.Id);
                var involved = forest.PathComponents(plus, minus).Select(component => component.Id).Prepend(source.Id).ToList();
                problems.Add(new ModuleProblem(ProblemCodes.SourceShorted, Strings.SourceShorted(source.Id), involved));
            }
        }

        foreach (var source in components.Where(component => IsIdealSource(component) && !shorted.Contains(component.Id)))
        {
            Add(source);
        }

        foreach (var led in components.Where(component => component.Type == ComponentLibrary.Led))
        {
            var (anode, cathode) = graph.Terminals(led);
            if (sets.Union(anode, cathode))
            {
                forest.Add(anode, cathode, led);
                continue;
            }

            var path = forest.PathComponents(anode, cathode);
            if (path.Any(IsSource))
            {
                var involved = path.Select(component => component.Id).Prepend(led.Id).ToList();
                problems.Add(new ModuleProblem(ProblemCodes.LedWithoutResistor, Strings.LedWithoutResistor(led.Id, Join(involved)), involved));
            }
        }

        void Add(Component component)
        {
            var (first, second) = graph.Terminals(component);
            if (sets.Union(first, second))
            {
                forest.Add(first, second, component);
                return;
            }

            var involved = forest.PathComponents(first, second).Select(item => item.Id).Prepend(component.Id).ToList();
            problems.Add(new ModuleProblem(
                ProblemCodes.SourceLoop,
                involved.Count == 1 ? Strings.SelfLoop(component.Id) : Strings.SourceLoop(Join(involved)),
                involved));
        }
    }

    /// <summary>Parts of the circuit with no path to ground through any component (structural).</summary>
    private static void CheckFloating(CircuitGraph graph, List<ModuleProblem> problems)
    {
        var sets = new NodeSets(graph.NodeCount);
        foreach (var component in graph.Model.Components.Where(component => component.Pins.Count == 2))
        {
            var (first, second) = graph.Terminals(component);
            sets.Union(first, second);
        }

        var groups = new SortedDictionary<int, SortedSet<string>>();
        for (var node = 0; node < graph.NodeCount; node++)
        {
            if (sets.Same(node, CircuitGraph.GroundNode))
            {
                continue;
            }

            var root = sets.Find(node);
            if (!groups.TryGetValue(root, out var members))
            {
                groups[root] = members = new SortedSet<string>(StringComparer.Ordinal);
            }

            foreach (var pin in graph.PinsAt(node))
            {
                members.Add(pin.ComponentId);
            }
        }

        foreach (var members in groups.Values)
        {
            problems.Add(new ModuleProblem(ProblemCodes.FloatingNode, Strings.Floating(Join(members)), members.ToList()));
        }
    }

    /// <summary>
    /// Sources whose network reaches the Terra only through LEDs, diodes or open switches (PR15-P2-1), for
    /// example REF-1 after the wire from BAT1.- to the Terra is deleted: the LED strings still touch ground,
    /// but no current can return to the source, so nothing in its network has a ground reference.
    /// The network is joined through resistors, closed switches, inductors, capacitors and sources;
    /// capacitors count so that a source loop behind a capacitor still solves as an island. A part that is
    /// already reported as floating is not reported again.
    /// </summary>
    private static void CheckGroundReference(CircuitGraph graph, List<ModuleProblem> problems)
    {
        var structural = new NodeSets(graph.NodeCount);
        var network = new NodeSets(graph.NodeCount);
        foreach (var component in graph.Model.Components.Where(component => component.Pins.Count == 2))
        {
            var (first, second) = graph.Terminals(component);
            structural.Union(first, second);
            if (JoinsNetwork(component))
            {
                network.Union(first, second);
            }
        }

        var unreferenced = new SortedSet<int>();
        foreach (var source in graph.Model.Components.Where(IsSource))
        {
            var (first, _) = graph.Terminals(source);
            if (!network.Same(first, CircuitGraph.GroundNode) && structural.Same(first, CircuitGraph.GroundNode))
            {
                unreferenced.Add(network.Find(first));
            }
        }

        foreach (var root in unreferenced)
        {
            var members = new SortedSet<string>(StringComparer.Ordinal);
            for (var node = 0; node < graph.NodeCount; node++)
            {
                if (network.Find(node) == root)
                {
                    members.UnionWith(graph.PinsAt(node).Select(pin => pin.ComponentId));
                }
            }

            problems.Add(new ModuleProblem(ProblemCodes.FloatingNode, Strings.Floating(Join(members)), members.ToList()));
        }
    }

    private static bool JoinsNetwork(Component component) => component.Type switch
    {
        ComponentLibrary.Led or ComponentLibrary.Diode => false,
        ComponentLibrary.Switch => component.IsClosedSwitch,
        _ => true,
    };

    private static string Join(IEnumerable<string> ids) => string.Join(", ", ids);

    /// <summary>A spanning forest of ideal elements, used to name the components of a loop.</summary>
    private sealed class IdealForest(int nodeCount)
    {
        private readonly List<(int To, Component Component)>[] _edges =
            Enumerable.Range(0, nodeCount).Select(_ => new List<(int, Component)>()).ToArray();

        public void Add(int first, int second, Component component)
        {
            _edges[first].Add((second, component));
            _edges[second].Add((first, component));
        }

        /// <summary>The components on the forest path between two nodes of one tree, in order.</summary>
        public IReadOnlyList<Component> PathComponents(int from, int to)
        {
            var previous = new Dictionary<int, (int Node, Component? Component)> { [from] = (-1, null) };
            var queue = new Queue<int>();
            queue.Enqueue(from);
            while (queue.Count > 0 && !previous.ContainsKey(to))
            {
                var node = queue.Dequeue();
                foreach (var (next, component) in _edges[node])
                {
                    if (previous.TryAdd(next, (node, component)))
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            var path = new List<Component>();
            for (var node = to; node != from; node = previous[node].Node)
            {
                path.Add(previous[node].Component!);
            }

            path.Reverse();
            return path;
        }
    }
}
