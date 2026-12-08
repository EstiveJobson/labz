using Labz.Core.Project;
using Labz.Modules.Circuits.Library;

namespace Labz.Modules.Circuits.Editing;

/// <summary>
/// The schematic the "Diagnóstico" menu generates to measure performance. A 12 V source and a ground
/// feed rows of 20 resistors in series; each row starts on the source net and ends on ground. Every
/// net inside a row has two pins, so moving a resistor touches two short wires. From three components
/// up the circuit has no problems and solves.
/// </summary>
public static class TestSchematic
{
    public const int MinCount = 1;
    public const int MaxCount = 1000;
    public const int RowLength = 20;

    private const double Left = 160;
    private const double Top = 60;
    private const double Pitch = 120;
    private const double RowHeight = 80;

    public static ProjectDocument Create(int count, string name, string id, DateTimeOffset createdAt)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, MinCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxCount);
        var circuit = new CircuitDocument();
        var project = new ProjectDocument { Id = id, Name = name, CreatedAt = createdAt, Modules = new ProjectModules { Circuits = circuit } };

        circuit.Components.Add(Component("GND1", ComponentLibrary.Ground, 40, Top + 160, 0));
        if (count == 1)
        {
            return project;
        }

        circuit.Components.Add(Component("V1", ComponentLibrary.DcVoltageSource, 40, Top, 90, ("voltage", "12 V")));
        var supply = new NetDocument { Id = "VCC", Connections = [Pin("V1", "+")] };
        var ground = new NetDocument { Id = "N_GND", Connections = [Pin("V1", "-"), Pin("GND1", "g")] };

        var resistors = count - 2;
        for (var index = 0; index < resistors; index++)
        {
            var row = index / RowLength;
            var column = index % RowLength;
            var id2 = $"R{index + 1}";
            circuit.Components.Add(Component(id2, ComponentLibrary.Resistor, Left + (column * Pitch), Top + (row * RowHeight), 0, ("resistance", "1 kΩ")));

            var first = column == 0;
            var last = column == RowLength - 1 || index == resistors - 1;
            if (first)
            {
                supply.Connections.Add(Pin(id2, "1"));
            }
            else
            {
                circuit.Nets.Add(new NetDocument { Id = $"N{index}", Connections = [Pin($"R{index}", "2"), Pin(id2, "1")] });
            }

            if (last)
            {
                ground.Connections.Add(Pin(id2, "2"));
            }
        }

        if (supply.Connections.Count >= 2)
        {
            circuit.Nets.Insert(0, supply);
        }

        circuit.Nets.Insert(supply.Connections.Count >= 2 ? 1 : 0, ground);
        return project;
    }

    private static ComponentDocument Component(string id, string type, double x, double y, double rotation, params (string Name, string Text)[] parameters) => new()
    {
        Id = id,
        Type = type,
        Pins = [.. ComponentLibrary.Get(type).Pins],
        Params = parameters.ToDictionary(parameter => parameter.Name, parameter => parameter.Text, StringComparer.Ordinal),
        Layout = new LayoutDocument { X = x, Y = y, Rotation = rotation },
    };

    private static PinEndpoint Pin(string componentId, string pin) => new() { ComponentId = componentId, Pin = pin };
}
