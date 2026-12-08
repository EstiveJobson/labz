using Labz.Core.Project;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Tests.Model;

/// <summary>PR15-P2-1: on load, a net with the id "0" gets a fresh id; ground comes only from a Terra.</summary>
public sealed class GroundNetsTests
{
    [Fact]
    public void A_net_named_0_gets_the_smallest_free_n_id_and_keeps_its_pins()
    {
        var circuit = new CircuitBuilder()
            .Source("V1", "5 V")
            .Resistor("R1", "1 kΩ")
            .Ground()
            .Net("N1", "V1.+", "R1.1")
            .Net("0", "V1.-", "R1.2", "GND.g")
            .Document().Modules.Circuits;

        Assert.True(GroundNets.RenameLegacyGround(circuit));

        Assert.Equal(["N1", "N2"], circuit.Nets.Select(net => net.Id));
        Assert.Equal(["V1.-", "R1.2", "GND.g"], circuit.Nets[1].Connections.Select(pin => $"{pin.ComponentId}.{pin.Pin}"));
        Assert.False(GroundNets.RenameLegacyGround(circuit));
    }

    [Fact]
    public void A_circuit_with_no_net_named_0_is_left_as_it_is()
    {
        var circuit = new CircuitDocument { Nets = [new NetDocument { Id = "N_GND" }] };

        Assert.False(GroundNets.RenameLegacyGround(circuit));
        Assert.Equal("N_GND", Assert.Single(circuit.Nets).Id);
    }
}
