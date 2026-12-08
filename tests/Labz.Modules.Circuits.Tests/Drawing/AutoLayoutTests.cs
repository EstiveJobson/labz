using Labz.Core.Project;
using Labz.Modules.Circuits.Assistant;
using Labz.Modules.Circuits.Drawing;
using Labz.Modules.Circuits.Editing;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Tests.Assistant;

namespace Labz.Modules.Circuits.Tests.Drawing;

// AI-4: auto-layout places every part with no overlapping symbols, and the wires connect the right pins.
public class AutoLayoutTests
{
    public static TheoryData<string> Proposals() => new() { "ref1.json", "rc-filter.json", "diode-led.json", "battery-lamp.json" };

    [Theory]
    [MemberData(nameof(Proposals))]
    public void A_proposal_is_laid_out_without_overlaps_and_with_correct_wires(string file)
    {
        var circuit = CircuitProposalReader.Read(File.ReadAllText(Path.Combine(ProposalReaderTests.CircuitFixtures, "valid", file))).Proposal!.Circuit;
        AutoLayout.Place(circuit);
        AssertLaidOut(circuit);
    }

    [Fact]
    public void The_ref1_sample_laid_out_again_has_no_overlaps_and_correct_wires()
    {
        var circuit = Samples.Ref1Document().Modules.Circuits;
        AutoLayout.Place(circuit);
        AssertLaidOut(circuit);
    }

    [Fact]
    public void Layout_is_deterministic_and_puts_sources_upright_with_plus_on_top()
    {
        var text = File.ReadAllText(Path.Combine(ProposalReaderTests.CircuitFixtures, "valid", "ref1.json"));
        var first = CircuitProposalReader.Read(text).Proposal!.Circuit;
        var second = CircuitProposalReader.Read(text).Proposal!.Circuit;
        AutoLayout.Place(first);
        AutoLayout.Place(second);
        Assert.Equal(
            first.Components.Select(component => (component.Id, component.Layout.X, component.Layout.Y, component.Layout.Rotation)),
            second.Components.Select(component => (component.Id, component.Layout.X, component.Layout.Y, component.Layout.Rotation)));

        var battery = first.Components.Single(component => component.Id == "BAT1");
        var plus = Geometry.Pin(battery, "+")!.At;
        var minus = Geometry.Pin(battery, "-")!.At;
        Assert.True(plus.Y < minus.Y, "The + pin of a source is drawn above its − pin.");

        // The panel feeds the battery, so the panel is to its left.
        Assert.True(first.Components.Single(component => component.Id == "PV1").Layout.X < battery.Layout.X);
    }

    [Fact]
    public void Core_boxes_are_the_ones_the_web_draws()
    {
        var web = File.ReadAllText(Path.Combine(RepoPaths.Root, "web", "src", "canvas", "geometry.ts"));
        Assert.Contains("{ x: -20, y: -20, width: 40, height: 60 } : { x: -20, y: -40, width: 120, height: 80 }", web);
        Assert.Equal(new DrawBox(-20, -40, 120, 80), Geometry.TwoPinBox);
        Assert.Equal(new DrawBox(-20, -20, 40, 60), Geometry.GroundBox);
    }

    [Fact]
    public void Bounds_turn_with_the_component()
    {
        var resistor = TestSchematicPart("resistor", 100, 100, 90);
        Assert.Equal(new DrawBox(60, 80, 80, 120), Geometry.Bounds(resistor));
        var flat = TestSchematicPart("resistor", 100, 100, 0);
        Assert.Equal(new DrawBox(80, 60, 120, 80), Geometry.Bounds(flat));
        Assert.True(Geometry.Bounds(flat).Overlaps(Geometry.Bounds(resistor)));
        Assert.False(new DrawBox(0, 0, 10, 10).Overlaps(new DrawBox(10, 0, 10, 10)));
    }

    private static ComponentDocument TestSchematicPart(string type, double x, double y, double rotation) => new()
    {
        Id = "X1",
        Type = type,
        Pins = ["1", "2"],
        Layout = new LayoutDocument { X = x, Y = y, Rotation = rotation },
    };

    private static void AssertLaidOut(CircuitDocument circuit)
    {
        foreach (var component in circuit.Components)
        {
            Assert.Equal(Geometry.Snap(component.Layout.X), component.Layout.X);
            Assert.Equal(Geometry.Snap(component.Layout.Y), component.Layout.Y);
            Assert.Contains(component.Layout.Rotation, new double[] { 0, 90, 180, 270 });
        }

        // No two symbols overlap.
        var boxes = circuit.Components.Select(component => (component.Id, Box: Geometry.Bounds(component))).ToList();
        for (var i = 0; i < boxes.Count; i++)
        {
            for (var j = i + 1; j < boxes.Count; j++)
            {
                Assert.False(boxes[i].Box.Overlaps(boxes[j].Box), $"{boxes[i].Id} overlaps {boxes[j].Id}");
            }
        }

        // Every net's wires start and end on that net's own pins, at the pins' drawn positions, and join all of them.
        var components = circuit.Components.ToDictionary(component => component.Id, StringComparer.Ordinal);
        var routes = WireRouter.RouteAll(circuit);
        foreach (var net in circuit.Nets)
        {
            var pins = net.Connections.Select(pin => new PinRef(pin.ComponentId, pin.Pin)).ToHashSet();
            var wires = routes.Where(route => route.NetId == net.Id).ToList();
            Assert.Equal(pins.Count - 1, wires.Count);
            var joined = new Dictionary<PinRef, PinRef>();
            PinRef Find(PinRef pin) => joined.TryGetValue(pin, out var parent) && parent != pin ? Find(parent) : pin;
            foreach (var wire in wires)
            {
                Assert.Contains(wire.From, pins);
                Assert.Contains(wire.To, pins);
                Assert.Equal(Geometry.Pin(components[wire.From.ComponentId], wire.From.Pin)!.At, wire.Points[0]);
                Assert.Equal(Geometry.Pin(components[wire.To.ComponentId], wire.To.Pin)!.At, wire.Points[^1]);
                joined[Find(wire.From)] = Find(wire.To);
            }

            Assert.Single(pins.Select(Find).Distinct());
        }

        // The laid-out circuit still edits and solves like any other.
        var editor = new CircuitEditor(new ProjectDocument { Modules = new ProjectModules { Circuits = circuit } });
        Assert.True(new CircuitsModule().Calculate(editor.Project).Succeeded);
    }
}
