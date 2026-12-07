using Labz.Core.Project;
using Labz.Modules.Circuits.Library;

namespace Labz.Modules.Circuits.Drawing;

/// <summary>A point on the schematic, in pixels at 100% zoom.</summary>
public readonly record struct DrawPoint(double X, double Y);

/// <summary>Where one pin sits and which way a wire leaves it (a unit vector along x or y).</summary>
public sealed record PinPlacement(string ComponentId, string Pin, DrawPoint At, DrawPoint Exit);

/// <summary>
/// Drawing geometry for the schematic. The layout position of a component is its first pin. A
/// two-pin body is 80 px long and lies along +x at rotation 0, so the second pin sits 80 px to the
/// right. Rotation turns clockwise about the first pin in steps of 90°. Ground has one pin with the
/// symbol below it. Positions snap to a 20 px grid, so pins always land on grid dots.
/// </summary>
public static class Geometry
{
    public const double GridSize = 20;
    public const double BodyLength = 80;

    /// <summary>Rounds a coordinate to the nearest grid line.</summary>
    public static double Snap(double value) =>
        Math.Round(value / GridSize, MidpointRounding.AwayFromZero) * GridSize;

    /// <summary>Normalizes any angle to 0, 90, 180 or 270 (nearest quarter turn).</summary>
    public static int NormalizeRotation(double degrees)
    {
        if (!double.IsFinite(degrees))
        {
            return 0;
        }

        var quarter = (long)Math.Round(degrees / 90, MidpointRounding.AwayFromZero);
        return (int)(((quarter % 4) + 4) % 4) * 90;
    }

    /// <summary>The pins of a component in library order, or in the document's order for an unknown type.</summary>
    public static IReadOnlyList<PinPlacement> Pins(ComponentDocument component)
    {
        ArgumentNullException.ThrowIfNull(component);
        var names = ComponentLibrary.TryGet(component.Type, out var definition) ? definition.Pins : component.Pins;
        var rotation = NormalizeRotation(component.Layout.Rotation);
        var origin = new DrawPoint(component.Layout.X, component.Layout.Y);
        var placements = new PinPlacement[names.Count];
        for (var index = 0; index < names.Count; index++)
        {
            var (offset, exit) = LocalPin(names.Count, index);
            var turnedOffset = Rotate(offset, rotation);
            placements[index] = new PinPlacement(
                component.Id,
                names[index],
                new DrawPoint(origin.X + turnedOffset.X, origin.Y + turnedOffset.Y),
                Rotate(exit, rotation));
        }

        return placements;
    }

    /// <summary>One pin of a component, or null if the component has no pin of that name.</summary>
    public static PinPlacement? Pin(ComponentDocument component, string pin)
    {
        foreach (var placement in Pins(component))
        {
            if (placement.Pin == pin)
            {
                return placement;
            }
        }

        return null;
    }

    /// <summary>Clockwise rotation in screen coordinates (y grows downwards).</summary>
    public static DrawPoint Rotate(DrawPoint point, int rotation) => rotation switch
    {
        90 => new DrawPoint(-point.Y, point.X),
        180 => new DrawPoint(-point.X, -point.Y),
        270 => new DrawPoint(point.Y, -point.X),
        _ => point,
    };

    private static (DrawPoint Offset, DrawPoint Exit) LocalPin(int count, int index)
    {
        if (count == 1)
        {
            // Ground: the symbol hangs below the pin, so the wire leaves upwards.
            return (new DrawPoint(0, 0), new DrawPoint(0, -1));
        }

        // Pins after the second do not exist in the v0 library; spread them along the body anyway.
        return index == 0
            ? (new DrawPoint(0, 0), new DrawPoint(-1, 0))
            : (new DrawPoint(BodyLength * index, 0), new DrawPoint(1, 0));
    }
}
