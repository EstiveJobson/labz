using Labz.Core.Engine;
using Labz.Core.Modules;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Validation;

namespace Labz.Modules.Circuits.Solver;

/// <summary>
/// DC operating point by modified nodal analysis. Switches are ideal (D10): closed is a 0 V source,
/// open is nothing. Inductors are 0 V sources and capacitors are open. Batteries and panels are an
/// EMF behind a series resistance (Thevenin). A diode follows the Shockley equation, solved with
/// Newton's method and SPICE-style junction limiting (D11). An LED is a fixed forward drop while it
/// conducts and open while it does not (ENG-1).
/// <para>
/// Nodes that have no DC path to ground (behind a capacitor, an open switch or an LED that is off)
/// form islands. Each island is solved against a local reference, so the matrix stays regular; the
/// voltage of such a node to ground is undetermined and is not reported.
/// </para>
/// The circuit must have passed <see cref="CircuitValidator"/>.
/// </summary>
public static class DcSolver
{
    /// <summary>An LED that carries this current or less, in amperes, is not conducting.</summary>
    public const double LedOffCurrent = 1e-9;

    /// <summary>An LED turns back on when its voltage exceeds Vf by more than this, in volts.</summary>
    public const double LedOnMargin = 1e-9;

    /// <summary>Conductance across every diode junction, in siemens, as in SPICE.</summary>
    public const double Gmin = 1e-12;

    /// <summary>kT/q at 300.15 K (27 °C, the SPICE nominal temperature), in volts.</summary>
    public const double ThermalVoltage = 1.380649e-23 * 300.15 / 1.602176634e-19;

    private const int NewtonLimit = 200;

    public static DcSolveResult Solve(CircuitModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        var graph = CircuitGraph.Build(model);
        var leds = model.Components.Where(component => component.Type == ComponentLibrary.Led).ToList();
        var on = InitialLedsOn(graph, leds);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!seen.Add(string.Join("|", on.Order(StringComparer.Ordinal))))
            {
                return Failed(ProblemCodes.NoConvergence, Strings.LedsNoConvergence(Join(leds.Select(led => led.Id))), leds.Select(led => led.Id));
            }

            Pass pass;
            try
            {
                pass = Pass.Solve(graph, on, cancellationToken);
            }
            catch (SingularLinearSystemException)
            {
                return Failed(ProblemCodes.Singular, Strings.Singular(), model.Components.Select(component => component.Id));
            }
            catch (NewtonFailedException exception)
            {
                return Failed(ProblemCodes.NoConvergence, Strings.DiodesNoConvergence(Join(exception.Diodes)), exception.Diodes);
            }

            // ENG-1: every LED that carries no forward current turns off in the same pass.
            var turnOff = leds.Where(led => on.Contains(led.Id) && pass.State(led).Current <= LedOffCurrent).ToList();
            if (turnOff.Count > 0)
            {
                on.ExceptWith(turnOff.Select(led => led.Id));
                continue;
            }

            // An off LED turns back on only when its pins share an island and V_AK exceeds Vf.
            var turnOn = leds
                .Where(led => !on.Contains(led.Id))
                .Select(led => (Led: led, Overdrive: (pass.State(led).Voltage ?? double.NegativeInfinity) - led.Value("forwardVoltage")))
                .Where(item => item.Overdrive > LedOnMargin)
                .OrderByDescending(item => item.Overdrive)
                .Select(item => item.Led)
                .ToList();
            if (turnOn.Count == 0)
            {
                return new DcSolveResult(pass.ToSolution(leds.Where(led => !on.Contains(led.Id)).Select(led => led.Id).ToList()), []);
            }

