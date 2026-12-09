using Labz.Core.Project;
using Labz.Modules.Circuits.Drawing;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;
using static Labz.Modules.Circuits.Tests.Drawing.GeometryTests;

namespace Labz.Modules.Circuits.Tests.Drawing;

public sealed class WireRouterTests
{
    [Fact]
    public void Ref1_nets_become_trees_of_orthogonal_wires_that_end_on_their_pins()
    {
        var circuit = Samples.Ref1Document().Modules.Circuits;
        var components = WireRouter.Index(circuit);

        var wires = WireRouter.RouteAll(circuit);

        Assert.Equal(circuit.Nets.Sum(net => net.Connections.Count - 1), wires.Count);
        Assert.Equal(wires.Count, wires.Select(wire => wire.Id).Distinct(StringComparer.Ordinal).Count());
        foreach (var wire in wires)
        {
            Assert.True(wire.Points.Count >= 2);
            for (var index = 1; index < wire.Points.Count; index++)
            {
                var (a, b) = (wire.Points[index - 1], wire.Points[index]);
                Assert.True(a.X == b.X || a.Y == b.Y, $"{wire.Id} has a diagonal segment.");
            }

            Assert.Equal(Geometry.Pin(components[wire.From.ComponentId], wire.From.Pin)!.At, wire.Points[0]);
            Assert.Equal(Geometry.Pin(components[wire.To.ComponentId], wire.To.Pin)!.At, wire.Points[^1]);
            Assert.StartsWith(wire.NetId + ":", wire.Id, StringComparison.Ordinal);
        }

        Assert.Empty(AutoLayoutTests.Crossings(circuit));
    }

    // PR17-P3-5: the plain path from PV1.+ to S1.1 ran straight through the panel and over its − pin; the
    // wire now leaves + to the left, goes round below the panel and enters S1 along its lead.
    [Fact]
    public void Ref1_panel_wire_goes_round_the_panel()
    {
        var circuit = Samples.Ref1Document().Modules.Circuits;

        var wire = Assert.Single(WireRouter.RouteAll(circuit), wire => wire.Id == "PV_OUT:S1.1");

        Assert.Equal(
            [new DrawPoint(120, 160), new DrawPoint(60, 160), new DrawPoint(60, 220), new DrawPoint(240, 220), new DrawPoint(240, 160), new DrawPoint(300, 160)],
            wire.Points);
    }

    [Fact]
    public void Ref1_resistor_to_led_wire_is_a_straight_drop()
    {
        var circuit = Samples.Ref1Document().Modules.Circuits;

        var wire = Assert.Single(WireRouter.RouteAll(circuit), wire => wire.NetId == "NR1");

        Assert.Equal("NR1:L1A.A", wire.Id);
        Assert.Equal(new PinRef("R1", "2"), wire.From);
        Assert.Equal([new DrawPoint(780, 240), new DrawPoint(780, 320)], wire.Points);
    }

    [Fact]
    public void Routing_is_deterministic()
    {
        var circuit = Samples.Ref1Document().Modules.Circuits;

        var first = WireRouter.RouteAll(circuit);
        var second = WireRouter.RouteAll(circuit);

        Assert.Equal(first.Select(Describe), second.Select(Describe));
    }

    [Fact]
    public void The_tree_joins_each_pin_to_its_nearest_neighbour()
    {
        // Three resistors on one line: pin 1 of each at x = 0, 400 and 200.
        var circuit = Circuit(
            [Component("R1", ComponentLibrary.Resistor, 0, 0, 0), Component("R2", ComponentLibrary.Resistor, 400, 0, 0), Component("R3", ComponentLibrary.Resistor, 200, 0, 0)],
            Net("N1", ("R1", "1"), ("R2", "1"), ("R3", "1")));

        var wires = WireRouter.RouteAll(circuit);

        Assert.Equal(["N1:R3.1", "N1:R2.1"], wires.Select(wire => wire.Id));
        Assert.Equal(new PinRef("R1", "1"), wires[0].From);
        Assert.Equal(new PinRef("R3", "1"), wires[1].From);
    }

    [Fact]
    public void A_bend_leaves_the_first_pin_along_its_own_direction()
    {
        var horizontal = Circuit(
            [Component("R1", ComponentLibrary.Resistor, 0, 0, 0), Component("R2", ComponentLibrary.Resistor, 200, 100, 0)],
            Net("N1", ("R1", "2"), ("R2", "1")));
        var vertical = Circuit(
            [Component("R1", ComponentLibrary.Resistor, 0, 0, 90), Component("R2", ComponentLibrary.Resistor, 200, 200, 0)],
            Net("N1", ("R1", "2"), ("R2", "1")));

        // The plain bend (80,0) → (200,0) → (200,100) would enter R2 through its body, so the wire turns down in
        // the gap and reaches R2.1 along its lead (PR17-P3-5).
        Assert.Equal([new DrawPoint(80, 0), new DrawPoint(160, 0), new DrawPoint(160, 100), new DrawPoint(200, 100)], Assert.Single(WireRouter.RouteAll(horizontal)).Points);
        Assert.Equal([new DrawPoint(0, 80), new DrawPoint(0, 200), new DrawPoint(200, 200)], Assert.Single(WireRouter.RouteAll(vertical)).Points);
    }

    [Fact]
    public void Missing_components_unknown_pins_and_repeats_are_skipped()
    {
        var circuit = Circuit(
            [Component("R1", ComponentLibrary.Resistor, 0, 0, 0), Component("R2", ComponentLibrary.Resistor, 200, 0, 0)],
            Net("N1", ("R1", "2"), ("GHOST", "1"), ("R2", "9"), ("R2", "1"), ("R2", "1")));

        var wire = Assert.Single(WireRouter.RouteAll(circuit));

        Assert.Equal("N1:R2.1", wire.Id);
    }

    [Fact]
    public void A_net_with_one_pin_draws_nothing()
    {
        var circuit = Circuit([Component("R1", ComponentLibrary.Resistor, 0, 0, 0)], Net("N1", ("R1", "1")));

        Assert.Empty(WireRouter.RouteAll(circuit));
    }

    private static string Describe(WireRoute wire) =>
        $"{wire.Id} {wire.From}->{wire.To} " + string.Join(" ", wire.Points.Select(point => $"{point.X},{point.Y}"));

    private static CircuitDocument Circuit(List<ComponentDocument> components, params NetDocument[] nets) =>
        new() { Components = components, Nets = [.. nets] };

    private static NetDocument Net(string id, params (string Component, string Pin)[] pins) => new()
    {
        Id = id,
        Connections = [.. pins.Select(pin => new PinEndpoint { ComponentId = pin.Component, Pin = pin.Pin })],
    };
}
