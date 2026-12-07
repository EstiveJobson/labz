using Labz.Core.Project;
using Labz.Modules.Circuits.Library;

namespace Labz.Modules.Circuits.Drawing;

/// <summary>
/// Places a circuit that has no drawing yet, such as one Grok proposed (old rule R2: the app draws the
/// schematic itself). The layout is deterministic and simple to review: parts stand upright with pin 1 on
/// top (so a source shows + above −), in columns by how many nets away from the first source they are,
/// one grid-aligned cell per part, and ground symbols in a row below. Cells are larger than the drawing
/// boxes of <see cref="Geometry.Bounds"/>, so no two symbols overlap. Wires come from <see cref="WireRouter"/>.
/// </summary>
public static class AutoLayout
{
    public const double Left = 120;
    public const double Top = 80;
    public const double ColumnWidth = 160;
    public const double RowHeight = 160;

    /// <summary>Upright: pin 1 on top, the second pin 80 px below it.</summary>
    public const int Upright = 90;

    /// <summary>Sets the layout of every component of <paramref name="circuit"/>. Nets are not changed.</summary>
    public static void Place(CircuitDocument circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        var parts = circuit.Components.Where(component => component.Type != ComponentLibrary.Ground).ToList();
        var grounds = circuit.Components.Where(component => component.Type == ComponentLibrary.Ground).ToList();
        var columns = Columns(circuit, parts);

        var rows = new Dictionary<int, int>();
        foreach (var component in parts)
        {
            var column = columns[component.Id];
            var row = rows.GetValueOrDefault(column);
            rows[column] = row + 1;
            component.Layout = new LayoutDocument
            {
                X = Left + (column * ColumnWidth),
                Y = Top + (row * RowHeight),
                Rotation = Upright,
            };
        }

        var groundY = Top + (Math.Max(1, rows.Count == 0 ? 1 : rows.Values.Max()) * RowHeight) + 20;
        for (var index = 0; index < grounds.Count; index++)
        {
            grounds[index].Layout = new LayoutDocument { X = Left + (index * ColumnWidth), Y = groundY, Rotation = 0 };
        }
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
            if (net.Id == "0" || net.Connections.Any(pin => grounds.Contains(pin.ComponentId)))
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
