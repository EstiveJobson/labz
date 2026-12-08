using System.Globalization;
using Labz.Core.Engine;
using Labz.Core.Modules;
using Labz.Core.Units;
using Labz.Modules.Circuits.Spice;

namespace Labz.Bridge;

/// <summary>
/// Turns a <see cref="SimulationOutcome"/> into the <c>simulationResult</c> the web draws (BRG-5).
/// The core decides everything the plot shows as text: axis ranges, tick positions and their pt-BR
/// labels, and every single value. The web only maps numbers to pixels (BRG-2).
/// </summary>
public static class SimulationProjector
{
    /// <summary>Most plot rows sent; longer runs are thinned evenly, keeping the first and last point.</summary>
    public const int MaxRows = 2001;

    /// <summary>
    /// Most numbers sent for a plot (rows times columns). A sweep of a large circuit has a curve per
    /// node and component, so it gets fewer rows: about 4 MB of JSON at most, instead of tens of MB
    /// that the web would have to parse and draw.
    /// </summary>
    public const int MaxCells = 200_000;

    /// <summary>Fewest rows a plot gets, however many curves it has.</summary>
    public const int MinRows = 101;

    /// <summary>Longest raw log line sent, as the schema allows.</summary>
    public const int MaxLogLine = 2000;

    public const string SourceEngine = "engine";
    public const string SourceNgspice = "ngspice";
    public const string XAxis = "x";

    // About six steps per axis: enough ticks to read, few enough that labels do not collide.
    private const int TargetSteps = 6;
    private const int MaxTicks = 40;

    public static string AnalysisName(SimulationAnalysis analysis) => analysis switch
    {
        SimulationAnalysis.Op => "op",
        SimulationAnalysis.Dc => "dc",
        SimulationAnalysis.Ac => "ac",
        SimulationAnalysis.Tran => "tran",
        _ => throw new ArgumentOutOfRangeException(nameof(analysis)),
    };

    public static SimulationAnalysis ParseAnalysis(string name) => name switch
    {
        "op" => SimulationAnalysis.Op,
        "dc" => SimulationAnalysis.Dc,
        "ac" => SimulationAnalysis.Ac,
        "tran" => SimulationAnalysis.Tran,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    public static string StatusName(SimulationStatus status) => status switch
    {
        SimulationStatus.Done => "done",
        SimulationStatus.Blocked => "blocked",
        SimulationStatus.Failed => "failed",
        SimulationStatus.Cancelled => "cancelled",
        SimulationStatus.Unavailable => "unavailable",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    /// <param name="engine">
    /// The C# engine's results for the same snapshot, shown next to ngspice's for an operating point.
    /// Null when the engine did not run or did not succeed.
    /// </param>
    public static SimulationResultPayload Project(long simulationId, long revision, SimulationOutcome outcome, ResultStore? engine = null)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var problems = outcome.Problems.Select(problem => new NoteView(problem.Code, problem.Message, problem.ComponentIds)).ToList();
        var log = outcome.Log.Select(line => line.Length > MaxLogLine ? line[..MaxLogLine] : line).ToList();
        var axes = new List<SimulationAxisView>();
        var series = new List<SimulationSeriesView>();
        var rows = new List<double?[]>();
        if (outcome.Status == SimulationStatus.Done && outcome.Sweep is { Values.Count: > 0 } sweep)
        {
            axes.Add(sweep.Logarithmic && sweep.Values.All(value => value > 0 && double.IsFinite(value))
                ? LogAxis(XAxis, AxisLabel(sweep.Label, sweep.Unit), sweep.Unit, sweep.Values)
                : LinearAxis(XAxis, AxisLabel(sweep.Label, sweep.Unit), sweep.Unit, sweep.Values, pad: false));
            foreach (var group in outcome.Series.GroupBy(item => item.Unit.Symbol, StringComparer.Ordinal))
            {
                var unit = group.First().Unit;
                axes.Add(LinearAxis(group.Key, AxisLabel(QuantityName(unit), unit), unit, group.SelectMany(item => item.Values), pad: true, MinSpan(unit)));
                series.AddRange(group.Select(item => new SimulationSeriesView(item.Id, item.ResultId, item.Label, group.Key, item.Default ? true : null)));
            }

            // Columns follow the series order above, grouped by axis.
            var columns = outcome.Series.GroupBy(item => item.Unit.Symbol, StringComparer.Ordinal).SelectMany(group => group).ToList();
            foreach (var index in RowIndexes(sweep.Values.Count, RowLimit(columns.Count + 1)))
            {
                var row = new double?[columns.Count + 1];
                row[0] = Finite(sweep.Values[index]);
                for (var column = 0; column < columns.Count; column++)
                {
                    var values = columns[column].Values;
                    row[column + 1] = index < values.Count ? Finite(values[index]) : null;
                }

                rows.Add(row);
            }
        }

        var shown = new List<SimulationValueView>();
        foreach (var result in outcome.Values.All)
        {
            var label = CircuitSimulator.ValueLabel(result.ResultId);
            shown.Add(new SimulationValueView(result.ResultId, label, SourceNgspice, result.Display));
            if (outcome.Analysis == SimulationAnalysis.Op && engine is not null && engine.TryGet(result.ResultId, out var computed) && computed is not null)
            {
                shown.Add(new SimulationValueView(result.ResultId, label, SourceEngine, computed.Display));
            }
        }

        return new SimulationResultPayload(
            simulationId,
            revision,
            AnalysisName(outcome.Analysis),
            null,
            StatusName(outcome.Status),
            SourceNgspice,
            outcome.Message,
            problems,
            axes,
            series,
            rows,
            shown,
            log);
    }

    /// <summary>How many rows a plot of <paramref name="columns"/> numbers per row may have.</summary>
    public static int RowLimit(int columns) => Math.Clamp(MaxCells / Math.Max(columns, 1), MinRows, MaxRows);

    /// <summary>Evenly spread indexes into a run of <paramref name="count"/> points, at most <paramref name="limit"/>.</summary>
    public static IReadOnlyList<int> RowIndexes(int count, int limit = MaxRows)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 2);
        if (count <= limit)
        {
            return [.. Enumerable.Range(0, count)];
        }

