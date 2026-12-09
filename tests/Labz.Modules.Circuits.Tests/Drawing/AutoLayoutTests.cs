using Labz.Core.Project;
using Labz.Modules.Circuits.Assistant;
using Labz.Modules.Circuits.Drawing;
using Labz.Modules.Circuits.Editing;
using Labz.Modules.Circuits.Library;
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

    // PR17-P3-5: 198 resistors in series, 198 in parallel and 99 grounds used to be 31,840, 31,820 and
    // 15,820 px long, with wires through other symbols. They now fit in 8 columns, under 4,200 px tall
    // (25 rows of 160 px plus the ground row), with no wire through a symbol that is not one of its ends.
    [Theory]
    [InlineData("series")]
    [InlineData("parallel")]
    [InlineData("grounds")]
    public void A_large_circuit_is_packed_and_no_wire_crosses_a_symbol(string shape)
    {
        var circuit = shape switch
        {
            "series" => Series(198),
            "parallel" => Parallel(198),
            _ => Grounds(99),
        };

        AutoLayout.Place(circuit);

        AssertLaidOut(circuit, solve: false);
        var boxes = circuit.Components.Select(Geometry.Bounds).ToList();
        var width = boxes.Max(box => box.X + box.Width) - boxes.Min(box => box.X);
        var height = boxes.Max(box => box.Y + box.Height) - boxes.Min(box => box.Y);
        Assert.InRange(width, 0, AutoLayout.MaxColumns * AutoLayout.ColumnWidth);
        Assert.InRange(height, 0, 4200);
    }

    // PR17-P3-5: a small circuit keeps its plain layout, one column per distance from the source.
    [Fact]
    public void A_small_circuit_keeps_one_column_per_distance()
    {
        var circuit = Series(3);

        AutoLayout.Place(circuit);

        Assert.Equal([120, 280, 440, 600], circuit.Components.Where(component => component.Type != ComponentLibrary.Ground).Select(component => component.Layout.X));
        Assert.All(circuit.Components.Where(component => component.Type != ComponentLibrary.Ground), component => Assert.Equal(AutoLayout.Top, component.Layout.Y));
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

    /// <summary>Wire segments that run through the box of a symbol that is neither end of the wire.</summary>
    internal static List<string> Crossings(CircuitDocument circuit)
    {
        var found = new List<string>();
        foreach (var wire in WireRouter.RouteAll(circuit))
        {
            for (var index = 1; index < wire.Points.Count; index++)
            {
                var (a, b) = (wire.Points[index - 1], wire.Points[index]);
                var segment = new DrawBox(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
                foreach (var component in circuit.Components)
                {
                    if (component.Id != wire.From.ComponentId && component.Id != wire.To.ComponentId && Enters(segment, Geometry.Bounds(component)))
                    {
                        found.Add($"{wire.Id} crosses {component.Id}");
                    }
                }
            }
        }

        return found;

        // A segment is a box of zero width or height; it enters when it lies strictly inside along one axis
        // and overlaps the open interval along the other.
        static bool Enters(DrawBox segment, DrawBox box) =>
            segment.X < box.X + box.Width && box.X < segment.X + segment.Width
            && segment.Y < box.Y + box.Height && box.Y < segment.Y + segment.Height
            || (segment.Width == 0 && segment.X > box.X && segment.X < box.X + box.Width && segment.Y < box.Y + box.Height && box.Y < segment.Y + segment.Height)
            || (segment.Height == 0 && segment.Y > box.Y && segment.Y < box.Y + box.Height && segment.X < box.X + box.Width && box.X < segment.X + segment.Width);
    }

    private static CircuitDocument Series(int count)
    {
        var parts = new List<ComponentDocument> { Part("V1", ComponentLibrary.DcVoltageSource) };
        var nets = new List<NetDocument> { Net("N0", ("V1", "+"), ("R1", "1")) };
        for (var index = 1; index <= count; index++)
        {
            parts.Add(Part($"R{index}", ComponentLibrary.Resistor));
            if (index < count)
            {
                nets.Add(Net($"N{index}", ($"R{index}", "2"), ($"R{index + 1}", "1")));
            }
        }

        parts.Add(Part("GND", ComponentLibrary.Ground));
        nets.Add(Net("NG", ("V1", "-"), ($"R{count}", "2"), ("GND", "g")));
        return new CircuitDocument { Components = parts, Nets = nets };
    }

    private static CircuitDocument Parallel(int count)
    {
        var parts = new List<ComponentDocument> { Part("V1", ComponentLibrary.DcVoltageSource) };
        var top = new List<(string, string)> { ("V1", "+") };
        var bottom = new List<(string, string)> { ("V1", "-") };
        for (var index = 1; index <= count; index++)
        {
            parts.Add(Part($"R{index}", ComponentLibrary.Resistor));
            top.Add(($"R{index}", "1"));
            bottom.Add(($"R{index}", "2"));
        }

        parts.Add(Part("GND", ComponentLibrary.Ground));
        bottom.Add(("GND", "g"));
        return new CircuitDocument { Components = parts, Nets = [Net("NA", [.. top]), Net("NG", [.. bottom])] };
    }

    /// <summary>A source and resistors in parallel, each resistor with its own ground symbol.</summary>
    private static CircuitDocument Grounds(int count)
    {
        var parts = new List<ComponentDocument> { Part("V1", ComponentLibrary.DcVoltageSource) };
        var top = new List<(string, string)> { ("V1", "+") };
        var nets = new List<NetDocument>();
        for (var index = 1; index <= count; index++)
        {
            parts.Add(Part($"R{index}", ComponentLibrary.Resistor));
            parts.Add(Part($"GND{index}", ComponentLibrary.Ground));
            top.Add(($"R{index}", "1"));
            nets.Add(index == 1
                ? Net("NG1", ("V1", "-"), ("R1", "2"), ("GND1", "g"))
                : Net($"NG{index}", ($"R{index}", "2"), ($"GND{index}", "g")));
        }

        nets.Insert(0, Net("NA", [.. top]));
        return new CircuitDocument { Components = parts, Nets = nets };
    }

    private static ComponentDocument Part(string id, string type) => new() { Id = id, Type = type, Pins = [.. ComponentLibrary.Get(type).Pins] };

    private static NetDocument Net(string id, params (string Component, string Pin)[] pins) => new()
    {
        Id = id,
        Connections = [.. pins.Select(pin => new PinEndpoint { ComponentId = pin.Component, Pin = pin.Pin })],
    };

    private static void AssertLaidOut(CircuitDocument circuit, bool solve = true)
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

        // No wire runs through a symbol that is not one of its two ends (PR17-P3-5).
        Assert.Empty(Crossings(circuit));
        if (!solve)
        {
            return;
        }

        // The laid-out circuit still edits and solves like any other.
        var editor = new CircuitEditor(new ProjectDocument { Modules = new ProjectModules { Circuits = circuit } });
        Assert.True(new CircuitsModule().Calculate(editor.Project).Succeeded);
    }
}
