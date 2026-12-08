using Labz.Core.Modules;
using Labz.Core.Units;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Spice;

namespace Labz.Modules.Circuits.Tests.Spice;

// UX-DC: which .dc curves the plot shows first is decided in the core, without ngspice for these rules.
public sealed class DcDefaultsTests
{
    [Fact]
    public void Marks_at_most_six_curves_per_axis_with_the_swept_source_first()
    {
        var builder = new CircuitBuilder().Ground();
        var series = new List<SimulationSeries>();
        for (var index = 1; index <= 8; index++)
        {
            var id = $"B{index}";
            builder.Add(id, ComponentLibrary.Battery, ("nominalVoltage", "12 V"), ("internalResistance", "0.1 Ω"), ("capacity", "7 Ah"), ("usableDepthOfDischarge", "0.5"))
                .Net($"P{index}", $"{id}.+");
            series.Add(Curve($"node.P{index}.V", KnownUnits.Volt, 12));
            series.Add(Curve($"{id}.I", KnownUnits.Ampere, 0.1));
        }

        builder.Net("G", [.. Enumerable.Range(1, 8).Select(index => $"B{index}.-"), "GND.g"]);
        var picked = DcDefaults.Pick(builder.Build(), "B8", series);

        Assert.Equal(DcDefaults.MaxPerAxis, picked.Count(id => id.EndsWith(".V", StringComparison.Ordinal)));
        Assert.Equal(DcDefaults.MaxPerAxis, picked.Count(id => id.EndsWith(".I", StringComparison.Ordinal)));
        Assert.Contains("B8.I", picked);
        Assert.Contains("node.P8.V", picked);
        Assert.DoesNotContain("B7.I", picked);
    }

    [Fact]
    public void Marks_the_current_and_rail_of_the_resistor_that_dissipates_the_most_power()
    {
        // R1: 100 Ω at 0.1 A is 1 W. R2: 10 Ω at 0.2 A is 0.4 W, so R1 is the load although R2 carries more current.
        var model = new CircuitBuilder()
            .Source("V1", "12 V").Resistor("R1", "100 Ω").Resistor("R2", "10 Ω").Ground()
            .Net("IN", "V1.+", "R1.1", "R2.1")
            .Net("MID", "R1.2", "R2.2")
            .Net("G", "V1.-", "GND.g")
            .Build();
        var series = new List<SimulationSeries>
        {
            Curve("node.IN.V", KnownUnits.Volt, 12),
            Curve("node.MID.V", KnownUnits.Volt, 2),
            Curve("R1.I", KnownUnits.Ampere, 0.1),
            Curve("R2.I", KnownUnits.Ampere, 0.2),
        };

        var picked = DcDefaults.Pick(model, sweptSourceId: null, series);

        Assert.Equal(["R1.I", "node.IN.V"], picked.Order(StringComparer.Ordinal));
    }

    private static SimulationSeries Curve(string id, Unit unit, double value) =>
        new(id, id, id, unit, [0, value]);
}
