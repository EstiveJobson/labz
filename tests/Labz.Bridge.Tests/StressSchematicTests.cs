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
}
