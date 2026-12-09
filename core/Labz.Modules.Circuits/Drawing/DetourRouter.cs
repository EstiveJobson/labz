using Labz.Core.Project;

namespace Labz.Modules.Circuits.Drawing;

/// <summary>A symbol box that a wire must stay out of, and the component it belongs to.</summary>
public readonly record struct Obstacle(string ComponentId, DrawBox Box);

/// <summary>
/// Keeps wires out of symbols (PR17-P3-5). A wire may run inside a box only along the short stub from
/// one of its own pins to the edge of that pin's own box; every other point of every box is closed.
/// When the plain path of <see cref="WireRouter"/> breaks that rule, <see cref="Find"/> searches the
/// 20 px grid for an orthogonal path through the free channels between symbols: shortest first, with a
/// cost for each bend and for running along a box edge. Vertical runs prefer one of three tracks chosen
/// from the net id, so wires of different nets in one channel tend to keep apart. The search is
/// deterministic: the same document always gives the same wires.
/// </summary>
public static class DetourRouter
{
    private const double Step = Geometry.GridSize;
    private const int BendCost = 4;
    private const int EdgeCost = 1;
    private const int TrackCost = 1;

    /// <summary>Cells searched around the two pins before the search widens to every symbol.</summary>
    private const int Margin = 12;

    /// <summary>A search window larger than this gives up and keeps the plain path.</summary>
    private const long MaxCells = 600_000;

    private const double Epsilon = 1e-6;

    // Right, down, left, up.
    private static readonly int[] Dx = [1, 0, -1, 0];
    private static readonly int[] Dy = [0, 1, 0, -1];

    /// <summary>The boxes of every component.</summary>
    public static IReadOnlyList<Obstacle> Obstacles(IEnumerable<ComponentDocument> components)
    {
        ArgumentNullException.ThrowIfNull(components);
        return [.. components.Select(component => new Obstacle(component.Id, Geometry.Bounds(component)))];
    }

