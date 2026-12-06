using Labz.Core.Project;

namespace Labz.Modules.Circuits.Editing;

/// <summary>Deep copies of a circuit, for undo snapshots. Nothing is shared with the source.</summary>
public static class CircuitCloner
{
    public static CircuitDocument Clone(CircuitDocument circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        return new CircuitDocument
        {
            Components = [.. circuit.Components.Select(Clone)],
            Nets = [.. circuit.Nets.Select(net => new NetDocument
            {
                Id = net.Id,
                Connections = [.. net.Connections.Select(pin => new PinEndpoint { ComponentId = pin.ComponentId, Pin = pin.Pin })],
            })],
            UsageProfiles = [.. circuit.UsageProfiles.Select(profile => new UsageProfileDocument { Target = profile.Target, HoursPerDay = profile.HoursPerDay })],
            Analyses = [.. circuit.Analyses.Select(analysis => new AnalysisDocument { Type = analysis.Type, Step = analysis.Step, Stop = analysis.Stop })],
        };
    }

    public static ComponentDocument Clone(ComponentDocument component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return new ComponentDocument
        {
            Id = component.Id,
            Type = component.Type,
            Params = new Dictionary<string, string>(component.Params, StringComparer.Ordinal),
            Pins = [.. component.Pins],
            Layout = new LayoutDocument { X = component.Layout.X, Y = component.Layout.Y, Rotation = component.Layout.Rotation },
        };
    }
}
