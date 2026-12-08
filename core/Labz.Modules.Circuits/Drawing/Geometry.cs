using Labz.Core.Project;
using Labz.Modules.Circuits.Library;

namespace Labz.Modules.Circuits.Drawing;

/// <summary>A point on the schematic, in pixels at 100% zoom.</summary>
public readonly record struct DrawPoint(double X, double Y);

/// <summary>An axis-aligned box on the schematic.</summary>
public readonly record struct DrawBox(double X, double Y, double Width, double Height)
{
    /// <summary>True when the two boxes share some area; boxes that only touch do not overlap.</summary>
    public bool Overlaps(DrawBox other) =>
        X < other.X + other.Width && other.X < X + Width && Y < other.Y + other.Height && other.Y < Y + Height;
}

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

    /// <summary>
    /// The drawing box of a component, in absolute coordinates. These are the same boxes the web draws
    /// symbols in (<c>baseBox</c> in <c>web/src/canvas/geometry.ts</c>): 120 × 80 around a two-pin body at
    /// rotation 0, and 40 × 60 for ground, turned with the component about pin 1.
    /// </summary>
    public static DrawBox Bounds(ComponentDocument component)
    {
        ArgumentNullException.ThrowIfNull(component);
        var box = component.Type == ComponentLibrary.Ground ? GroundBox : TwoPinBox;
        var rotation = NormalizeRotation(component.Layout.Rotation);
        var a = Rotate(new DrawPoint(box.X, box.Y), rotation);
        var b = Rotate(new DrawPoint(box.X + box.Width, box.Y + box.Height), rotation);
        return new DrawBox(
            component.Layout.X + Math.Min(a.X, b.X),
            component.Layout.Y + Math.Min(a.Y, b.Y),
            Math.Abs(b.X - a.X),
            Math.Abs(b.Y - a.Y));
    }

    /// <summary>The box at rotation 0 relative to pin 1, for two-pin parts.</summary>
    public static DrawBox TwoPinBox { get; } = new(-20, -40, 120, 80);

    /// <summary>The box at rotation 0 relative to the pin, for ground.</summary>
    public static DrawBox GroundBox { get; } = new(-20, -20, 40, 60);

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
