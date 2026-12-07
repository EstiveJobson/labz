using System.Globalization;
using System.Text;
using Labz.Core.Modules;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Spice;

/// <summary>Where to read one component in ngspice's vectors: its two nodes and its current vector.</summary>
/// <param name="FirstNode">SPICE node of the first pin (1, +, A); "0" for ground.</param>
/// <param name="CurrentVector">Vector holding the current into the first pin, in lower case as ngspice names it.</param>
public sealed record SpiceProbe(string ComponentId, string FirstNode, string SecondNode, string CurrentVector);

/// <summary>A netlist ready for ngspice, with the map back from SPICE names to LABZ ids.</summary>
public sealed record Netlist(
    IReadOnlyList<string> Lines,
    IReadOnlyDictionary<string, string> NetNodes,
    IReadOnlyList<SpiceProbe> Probes,
    string? SourceElement)
{
    public string Text => string.Join("\n", Lines) + "\n";
}

/// <summary>
/// Writes a circuit as a SPICE netlist (SIM-1). The output depends only on the circuit and the
/// settings: no date, no path, invariant number format, components in model order.
/// <list type="bullet">
/// <item>Nets become <c>n_{id}</c> in lower case with anything outside [a-z0-9_] replaced by "_"; ground is node 0.</item>
/// <item>Resistor <c>R</c>, capacitor <c>C</c> and inductor <c>L</c> (with IC for the transient), diode <c>D</c> with its
/// IS, N, RS and BV, LED <c>D</c> with the fitted model of <see cref="LedSpiceModel"/>.</item>
/// <item>DC source <c>V</c>; battery and solar panel are <c>V</c> (the EMF) behind <c>R</c> (Rint or Rs) from the + pin,
/// so the source's branch current is the current into its + pin.</item>
/// <item>Switch: a resistor of Ron when closed and Roff when open (D10).</item>
/// <item><c>.options savecurrents</c> so every device current can be read back.</item>
/// <item>The transient starts at rest (<c>uic</c>): capacitors and inductors begin at their initial value, 0 when unset,
/// and the sources switch on at t = 0. The maximum time step equals the step asked for.</item>
/// </list>
/// </summary>
public static class NetlistWriter
{
    public const string GroundNode = "0";

    public static Netlist Write(CircuitModel model, SimulationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(settings);
        var graph = CircuitGraph.Build(model);
        var names = new HashSet<string>(StringComparer.Ordinal) { GroundNode };
        var nodes = new string[graph.NodeCount];
        nodes[CircuitGraph.GroundNode] = GroundNode;
        var netNodes = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var node = 1; node < graph.NodeCount; node++)
        {
            nodes[node] = Unique(names, "n_" + Sanitize(graph.NodeName(node)));
        }

        foreach (var net in model.Nets)
        {
            if (net.Pins.Count > 0)
            {
                netNodes[net.Id] = nodes[graph.Node(net.Pins[0])];
            }
        }

        var lines = new List<string>
        {
            "* LABZ netlist for ngspice: " + Describe(settings.Analysis),
            ".options savecurrents",
        };
        var models = new List<string>();
        var modelNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var probes = new List<SpiceProbe>();
        string? sourceElement = null;
        var transient = settings.Analysis == SimulationAnalysis.Tran;