        var indexes = new int[limit];
        for (var i = 0; i < limit; i++)
        {
            indexes[i] = (int)Math.Round((double)i * (count - 1) / (limit - 1));
        }

        return indexes;
    }

    /// <summary>
    /// A linear axis over the finite values, with ticks on a 1-2-5 step. A value axis is widened to
    /// whole steps so the curves do not touch its edges; the swept axis keeps the exact range.
    /// </summary>
    public static SimulationAxisView LinearAxis(string id, string label, Unit unit, IEnumerable<double> values, bool pad, double minSpan = 0)
    {
        ArgumentNullException.ThrowIfNull(unit);
        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        foreach (var value in values)
        {
            if (double.IsFinite(value))
            {
                low = Math.Min(low, value);
                high = Math.Max(high, value);
            }
        }

        if (low > high)
        {
            (low, high) = (0, 1);
        }

        if (high - low < minSpan)
        {
            // A flat gain or phase spans at least minSpan around its middle, never a zoom into numerical noise.
            var middle = (low + high) / 2;
            (low, high) = (middle - (minSpan / 2), middle + (minSpan / 2));
        }
        else if (high - low <= Math.Max(Math.Abs(high), Math.Abs(low)) * 1e-12)
        {
            var half = low == 0 ? 1 : Math.Abs(low) * 0.1;
            (low, high) = (low - half, high + half);
        }

        var step = NiceStep((high - low) / TargetSteps);
        if (pad)
        {
            low = Clean(Math.Floor((low / step) + 1e-9) * step);
            high = Clean(Math.Ceiling((high / step) - 1e-9) * step);
        }

        var digits = Digits(low, high, step);
        var ticks = new List<SimulationTickView>();
        for (var k = Math.Ceiling((low / step) - 1e-9); k <= Math.Floor((high / step) + 1e-9) && ticks.Count < MaxTicks; k++)
        {
            var value = Clean(k * step);
            ticks.Add(new SimulationTickView(value, Display(value, unit, digits)));
        }

        return new SimulationAxisView(id, label, unit.Display, "linear", low, high, ticks);
    }

    /// <summary>A logarithmic axis over positive values, with a tick on each decade (and 2 and 5 when there are few decades).</summary>
    public static SimulationAxisView LogAxis(string id, string label, Unit unit, IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(values);
        var low = values.Min();
        var high = values.Max();
        if (high <= low)
        {
            (low, high) = (low / 10, high * 10);
        }

        var first = (int)Math.Floor(Math.Log10(low) + 1e-9);
        var last = (int)Math.Ceiling(Math.Log10(high) - 1e-9);
        var mantissas = last - first <= 2 ? new[] { 1.0, 2.0, 5.0 } : [1.0];
        var every = Math.Max(1, (int)Math.Ceiling((last - first + 1) / (double)MaxTicks));
        var ticks = new List<SimulationTickView>();
        for (var decade = first; decade <= last; decade += every)
        {
            foreach (var mantissa in mantissas)
            {
                var value = Clean(mantissa * Math.Pow(10, decade));
                if (value >= low * (1 - 1e-9) && value <= high * (1 + 1e-9) && ticks.Count < MaxTicks)
                {
                    ticks.Add(new SimulationTickView(value, Display(value, unit, QuantityFormatter.DefaultSignificantDigits)));
                }
            }
        }

        return new SimulationAxisView(id, label, unit.Display, "log", low, high, ticks);
    }

    /// <summary>The smallest range a gain or phase axis shows (UX-AC): 6 dB and 10°. Other units have none.</summary>
    public static double MinSpan(Unit unit) => unit?.Symbol switch
    {
        "dB" => 6,
        "°" => 10,
        _ => 0,
    };

    private static string AxisLabel(string name, Unit unit) => Strings.SimAxisWithUnit(name, unit.Display);

    private static string QuantityName(Unit unit) => unit.Symbol switch
    {
        "V" => Strings.SimAxisVoltage,
        "A" => Strings.SimAxisCurrent,
        "dB" => Strings.SimAxisGain,
        "°" => Strings.SimAxisPhase,
        _ => Strings.SimAxisValue,
    };

    private static string Display(double value, Unit unit, int digits) =>
        QuantityFormatter.Format(Quantity.Of(value, unit), unit, digits);

    /// <summary>Enough significant digits that two ticks one step apart never read the same.</summary>
    private static int Digits(double low, double high, double step)
    {
        var largest = Math.Max(Math.Abs(low), Math.Abs(high));
        if (largest == 0)
        {
            return QuantityFormatter.DefaultSignificantDigits;
        }

        var needed = (int)Math.Floor(Math.Log10(largest)) - (int)Math.Floor(Math.Log10(step)) + 1;
        return Math.Clamp(needed, QuantityFormatter.DefaultSignificantDigits, 15);
    }

    private static double NiceStep(double raw)
    {
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var fraction = raw / magnitude;
        var nice = fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10;
        return nice * magnitude;
    }

    // Drops binary noise such as 0.30000000000000004 so a tick sits on its round value.
    private static double Clean(double value) =>
        double.Parse(value.ToString("G12", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static double? Finite(double value) => double.IsFinite(value) ? value : null;
}
