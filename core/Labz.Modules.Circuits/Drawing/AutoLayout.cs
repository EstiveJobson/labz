using Labz.Core.Project;
using Labz.Modules.Circuits.Library;

namespace Labz.Modules.Circuits.Drawing;

/// <summary>
/// Places a circuit that has no drawing yet, such as one Grok proposed (old rule R2: the app draws the
/// schematic itself). The layout is deterministic and simple to review: parts stand upright with pin 1 on
/// top (so a source shows + above −), in columns by how many nets away from the first source they are,
/// one grid-aligned cell per part, and ground symbols in a row below. Cells are larger than the drawing
/// boxes of <see cref="Geometry.Bounds"/>, so no two symbols overlap, and the gaps between cells are the
/// channels <see cref="WireRouter"/> routes wires through.
/// A circuit too large for that (more than <see cref="MaxColumns"/> columns or <see cref="MaxRows"/> parts in
/// one column) is packed instead: parts in the same order (by column, then as listed) fill columns from top
/// to bottom, at most <see cref="MaxColumns"/> of them, with the column height that keeps the drawing closest
/// to a square; ground symbols wrap at <see cref="MaxColumns"/> per row (PR17-P3-5).
/// </summary>
public static class AutoLayout
{
    public const double Left = 120;
    public const double Top = 80;
    public const double ColumnWidth = 160;
    public const double RowHeight = 160;
    public const double GroundRowHeight = 100;

    /// <summary>Columns of one drawing; a wider circuit wraps into taller columns.</summary>
    public const int MaxColumns = 8;

    /// <summary>Parts in one column of the plain layout (4,000 px) before it is packed instead.</summary>
    public const int MaxRows = 25;

    /// <summary>Upright: pin 1 on top, the second pin 80 px below it.</summary>
    public const int Upright = 90;

    /// <summary>Sets the layout of every component of <paramref name="circuit"/>. Nets are not changed.</summary>
    public static void Place(CircuitDocument circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        var parts = circuit.Components.Where(component => component.Type != ComponentLibrary.Ground).ToList();
        var grounds = circuit.Components.Where(component => component.Type == ComponentLibrary.Ground).ToList();
        var columns = Columns(circuit, parts);
        var groups = parts.GroupBy(component => columns[component.Id]).OrderBy(group => group.Key).Select(group => group.ToList()).ToList();
        var cells = groups.Count <= MaxColumns && groups.All(group => group.Count <= MaxRows)
            ? groups
            : Pack([.. groups.SelectMany(group => group)]);

        for (var column = 0; column < cells.Count; column++)
        {
            for (var row = 0; row < cells[column].Count; row++)
            {
                cells[column][row].Layout = new LayoutDocument
                {
                    X = Left + (column * ColumnWidth),
                    Y = Top + (row * RowHeight),
                    Rotation = Upright,
                };
            }
        }

        var groundY = Top + (Math.Max(1, cells.Count == 0 ? 1 : cells.Max(cell => cell.Count)) * RowHeight) + 20;
        for (var index = 0; index < grounds.Count; index++)
        {
            grounds[index].Layout = new LayoutDocument
            {
                X = Left + (index % MaxColumns * ColumnWidth),
                Y = groundY + (index / MaxColumns * GroundRowHeight),
                Rotation = 0,
            };
        }
    }

    /// <summary>
    /// Columns of at most <see cref="MaxColumns"/>, filled in order, with the height that gives the smallest
    /// larger side; on a tie, the taller columns (fewer of them).
    /// </summary>
    private static List<List<ComponentDocument>> Pack(List<ComponentDocument> ordered)
    {
        var minimum = (ordered.Count + MaxColumns - 1) / MaxColumns;
        var best = minimum;
        var bestSide = double.MaxValue;
        for (var height = ordered.Count; height >= minimum; height--)
        {
            var count = (ordered.Count + height - 1) / height;
            var side = Math.Max(count * ColumnWidth, height * RowHeight);
            if (side < bestSide)
            {
                (best, bestSide) = (height, side);
            }
        }

        return [.. ordered.Chunk(best).Select(column => column.ToList())];
    }

    /// <summary>
    /// Column of each part: its distance, in shared nets, from the sources (a breadth-first walk that
    /// ignores the ground net). Sources come first in the order the circuit lists them; a part no walk
    /// reaches goes after the last column.
    /// </summary>
    private static Dictionary<string, int> Columns(CircuitDocument circuit, List<ComponentDocument> parts)
    {
        var grounds = circuit.Components.Where(component => component.Type == ComponentLibrary.Ground)
            .Select(component => component.Id)
            .ToHashSet(StringComparer.Ordinal);
        var neighbours = parts.ToDictionary(component => component.Id, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var net in circuit.Nets)
        {
            if (net.Connections.Any(pin => grounds.Contains(pin.ComponentId)))
            {
                continue;
            }

            var members = net.Connections.Select(pin => pin.ComponentId)
                .Where(neighbours.ContainsKey)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            foreach (var member in members)
            {
                neighbours[member].AddRange(members.Where(other => other != member));
            }
        }

        var columns = new Dictionary<string, int>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        var roots = parts.Where(component => IsSource(component.Type)).Select(component => component.Id).ToList();
        if (roots.Count == 0 && parts.Count > 0)
        {
            roots.Add(parts[0].Id);
        }

        // Each source starts its own walk only if an earlier walk did not reach it, so a battery charged
        // by a panel sits to the right of the panel instead of in column 0.
        foreach (var root in roots)
        {
            if (columns.ContainsKey(root))
            {
                continue;
            }

            columns[root] = 0;
            queue.Enqueue(root);
            while (queue.TryDequeue(out var current))
            {
                foreach (var next in neighbours[current])
                {
                    if (columns.TryAdd(next, columns[current] + 1))
                    {
                        queue.Enqueue(next);
                    }
                }
            }
        }

        var last = columns.Count == 0 ? -1 : columns.Values.Max();
        foreach (var component in parts.Where(component => !columns.ContainsKey(component.Id)))
        {
            columns[component.Id] = last + 1;
        }

        return columns;
    }

    private static bool IsSource(string type) =>
        type is ComponentLibrary.SolarPanel or ComponentLibrary.DcVoltageSource or ComponentLibrary.Battery;
}