        foreach (var component in model.Components.Where(component => component.Type != ComponentLibrary.Ground))
        {
            var (first, second) = graph.Terminals(component);
            var a = nodes[first];
            var b = nodes[second];
            var id = Sanitize(component.Id);
            string element;
            string current;
            switch (component.Type)
            {
                case ComponentLibrary.Resistor:
                    element = Unique(names, "r_" + id);
                    lines.Add($"{element} {a} {b} {Number(component.Value("resistance"))}");
                    current = $"@{element}[i]";
                    break;
                case ComponentLibrary.Switch:
                    element = Unique(names, "r_" + id);
                    lines.Add($"{element} {a} {b} {Number(component.Value(component.IsClosedSwitch ? "Ron" : "Roff"))}");
                    current = $"@{element}[i]";
                    break;
                case ComponentLibrary.Capacitor:
                    element = Unique(names, "c_" + id);
                    lines.Add($"{element} {a} {b} {Number(component.Value("capacitance"))}"
                        + (transient ? $" IC={Number(Initial(component, "initialVoltage"))}" : string.Empty));
                    current = $"@{element}[i]";
                    break;
                case ComponentLibrary.Inductor:
                    element = Unique(names, "l_" + id);
                    lines.Add($"{element} {a} {b} {Number(component.Value("inductance"))}"
                        + (transient ? $" IC={Number(Initial(component, "initialCurrent"))}" : string.Empty));
                    current = $"{element}#branch";
                    break;
                case ComponentLibrary.Diode:
                {
                    element = Unique(names, "d_" + id);
                    var parameters = string.Join(' ', new[] { "IS", "N", "RS", "BV" }.Select(name => $"{name}={Number(component.Value(name))}"));
                    lines.Add($"{element} {a} {b} {Model(models, modelNames, "m_diode", parameters)}");
                    current = $"@{element}[id]";
                    break;
                }

                case ComponentLibrary.Led:
                {
                    // A fixed offset source from the anode, then the fitted junction (LedSpiceModel).
                    element = Unique(names, "v_" + id + "_vf");
                    var diode = Unique(names, "d_" + id);
                    var junction = Unique(names, "n_" + id + "_j");
                    var forwardVoltage = component.Value("forwardVoltage");
                    var forwardCurrent = component.HasValue("forwardCurrent") && component.Value("forwardCurrent") > 0
                        ? component.Value("forwardCurrent")
                        : LedSpiceModel.DefaultForwardCurrent;
                    var saturation = LedSpiceModel.JunctionSaturationCurrent(forwardVoltage, forwardCurrent);
                    var parameters = $"IS={Number(saturation)} N={Number(LedSpiceModel.EmissionCoefficient)} RS=0";
                    lines.Add($"{element} {a} {junction} DC {Number(LedSpiceModel.Offset(forwardVoltage))}");
                    lines.Add($"{diode} {junction} {b} {Model(models, modelNames, "m_led", parameters)}");
                    current = $"{element}#branch";
                    break;
                }

                case ComponentLibrary.DcVoltageSource:
                    element = Unique(names, "v_" + id);
                    lines.Add($"{element} {a} {b} DC {Number(component.Value("voltage"))}{Ac(settings, component)}");
                    current = $"{element}#branch";
                    break;
                case ComponentLibrary.Battery:
                case ComponentLibrary.SolarPanel:
                {
                    var battery = component.Type == ComponentLibrary.Battery;
                    element = Unique(names, "v_" + id);
                    var resistor = Unique(names, "r_" + id + (battery ? "_rint" : "_rs"));
                    var inner = Unique(names, "n_" + id + "_emf");
                    var emf = component.Value(battery ? "nominalVoltage" : "openCircuitVoltage");
                    var series = component.Value(battery ? "internalResistance" : "seriesResistance");
                    lines.Add($"{resistor} {a} {inner} {Number(series)}");
                    lines.Add($"{element} {inner} {b} DC {Number(emf)}{Ac(settings, component)}");
                    current = $"{element}#branch";
                    break;
                }

                default:
                    throw new InvalidOperationException($"No SPICE element for component type '{component.Type}'.");
            }

            if (component.Id == settings.SourceId)
            {
                sourceElement = component.Type is ComponentLibrary.Battery or ComponentLibrary.SolarPanel or ComponentLibrary.DcVoltageSource
                    ? element
                    : null;
            }

            probes.Add(new SpiceProbe(component.Id, a, b, current));
        }

        lines.AddRange(models);
        lines.Add(AnalysisLine(settings, sourceElement));
        lines.Add(".end");
        return new Netlist(lines, netNodes, probes, sourceElement);
    }

    /// <summary>A number in a form ngspice reads exactly: invariant, round-trip, no unit suffix.</summary>
    public static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Lower case, with anything ngspice could misread replaced by "_".</summary>
    public static string Sanitize(string id)
    {
        var builder = new StringBuilder(id.Length);
        foreach (var character in id.ToLowerInvariant())
        {
            builder.Append(character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' ? character : '_');
        }

        return builder.Length == 0 ? "_" : builder.ToString();
    }

    private static string AnalysisLine(SimulationSettings settings, string? sourceElement) => settings.Analysis switch
    {
        SimulationAnalysis.Op => ".op",
        SimulationAnalysis.Dc => $".dc {sourceElement} {Number(settings.Start)} {Number(settings.Stop)} {Number(settings.Step)}",
        SimulationAnalysis.Ac => $".ac dec {settings.PointsPerDecade.ToString(CultureInfo.InvariantCulture)} {Number(settings.Start)} {Number(settings.Stop)}",
        SimulationAnalysis.Tran => $".tran {Number(settings.Step)} {Number(settings.Stop)} 0 {Number(settings.Step)} uic",
        _ => throw new ArgumentOutOfRangeException(nameof(settings)),
    };

    private static string Describe(SimulationAnalysis analysis) => analysis switch
    {
        SimulationAnalysis.Op => ".op",
        SimulationAnalysis.Dc => ".dc",
        SimulationAnalysis.Ac => ".ac",
        _ => ".tran",
    };

    private static string Ac(SimulationSettings settings, Component component) =>
        settings.Analysis == SimulationAnalysis.Ac && component.Id == settings.SourceId ? " AC 1" : string.Empty;

    private static double Initial(Component component, string name) =>
        component.HasValue(name) ? component.Value(name) : 0;

    /// <summary>One .model line per distinct set of parameters, named in order of first use.</summary>
    private static string Model(List<string> models, Dictionary<string, string> names, string prefix, string parameters)
    {
        if (!names.TryGetValue(prefix + "|" + parameters, out var name))
        {
            name = prefix + (names.Keys.Count(key => key.StartsWith(prefix + "|", StringComparison.Ordinal)) + 1).ToString(CultureInfo.InvariantCulture);
            names[prefix + "|" + parameters] = name;
            models.Add($".model {name} D({parameters})");
        }

        return name;
    }

    private static string Unique(HashSet<string> names, string name)
    {
        var candidate = name;
        for (var suffix = 2; !names.Add(candidate); suffix++)
        {
            candidate = name + "_" + suffix.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }
}