    /// <summary>
    /// True when no segment of <paramref name="points"/> enters a box, except along the stub of
    /// <paramref name="from"/> or <paramref name="to"/> inside that pin's own box.
    /// </summary>
    public static bool IsClear(IReadOnlyList<DrawPoint> points, PinPlacement from, PinPlacement to, IReadOnlyList<Obstacle> obstacles)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(obstacles);
        for (var index = 1; index < points.Count; index++)
        {
            var (a, b) = (points[index - 1], points[index]);
            foreach (var obstacle in obstacles)
            {
                if (Inside(a, b, obstacle.Box) is not { } part)
                {
                    continue;
                }

                var stubs = new List<(DrawPoint, DrawPoint)>(2);
                if (obstacle.ComponentId == from.ComponentId)
                {
                    stubs.Add(Stub(from, obstacle.Box));
                }

                if (obstacle.ComponentId == to.ComponentId)
                {
                    stubs.Add(Stub(to, obstacle.Box));
                }

                if (!stubs.Any(stub => Covers(stub, part)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// The cheapest orthogonal path from <paramref name="from"/> to <paramref name="to"/> that stays out
    /// of every box, as its corner points; null when the pins are off the grid or no path exists.
    /// </summary>
    public static DrawPoint[]? Find(PinPlacement from, PinPlacement to, IReadOnlyList<Obstacle> obstacles, string netId)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(obstacles);
        if (!OnGrid(from.At) || !OnGrid(to.At))
        {
            return null;
        }

        var near = Search(from, to, obstacles, netId, Window(from, to, null));
        return near ?? Search(from, to, obstacles, netId, Window(from, to, obstacles));
    }

    private static DrawPoint[]? Search(PinPlacement from, PinPlacement to, IReadOnlyList<Obstacle> obstacles, string netId, (int X0, int Y0, int X1, int Y1) window)
    {
        var width = window.X1 - window.X0 + 1;
        var height = window.Y1 - window.Y0 + 1;
        if ((long)width * height > MaxCells)
        {
            return null;
        }

        var cells = width * height;
        var blocked = new bool[cells];
        var edge = new bool[cells];
        foreach (var obstacle in obstacles)
        {
            Mark(obstacle.Box, window, width, blocked, edge);
        }

        Open(from, obstacles, window, width, blocked, edge);
        Open(to, obstacles, window, width, blocked, edge);

        var start = Cell(from.At, window, width);
        var goal = Cell(to.At, window, width);
        var goalX = Grid(to.At.X);
        var goalY = Grid(to.At.Y);
        var track = Track(netId);

        var cost = new int[cells * 4];
        Array.Fill(cost, int.MaxValue);
        var parent = new int[cells * 4];
        var closed = new bool[cells * 4];
        var queue = new PriorityQueue<int, long>();
        long order = 0;
        var startState = (start * 4) + Direction(from.Exit);
        cost[startState] = 0;
        parent[startState] = -1;
        queue.Enqueue(startState, Priority(Heuristic(Grid(from.At.X), Grid(from.At.Y), goalX, goalY), order++));

        while (queue.TryDequeue(out var state, out _))
        {
            if (closed[state])
            {
                continue;
            }

            closed[state] = true;
            var cell = state / 4;
            if (cell == goal)
            {
                return Points(state, parent, window, width);
            }

            var direction = state % 4;
            var x = (cell % width) + window.X0;
            var y = (cell / width) + window.Y0;
            for (var next = 0; next < 4; next++)
            {
                if (next == (direction + 2) % 4)
                {
                    continue;
                }

                var nx = x + Dx[next];
                var ny = y + Dy[next];
                if (nx < window.X0 || nx > window.X1 || ny < window.Y0 || ny > window.Y1)
                {
                    continue;
                }

                var nextCell = ((ny - window.Y0) * width) + (nx - window.X0);
                if (blocked[nextCell])
                {
                    continue;
                }

                var step = 1
                    + (next != direction ? BendCost : 0)
                    + (edge[nextCell] ? EdgeCost : 0)
                    + (Dx[next] == 0 && Mod3(nx) != track ? TrackCost : 0);
                var nextState = (nextCell * 4) + next;
                var total = cost[state] + step;
                if (closed[nextState] || total >= cost[nextState])
                {
                    continue;
                }

                cost[nextState] = total;
                parent[nextState] = state;
                queue.Enqueue(nextState, Priority(total + Heuristic(nx, ny, goalX, goalY), order++));
            }
        }

        return null;
    }

    /// <summary>The two pins with a margin, or, when <paramref name="obstacles"/> is given, every box as well.</summary>
    private static (int X0, int Y0, int X1, int Y1) Window(PinPlacement from, PinPlacement to, IReadOnlyList<Obstacle>? obstacles)
    {
        var x0 = Math.Min(Grid(from.At.X), Grid(to.At.X)) - Margin;
        var y0 = Math.Min(Grid(from.At.Y), Grid(to.At.Y)) - Margin;
        var x1 = Math.Max(Grid(from.At.X), Grid(to.At.X)) + Margin;
        var y1 = Math.Max(Grid(from.At.Y), Grid(to.At.Y)) + Margin;
        foreach (var obstacle in obstacles ?? [])
        {
            x0 = Math.Min(x0, (int)Math.Floor(obstacle.Box.X / Step) - 2);
            y0 = Math.Min(y0, (int)Math.Floor(obstacle.Box.Y / Step) - 2);
            x1 = Math.Max(x1, (int)Math.Ceiling((obstacle.Box.X + obstacle.Box.Width) / Step) + 2);
            y1 = Math.Max(y1, (int)Math.Ceiling((obstacle.Box.Y + obstacle.Box.Height) / Step) + 2);
        }

        return (x0, y0, x1, y1);
    }

    /// <summary>Closes the grid points strictly inside a box and flags the ones on its edge.</summary>
    private static void Mark(DrawBox box, (int X0, int Y0, int X1, int Y1) window, int width, bool[] blocked, bool[] edge)
    {
        var gx0 = Math.Max(window.X0, (int)Math.Ceiling((box.X / Step) - Epsilon));
        var gx1 = Math.Min(window.X1, (int)Math.Floor(((box.X + box.Width) / Step) + Epsilon));
        var gy0 = Math.Max(window.Y0, (int)Math.Ceiling((box.Y / Step) - Epsilon));
        var gy1 = Math.Min(window.Y1, (int)Math.Floor(((box.Y + box.Height) / Step) + Epsilon));
        for (var gy = gy0; gy <= gy1; gy++)
        {
            var y = gy * Step;
            var rim = Math.Abs(y - box.Y) < Epsilon || Math.Abs(y - (box.Y + box.Height)) < Epsilon;
            for (var gx = gx0; gx <= gx1; gx++)
            {
                var x = gx * Step;
                var cell = ((gy - window.Y0) * width) + (gx - window.X0);
                if (rim || Math.Abs(x - box.X) < Epsilon || Math.Abs(x - (box.X + box.Width)) < Epsilon)
                {
                    edge[cell] = true;
                }
                else
                {
                    blocked[cell] = true;
                }
            }
        }
    }

    /// <summary>Opens a pin and its stub out to the edge of its own box.</summary>
    private static void Open(PinPlacement pin, IReadOnlyList<Obstacle> obstacles, (int X0, int Y0, int X1, int Y1) window, int width, bool[] blocked, bool[] edge)
    {
        var own = obstacles.FirstOrDefault(obstacle => obstacle.ComponentId == pin.ComponentId);
        var length = own.ComponentId is null ? 0 : StubLength(pin, own.Box);
        var steps = (int)Math.Round(length / Step);
        for (var index = 0; index <= steps; index++)
        {
            var x = Grid(pin.At.X) + (index * (int)pin.Exit.X);
            var y = Grid(pin.At.Y) + (index * (int)pin.Exit.Y);
            if (x < window.X0 || x > window.X1 || y < window.Y0 || y > window.Y1)
            {
                break;
            }

            var cell = ((y - window.Y0) * width) + (x - window.X0);
            blocked[cell] = false;
            edge[cell] = false;
        }
    }

    private static DrawPoint[] Points(int state, int[] parent, (int X0, int Y0, int X1, int Y1) window, int width)
    {
        var cells = new List<(int X, int Y, int Direction)>();
        for (var current = state; current >= 0; current = parent[current])
        {
            var cell = current / 4;
            cells.Add(((cell % width) + window.X0, (cell / width) + window.Y0, current % 4));
        }

        cells.Reverse();
        var points = new List<DrawPoint> { At(cells[0]) };
        for (var index = 1; index < cells.Count - 1; index++)
        {
            if (cells[index + 1].Direction != cells[index].Direction)
            {
                points.Add(At(cells[index]));
            }
        }

        points.Add(At(cells[^1]));
        return [.. points];

        static DrawPoint At((int X, int Y, int Direction) cell) => new(cell.X * Step, cell.Y * Step);
    }

    /// <summary>The part of segment a–b strictly inside the box, or null.</summary>
    private static (DrawPoint, DrawPoint)? Inside(DrawPoint a, DrawPoint b, DrawBox box)
    {
        if (a.Y == b.Y)
        {
            var (lo, hi) = (Math.Min(a.X, b.X), Math.Max(a.X, b.X));
            if (a.Y <= box.Y || a.Y >= box.Y + box.Height || hi <= box.X || lo >= box.X + box.Width || hi - lo <= 0)
            {
                return null;
            }

            return (new DrawPoint(Math.Max(lo, box.X), a.Y), new DrawPoint(Math.Min(hi, box.X + box.Width), a.Y));
        }

        if (a.X == b.X)
        {
            var (lo, hi) = (Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y));
            if (a.X <= box.X || a.X >= box.X + box.Width || hi <= box.Y || lo >= box.Y + box.Height || hi - lo <= 0)
            {
                return null;
            }

            return (new DrawPoint(a.X, Math.Max(lo, box.Y)), new DrawPoint(a.X, Math.Min(hi, box.Y + box.Height)));
        }

        // A diagonal segment is never drawn; treat it as entering any box its bounding box meets.
        var bounds = new DrawBox(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        return bounds.Overlaps(box) ? (a, b) : null;
    }

    private static (DrawPoint, DrawPoint) Stub(PinPlacement pin, DrawBox box)
    {
        var length = StubLength(pin, box);
        return (pin.At, new DrawPoint(pin.At.X + (pin.Exit.X * length), pin.At.Y + (pin.Exit.Y * length)));
    }

    private static double StubLength(PinPlacement pin, DrawBox box)
    {
        var length = pin.Exit switch
        {
            { X: > 0 } => box.X + box.Width - pin.At.X,
            { X: < 0 } => pin.At.X - box.X,
            { Y: > 0 } => box.Y + box.Height - pin.At.Y,
            _ => pin.At.Y - box.Y,
        };
        return Math.Max(0, length);
    }

    /// <summary>True when the part lies on the stub line, between the pin and the box edge.</summary>
    private static bool Covers((DrawPoint A, DrawPoint B) stub, (DrawPoint A, DrawPoint B) part)
    {
        bool Within(DrawPoint point) =>
            point.X >= Math.Min(stub.A.X, stub.B.X) - Epsilon && point.X <= Math.Max(stub.A.X, stub.B.X) + Epsilon
            && point.Y >= Math.Min(stub.A.Y, stub.B.Y) - Epsilon && point.Y <= Math.Max(stub.A.Y, stub.B.Y) + Epsilon;
        return Within(part.A) && Within(part.B);
    }

    private static bool OnGrid(DrawPoint point) =>
        Math.Abs((point.X / Step) - Math.Round(point.X / Step)) < Epsilon && Math.Abs((point.Y / Step) - Math.Round(point.Y / Step)) < Epsilon;

    private static int Grid(double value) => (int)Math.Round(value / Step);

    private static int Cell(DrawPoint point, (int X0, int Y0, int X1, int Y1) window, int width) =>
        ((Grid(point.Y) - window.Y0) * width) + (Grid(point.X) - window.X0);

    private static int Direction(DrawPoint exit) => exit switch
    {
        { X: > 0 } => 0,
        { Y: > 0 } => 1,
        { X: < 0 } => 2,
        _ => 3,
    };

    private static int Heuristic(int x, int y, int goalX, int goalY) => Math.Abs(x - goalX) + Math.Abs(y - goalY);

    private static long Priority(int estimate, long order) => ((long)estimate << 32) | order;

    private static int Mod3(int value) => ((value % 3) + 3) % 3;

    /// <summary>A stable track (0, 1 or 2) for a net id; string hashes change between runs, so FNV-1a.</summary>
    private static int Track(string netId)
    {
        var hash = 2166136261u;
        foreach (var character in netId)
        {
            hash = (hash ^ character) * 16777619u;
        }

        return (int)(hash % 3);
    }
}
