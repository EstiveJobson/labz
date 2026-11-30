using System.Text;
using FluentAssertions;
using Labz.Bridge;
using Labz.Modules.Circuits;

namespace Labz.Bridge.Tests;

public class StressSchematicTests
{
    [Fact]
    public void Generated_circuit_has_500_components_wires_and_no_problems()
    {
        var session = EditorSession.FromDocument(StressSchematic.Create(new FixedClock()), new FixedClock());
        session.Schematic.State.Components.Should().HaveCount(StressSchematic.ComponentCount);

        var payload = BridgeAssert.Read<StateChangedPayload>(session.StateChangedEvent()).Payload;
        payload.Components.Should().HaveCount(StressSchematic.ComponentCount);
        payload.Wires.Should().NotBeEmpty();
        payload.Problems.Should().BeEmpty();
        CircuitDiagnostics.Check(CircuitMapper.ToCircuit(session.Schematic.State)).Should().BeEmpty();
    }

    [Fact]
    public void Moving_one_part_patches_that_part_and_matches_a_full_projection()
    {
        var session = EditorSession.FromDocument(StressSchematic.Create(new FixedClock()), new FixedClock());
        var full = session.StateChangedEvent();
        var before = BridgeAssert.Read<StateChangedPayload>(full).Payload;
        Encoding.UTF8.GetByteCount(full).Should().BeGreaterThan(100_000);

        var events = session.Handle(
            """{"v":1,"type":"moveComponent","id":"move-r250","payload":{"componentId":"R250","x":500,"y":500}}""");
        var patchJson = events.Single();
        Encoding.UTF8.GetByteCount(patchJson).Should().BeLessThan(20_000);
        var patch = BridgeAssert.Read<StatePatchPayload>(patchJson);
        patch.ReplyTo.Should().Be("move-r250");
        patch.Payload.Components.Should().ContainSingle(component => component.Id == "R250");
        patch.Payload.RemovedComponentIds.Should().BeNull();
        patch.Payload.Nets.Should().BeNull();
        patch.Payload.Problems.Should().BeNull();

        var applied = StateProjection.Apply(before, patch.Payload);
        var fresh = StateProjection.Project(session.Schematic.State);
        applied.Components.Should().HaveCount(fresh.Components.Count);
        applied.Wires.Should().HaveCount(fresh.Wires.Count);
        applied.Should().BeEquivalentTo(fresh);
    }
}
