using System.Globalization;
using Labz.Core.Project;
using Labz.Modules.Circuits;

namespace Labz.Bridge;

/// <summary>A valid series circuit of 500 parts, laid out on the existing grid, for the spike measurements.</summary>
public static class StressSchematic
{
    public const int ComponentCount = 500;

    public const int ResistorCount = 498;

    public static ProjectDocument Create(TimeProvider? clock = null)
    {
        var time = clock ?? TimeProvider.System;
        var session = SchematicSession.CreateBlank(Strings.StressName, time.GetUtcNow(), "spike", time);
        const int columns = 20;
        const double step = 160;
        session.Place("ground", step, step);
        session.Place("dc_voltage_source", step, step * 2);
        for (var index = 0; index < ResistorCount; index++)
        {
            var column = index % columns;
            var row = index / columns;
            session.Place("resistor", (step * 2) + (column * step), step + (row * step));
        }

        session.ConnectPins("V1", "-", "GND1", "g");
        session.ConnectPins("V1", "+", "R1", "1");
        for (var number = 1; number < ResistorCount; number++)
        {
            var current = number.ToString(CultureInfo.InvariantCulture);
            var next = (number + 1).ToString(CultureInfo.InvariantCulture);
            session.ConnectPins("R" + current, "2", "R" + next, "1");
        }

        session.ConnectPins("R" + ResistorCount.ToString(CultureInfo.InvariantCulture), "2", "GND1", "g");
        return session.ToDocument();
    }
}