            foreach (var led in turnOn)
            {
                TurnOn(graph, on, led);
            }
        }
    }

    /// <summary>
    /// Every LED starts on (ENG-1), except one that would close a loop of ideal elements with the
    /// LEDs already on: an LED bridged by a closed switch, or the second of two anti-parallel LEDs.
    /// </summary>
    private static HashSet<string> InitialLedsOn(CircuitGraph graph, IReadOnlyList<Component> leds)
    {
        var on = new HashSet<string>(StringComparer.Ordinal);
        var sets = IdealSets(graph, on);
        foreach (var led in leds)
        {
            var (anode, cathode) = graph.Terminals(led);
            if (sets.Union(anode, cathode))
            {
                on.Add(led.Id);
            }
        }

        return on;
    }

    /// <summary>
    /// Turns an LED on. If it closes a loop with LEDs that are on, those LEDs drop out: its forward
    /// voltage is below the sum of theirs, so they stop conducting.
    /// </summary>
    private static void TurnOn(CircuitGraph graph, HashSet<string> on, Component led)
    {
        var (anode, cathode) = graph.Terminals(led);
        var path = IdealPath(graph, on, anode, cathode);
        if (path is not null)
        {
            if (!path.Any(component => component.Type == ComponentLibrary.Led) || path.Any(CircuitValidator.IsSource))
            {
                return;
            }

            on.ExceptWith(path.Where(component => component.Type == ComponentLibrary.Led).Select(component => component.Id));
        }

        on.Add(led.Id);
    }

    private static NodeSets IdealSets(CircuitGraph graph, IReadOnlySet<string> ledsOn)
    {
        var sets = new NodeSets(graph.NodeCount);
        foreach (var component in IdealElements(graph.Model, ledsOn))
        {
            var (first, second) = graph.Terminals(component);
            sets.Union(first, second);
        }

        return sets;
    }

    /// <summary>Elements that fix the voltage between their pins: conductors, ideal sources and LEDs that are on.</summary>
    private static IEnumerable<Component> IdealElements(CircuitModel model, IReadOnlySet<string> ledsOn) =>
        model.Components.Where(component =>
            CircuitValidator.IsConductor(component)
            || CircuitValidator.IsIdealSource(component)
            || (component.Type == ComponentLibrary.Led && ledsOn.Contains(component.Id)));

    /// <summary>The ideal elements on a path between two nodes, or null when there is none.</summary>
    private static List<Component>? IdealPath(CircuitGraph graph, IReadOnlySet<string> ledsOn, int from, int to)
    {
        var edges = new List<(int To, Component Component)>[graph.NodeCount];
        for (var i = 0; i < edges.Length; i++)
        {
            edges[i] = [];
        }

        foreach (var component in IdealElements(graph.Model, ledsOn))
        {
            var (first, second) = graph.Terminals(component);
            edges[first].Add((second, component));
            edges[second].Add((first, component));
        }

        var previous = new Dictionary<int, (int Node, Component? Component)> { [from] = (-1, null) };
        var queue = new Queue<int>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            foreach (var (next, component) in edges[node])
            {
                if (previous.TryAdd(next, (node, component)))
                {
                    queue.Enqueue(next);
                }
            }
        }

        if (!previous.ContainsKey(to))
        {
            return null;
        }

        var path = new List<Component>();
        for (var node = to; node != from; node = previous[node].Node)
        {
            path.Add(previous[node].Component!);
        }

        return path;
    }

    private static DcSolveResult Failed(string code, string message, IEnumerable<string> componentIds) =>
        new(null, [new ModuleProblem(code, message, componentIds.ToList())]);

    private static string Join(IEnumerable<string> ids) => string.Join(", ", ids);

    /// <summary>Shockley current and its slope at a junction voltage.</summary>
    internal static (double Current, double Conductance) Shockley(double saturationCurrent, double nVt, double voltage)
    {
        var exponential = Math.Exp(Math.Min(voltage / nVt, 700));
        return (saturationCurrent * (exponential - 1), saturationCurrent * exponential / nVt);
    }

    /// <summary>SPICE junction voltage limiting (pnjlim): keeps a Newton step out of the steep exponential.</summary>
    internal static double LimitJunctionVoltage(double proposed, double previous, double nVt, double saturationCurrent)
    {
        var critical = nVt * Math.Log(nVt / (Math.Sqrt(2) * saturationCurrent));
        if (proposed <= critical || Math.Abs(proposed - previous) <= 2 * nVt)
        {
            return proposed;
        }

        if (previous > 0)
        {
            var argument = 1 + ((proposed - previous) / nVt);
            return argument > 0 ? previous + (nVt * Math.Log(argument)) : critical;
        }

        return nVt * Math.Log(proposed / nVt);
    }

    private sealed class NewtonFailedException(IReadOnlyList<string> diodes) : Exception
    {
        public IReadOnlyList<string> Diodes { get; } = diodes;
    }

    /// <summary>One MNA solve for a fixed set of LEDs that are on, with Newton for the diodes.</summary>
    private sealed class Pass
    {
        private readonly CircuitGraph _graph;
        private readonly IReadOnlySet<string> _ledsOn;
        private readonly Dictionary<string, int> _internal = new(StringComparer.Ordinal);
        private readonly List<Branch> _branches = [];
        private readonly Dictionary<string, int> _branchOf = new(StringComparer.Ordinal);
        private readonly List<DiodeJunction> _diodes = [];
        private int[] _island = [];
        private int[] _unknown = [];
        private int _nodeUnknowns;
        private int _nodeCount;
        private double[] _solution = [];

        private Pass(CircuitGraph graph, IReadOnlySet<string> ledsOn)
        {
            _graph = graph;
            _ledsOn = ledsOn;
        }

        public static Pass Solve(CircuitGraph graph, IReadOnlySet<string> ledsOn, CancellationToken cancellationToken)
        {
            var pass = new Pass(graph, ledsOn);
            pass.Build();
            pass.Run(cancellationToken);
            return pass;
        }

        public ComponentState State(Component component)
        {
            var (first, second) = _graph.Terminals(component);
            double? voltage = _island[first] == _island[second] ? Voltage(first) - Voltage(second) : null;
            return new ComponentState(voltage, Current(component, first, second));
        }

        public DcSolution ToSolution(IReadOnlyList<string> ledsOff)
        {
            var nets = new Dictionary<string, double>(StringComparer.Ordinal);
            var undetermined = new List<string>();
            foreach (var net in _graph.Model.Nets)
            {
                var node = net.Pins.Count > 0 ? _graph.Node(net.Pins[0]) : CircuitGraph.GroundNode;
                if (_island[node] == _island[CircuitGraph.GroundNode])
                {
                    nets[net.Id] = Voltage(node);
                }
                else
                {
                    undetermined.Add(net.Id);
                }
            }

            var components = _graph.Model.Components
                .Where(component => component.Pins.Count == 2)
                .ToDictionary(component => component.Id, State, StringComparer.Ordinal);
            return new DcSolution(nets, components, ledsOff, undetermined);
        }

        private void Build()
        {
            _nodeCount = _graph.NodeCount;
            foreach (var component in _graph.Model.Components)
            {
                var needsInternal = component.Type switch
                {
                    ComponentLibrary.Battery => component.Value("internalResistance") > 0,
                    ComponentLibrary.SolarPanel => component.Value("seriesResistance") > 0,
                    ComponentLibrary.Diode => component.Value("RS") > 0,
                    _ => false,
                };
                if (needsInternal)
                {
                    _internal[component.Id] = _nodeCount++;
                }
            }

            // Islands: nodes joined by elements that conduct in DC.
            var sets = new NodeSets(_nodeCount);
            foreach (var component in _graph.Model.Components.Where(component => component.Pins.Count == 2))
            {
                var (first, second) = _graph.Terminals(component);
                var conducts = component.Type switch
                {
                    ComponentLibrary.Capacitor => false,
                    ComponentLibrary.Switch => component.IsClosedSwitch,
                    ComponentLibrary.Led => _ledsOn.Contains(component.Id),
                    _ => true,
                };
                if (!conducts)
                {
                    continue;
                }

                sets.Union(first, second);
                if (_internal.TryGetValue(component.Id, out var inner))
                {
                    sets.Union(first, inner);
                }
            }

            _island = Enumerable.Range(0, _nodeCount).Select(sets.Find).ToArray();
            var references = new HashSet<int>();
            var groundIsland = _island[CircuitGraph.GroundNode];
            for (var node = 0; node < _nodeCount; node++)
            {
                // The ground island is referenced to node 0; any other island to its lowest node.
                if (node == CircuitGraph.GroundNode || (_island[node] != groundIsland && references.All(reference => _island[reference] != _island[node])))
                {
                    references.Add(node);
                }
            }

            _unknown = new int[_nodeCount];
            for (var node = 0; node < _nodeCount; node++)
            {
                _unknown[node] = references.Contains(node) ? -1 : _nodeUnknowns++;
            }

            foreach (var component in _graph.Model.Components.Where(component => component.Pins.Count == 2))
            {
                var (first, second) = _graph.Terminals(component);
                switch (component.Type)
                {
                    case ComponentLibrary.Inductor:
                    case ComponentLibrary.Switch when component.IsClosedSwitch:
                        AddBranch(component.Id, first, second, 0);
                        break;
                    case ComponentLibrary.DcVoltageSource:
                        AddBranch(component.Id, first, second, component.Value("voltage"));
                        break;
                    case ComponentLibrary.Battery:
                        AddBranch(component.Id, _internal.GetValueOrDefault(component.Id, first), second, component.Value("nominalVoltage"));
                        break;
                    case ComponentLibrary.SolarPanel:
                        AddBranch(component.Id, _internal.GetValueOrDefault(component.Id, first), second, component.Value("openCircuitVoltage"));
                        break;
                    case ComponentLibrary.Led when _ledsOn.Contains(component.Id):
                        AddBranch(component.Id, first, second, component.Value("forwardVoltage"));
                        break;
                    case ComponentLibrary.Diode:
                        var junction = _internal.GetValueOrDefault(component.Id, first);
                        var nVt = component.Value("N") * ThermalVoltage;
                        _diodes.Add(new DiodeJunction(component.Id, junction, second, component.Value("IS"), nVt));
                        break;
                }
            }
        }

        private void AddBranch(string componentId, int positive, int negative, double voltage)
        {
            _branchOf[componentId] = _branches.Count;
            _branches.Add(new Branch(positive, negative, voltage));
        }

        private void Run(CancellationToken cancellationToken)
        {
            if (_diodes.Count == 0)
            {
                _solution = Assemble(cancellationToken);
                return;
            }

            for (var iteration = 0; iteration < NewtonLimit; iteration++)
            {
                _solution = Assemble(cancellationToken);
                var converged = true;
                foreach (var diode in _diodes)
                {
                    var voltage = Voltage(diode.Junction) - Voltage(diode.Cathode);
                    var linear = diode.LinearCurrent(voltage);
                    var (exact, _) = Shockley(diode.SaturationCurrent, diode.NVt, voltage);
                    exact += Gmin * voltage;
                    var scale = Math.Max(Math.Max(Math.Abs(linear), Math.Abs(exact)), diode.SaturationCurrent);
                    if (Math.Abs(exact - linear) > (1e-9 * scale) + 1e-15)
                    {
                        converged = false;
                    }

                    diode.Next = LimitJunctionVoltage(voltage, diode.Operating, diode.NVt, diode.SaturationCurrent);
                }

                if (converged)
                {
                    return;
                }

                foreach (var diode in _diodes)
                {
                    diode.Operating = diode.Next;
                }
            }

            throw new NewtonFailedException(_diodes.Select(diode => diode.Id).ToList());
        }

        private double[] Assemble(CancellationToken cancellationToken)
        {
            var size = _nodeUnknowns + _branches.Count;
            var matrix = new double[size, size];
            var rhs = new double[size];

            void Conductance(int a, int b, double g)
            {
                var (i, j) = (_unknown[a], _unknown[b]);
                if (i >= 0)
                {
                    matrix[i, i] += g;
                }

                if (j >= 0)
                {
                    matrix[j, j] += g;
                }

                if (i >= 0 && j >= 0)
                {
                    matrix[i, j] -= g;
                    matrix[j, i] -= g;
                }
            }

            // A current that flows from a, through the element, to b.
            void CurrentSource(int a, int b, double current)
            {
                if (_unknown[a] >= 0)
                {
                    rhs[_unknown[a]] -= current;
                }

                if (_unknown[b] >= 0)
                {
                    rhs[_unknown[b]] += current;
                }
            }

            foreach (var component in _graph.Model.Components.Where(component => component.Pins.Count == 2))
            {
                var (first, second) = _graph.Terminals(component);
                switch (component.Type)
                {
                    case ComponentLibrary.Resistor:
                        Conductance(first, second, 1 / component.Value("resistance"));
                        break;
                    case ComponentLibrary.Battery when _internal.TryGetValue(component.Id, out var inner):
                        Conductance(first, inner, 1 / component.Value("internalResistance"));
                        break;
                    case ComponentLibrary.SolarPanel when _internal.TryGetValue(component.Id, out var inner):
                        Conductance(first, inner, 1 / component.Value("seriesResistance"));
                        break;
                    case ComponentLibrary.Diode when _internal.TryGetValue(component.Id, out var junction):
                        Conductance(first, junction, 1 / component.Value("RS"));
                        break;
                }
            }

            foreach (var diode in _diodes)
            {
                var (current, slope) = Shockley(diode.SaturationCurrent, diode.NVt, diode.Operating);
                Conductance(diode.Junction, diode.Cathode, slope + Gmin);
                CurrentSource(diode.Junction, diode.Cathode, current - (slope * diode.Operating));
            }

            for (var k = 0; k < _branches.Count; k++)
            {
                var row = _nodeUnknowns + k;
                var branch = _branches[k];
                if (_unknown[branch.Positive] >= 0)
                {
                    matrix[_unknown[branch.Positive], row] += 1;
                    matrix[row, _unknown[branch.Positive]] += 1;
                }

                if (_unknown[branch.Negative] >= 0)
                {
                    matrix[_unknown[branch.Negative], row] -= 1;
                    matrix[row, _unknown[branch.Negative]] -= 1;
                }

                rhs[row] = branch.Voltage;
            }

            return size == 0 ? [] : DenseLinearSolver.Solve(matrix, rhs, cancellationToken);
        }

        /// <summary>Node voltage against its island's reference (ground for the ground island).</summary>
        private double Voltage(int node) => _unknown[node] < 0 ? 0 : _solution[_unknown[node]];

        private double Current(Component component, int first, int second)
        {
            if (_branchOf.TryGetValue(component.Id, out var branch))
            {
                return _solution[_nodeUnknowns + branch];
            }

            switch (component.Type)
            {
                case ComponentLibrary.Resistor:
                    return (Voltage(first) - Voltage(second)) / component.Value("resistance");
                case ComponentLibrary.Diode:
                    if (_internal.TryGetValue(component.Id, out var junction))
                    {
                        return (Voltage(first) - Voltage(junction)) / component.Value("RS");
                    }

                    var diode = _diodes.First(item => item.Id == component.Id);
                    return diode.LinearCurrent(Voltage(first) - Voltage(second));
                default:
                    return 0;
            }
        }

        private sealed record Branch(int Positive, int Negative, double Voltage);

        private sealed class DiodeJunction(string id, int junction, int cathode, double saturationCurrent, double nVt)
        {
            public string Id { get; } = id;

            public int Junction { get; } = junction;

            public int Cathode { get; } = cathode;

            public double SaturationCurrent { get; } = saturationCurrent;

            public double NVt { get; } = nVt;

            /// <summary>The junction voltage the stamp is linearized at.</summary>
            public double Operating { get; set; }

            public double Next { get; set; }

            /// <summary>The current the linearized stamp carries at a voltage; KCL holds for it exactly.</summary>
            public double LinearCurrent(double voltage)
            {
                var (current, slope) = Shockley(SaturationCurrent, NVt, Operating);
                return current + (slope * (voltage - Operating)) + (Gmin * voltage);
            }
        }
    }
}
