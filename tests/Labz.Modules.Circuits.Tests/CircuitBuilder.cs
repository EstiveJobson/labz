using Labz.Core.Project;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Project;

namespace Labz.Modules.Circuits.Tests;

/// <summary>Builds fixture circuits as project documents, so tests go through the real mapper.</summary>
internal sealed class CircuitBuilder
{
    private readonly CircuitDocument _circuit = new();

    public CircuitBuilder Add(string id, string type, params (string Name, string Value)[] parameters)
    {
        _circuit.Components.Add(new ComponentDocument
        {
            Id = id,
            Type = type,
            Pins = [.. ComponentLibrary.Get(type).Pins],
            Params = parameters.ToDictionary(parameter => parameter.Name, parameter => parameter.Value, StringComparer.Ordinal),
        });
        return this;
    }

    public CircuitBuilder Resistor(string id, string resistance) => Add(id, ComponentLibrary.Resistor, ("resistance", resistance));

    public CircuitBuilder Source(string id, string voltage) => Add(id, ComponentLibrary.DcVoltageSource, ("voltage", voltage));

    public CircuitBuilder Led(string id, string forwardVoltage = "3 V") => Add(id, ComponentLibrary.Led, ("forwardVoltage", forwardVoltage));

    public CircuitBuilder Switch(string id, bool closed) =>
        Add(id, ComponentLibrary.Switch, ("state", closed ? ComponentLibrary.SwitchClosed : ComponentLibrary.SwitchOpen));

    public CircuitBuilder Ground(string id = "GND") => Add(id, ComponentLibrary.Ground);

    /// <summary>A net; pins are written "R1.1".</summary>
    public CircuitBuilder Net(string id, params string[] pins)
    {
        _circuit.Nets.Add(new NetDocument
        {
            Id = id,
            Connections = pins.Select(pin =>
            {
                var dot = pin.LastIndexOf('.');
                return new PinEndpoint { ComponentId = pin[..dot], Pin = pin[(dot + 1)..] };
            }).ToList(),
        });
        return this;
    }

    public CircuitBuilder Usage(string target, double hoursPerDay)
    {
        _circuit.UsageProfiles.Add(new UsageProfileDocument { Target = target, HoursPerDay = hoursPerDay });
        return this;
    }

    public ProjectDocument Document() => new()
    {
        Id = "00000000-0000-4000-8000-000000000001",
        Name = "Teste",
        Modules = new ProjectModules { Circuits = _circuit },
    };

    public CircuitModel Build()
    {
        var mapped = CircuitProjectMapper.Map(Document());
        Assert.Empty(mapped.Problems);
        return mapped.Model!;
    }
}
