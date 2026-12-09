using Labz.Core.Modules;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Spice;

/// <summary>
/// Picks the main curves of a <c>.dc</c> sweep, the ones the plot shows first (UX-DC).
/// Every curve is still returned; this only marks a few as defaults.
/// </summary>
/// <remarks>
/// In order, per axis group: the swept source's terminal voltage and current, each battery and
/// solar panel's terminal voltage and current, the first LED's current and anode voltage, and the
/// current of the resistor that dissipates the most power during the sweep, with the voltage of the
/// rail that feeds it. At most <see cref="MaxPerAxis"/> curves per axis group are marked.
/// </remarks>
public static class DcDefaults
{
    public const int MaxPerAxis = 6;

    public static IReadOnlySet<string> Pick(CircuitModel model, string? sweptSourceId, IReadOnlyList<SimulationSeries> series)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(series);
        var byId = series.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var wanted = new List<string>();

        void Terminal(Component component)
        {
            wanted.Add(component.Id + ".I");
            if (NetOf(model, component.Id, component.Pins[0]) is { } net)
            {
                wanted.Add(NodeVoltage(net));
            }
        }

        if (sweptSourceId is not null && model.Components.FirstOrDefault(component => component.Id == sweptSourceId) is { Pins.Count: > 0 } swept)
        {
            Terminal(swept);
        }

        foreach (var supply in model.Components.Where(component => component.Type is ComponentLibrary.Battery or ComponentLibrary.SolarPanel))
        {
            Terminal(supply);
        }

        if (model.Components.FirstOrDefault(component => component.Type == ComponentLibrary.Led) is { } led)
        {
            Terminal(led);
        }

        var load = model.Components
            .Where(component => component.Type == ComponentLibrary.Resistor && component.HasValue("resistance")
                && byId.ContainsKey(component.Id + ".I"))
            .Select(component => (component.Id, Power: PeakPower(byId[component.Id + ".I"].Values, component.Value("resistance"))))
            .Where(item => item.Power > 0)
            .OrderByDescending(item => item.Power)
            .FirstOrDefault();
        if (load.Id is not null)
        {
            wanted.Add(load.Id + ".I");

            // The rail that feeds the load: the resistor's end at the higher voltage.
            var rail = model.Component(load.Id).Pins
                .Select(pin => NetOf(model, load.Id, pin))
                .Where(net => net is not null && byId.ContainsKey(NodeVoltage(net)))
                .OrderByDescending(net => Peak(byId[NodeVoltage(net!)].Values))
                .FirstOrDefault();
            if (rail is not null)
            {
                wanted.Add(NodeVoltage(rail));
            }
        }

        var picked = new HashSet<string>(StringComparer.Ordinal);
        var perAxis = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in wanted)
        {
            if (!byId.TryGetValue(id, out var item) || picked.Contains(id))
            {
                continue;
            }

            var count = perAxis.GetValueOrDefault(item.Unit.Symbol);
            if (count < MaxPerAxis)
            {
                picked.Add(id);
                perAxis[item.Unit.Symbol] = count + 1;
            }
        }

        return picked;
    }

    private static string NodeVoltage(string net) => Results.CircuitResults.NodeVoltageId(net);

    private static string? NetOf(CircuitModel model, string componentId, string pin) =>
        model.Nets.FirstOrDefault(net => net.Pins.Any(item => item.ComponentId == componentId && item.Pin == pin))?.Id;

    private static double PeakPower(IReadOnlyList<double> current, double resistance) =>
        current.Where(double.IsFinite).Select(value => value * value * resistance).DefaultIfEmpty(0).Max();

    private static double Peak(IReadOnlyList<double> values) =>
        values.Where(double.IsFinite).Select(Math.Abs).DefaultIfEmpty(0).Max();
}
