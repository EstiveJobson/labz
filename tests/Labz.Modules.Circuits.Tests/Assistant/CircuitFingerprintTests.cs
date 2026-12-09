using Labz.Core.Project;
using Labz.Modules.Circuits.Assistant;

namespace Labz.Modules.Circuits.Tests.Assistant;

// PR17-P2-1: the fingerprint a Grok proposal is checked against changes with the circuit, never with the drawing.
public class CircuitFingerprintTests
{
    [Fact]
    public void Layout_net_ids_and_list_order_do_not_change_the_fingerprint()
    {
        var project = Samples.Ref1Document();
        var before = CircuitFingerprint.Of(project.Modules.Circuits);
        var circuits = project.Modules.Circuits;
        foreach (var component in circuits.Components)
        {
            component.Layout = new LayoutDocument { X = component.Layout.X + 40, Y = component.Layout.Y - 20, Rotation = 90 };
        }

        circuits.Components.Reverse();
        circuits.Nets.Reverse();
        circuits.Nets[0].Id = "N_RENAMED";
        circuits.Nets[0].Connections.Reverse();
        circuits.Analyses.Clear();

        Assert.Equal(before, CircuitFingerprint.Of(circuits));
        Assert.Matches("^[0-9a-f]{64}$", before);
    }

    [Theory]
    [InlineData("value")]
    [InlineData("component")]
    [InlineData("wire")]
    [InlineData("usage")]
    public void A_change_to_the_circuit_changes_the_fingerprint(string edit)
    {
        var circuits = Samples.Ref1Document().Modules.Circuits;
        var before = CircuitFingerprint.Of(circuits);
        switch (edit)
        {
            case "value":
                circuits.Components.Single(component => component.Id == "R2").Params["resistance"] = "160 Ω";
                break;
            case "component":
                circuits.Components.RemoveAll(component => component.Id == "R3");
                break;
            case "wire":
                circuits.Nets[0].Connections.RemoveAt(0);
                break;
            default:
                circuits.UsageProfiles[0].HoursPerDay += 1;
                break;
        }

        Assert.NotEqual(before, CircuitFingerprint.Of(circuits));
    }
}
