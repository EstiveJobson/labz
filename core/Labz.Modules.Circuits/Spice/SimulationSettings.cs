using Labz.Core.Modules;
using Labz.Core.Units;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Spice;

/// <summary>
/// The checked settings of one simulation, in SI. <see cref="Parse"/> reads what the user typed
/// ("9 V", "1 ms", "100") with the unit parser and reports pt-BR problems.
/// </summary>
public sealed record SimulationSettings(
    SimulationAnalysis Analysis,
    string? SourceId = null,
    string? OutputNet = null,
    double Start = 0,
    double Stop = 0,
    double Step = 0,
    int PointsPerDecade = 0)
{
    public const string Source = "source";
    public const string Output = "output";
    public const string StartKey = "start";
    public const string StopKey = "stop";
    public const string StepKey = "step";
    public const string FrequencyStart = "fStart";
    public const string FrequencyStop = "fStop";
    public const string PointsPerDecadeKey = "pointsPerDecade";

    /// <summary>Most points a sweep or transient may ask for, so one request cannot exhaust memory.</summary>
    public const int MaxPoints = 200_000;

    public const int MaxPointsPerDecade = 1000;

    public static IReadOnlyList<string> AllKeys { get; } =
        [Source, Output, StartKey, StopKey, StepKey, FrequencyStart, FrequencyStop, PointsPerDecadeKey];

    /// <summary>Parses and checks a request against a circuit. Returns null settings with the problems when something is wrong.</summary>
    public static (SimulationSettings? Settings, IReadOnlyList<string> Problems) Parse(SimulationRequest request, CircuitModel model)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(model);
        var problems = new List<string>();
        foreach (var key in request.Settings.Keys)
        {
            if (!AllKeys.Contains(key))
            {
                problems.Add(Strings.SimUnknownSetting(key));
            }
        }

        SimulationSettings? settings = request.Analysis switch
        {
            SimulationAnalysis.Op => new SimulationSettings(SimulationAnalysis.Op),
            SimulationAnalysis.Dc => ParseDc(request, model, problems),
            SimulationAnalysis.Ac => ParseAc(request, model, problems),
            SimulationAnalysis.Tran => ParseTran(request, problems),
            _ => null,
        };
        return problems.Count > 0 ? (null, problems) : (settings, problems);
    }

    private static SimulationSettings? ParseDc(SimulationRequest request, CircuitModel model, List<string> problems)
    {
        var source = ReadSource(request, model, problems);
        var start = ReadQuantity(request, StartKey, Dimension.Voltage, problems);
        var stop = ReadQuantity(request, StopKey, Dimension.Voltage, problems);
        var step = ReadQuantity(request, StepKey, Dimension.Voltage, problems);
        if (start is null || stop is null || step is null || source is null)
        {
            return null;
        }

        if (step <= 0)
        {
            problems.Add(Strings.SimPositive(Strings.SimField(StepKey)));
            return null;
        }

        if (stop <= start)
        {
            problems.Add(Strings.SimOrder(Strings.SimField(StopKey), Strings.SimField(StartKey)));
            return null;
        }

        return CheckPoints((stop.Value - start.Value) / step.Value, problems)
            ? new SimulationSettings(SimulationAnalysis.Dc, SourceId: source, Start: start.Value, Stop: stop.Value, Step: step.Value)
            : null;
    }

    private static SimulationSettings? ParseAc(SimulationRequest request, CircuitModel model, List<string> problems)
    {
        var source = ReadSource(request, model, problems);
        var output = request.Setting(Output);
        if (output is null)
        {
            problems.Add(Strings.SimMissing(Strings.SimField(Output)));
        }
        else if (!model.Nets.Any(net => net.Id == output))
        {
            problems.Add(Strings.SimNoNet(output));
            output = null;
        }

        var start = ReadQuantity(request, FrequencyStart, Dimension.Frequency, problems);
        var stop = ReadQuantity(request, FrequencyStop, Dimension.Frequency, problems);
        var points = ReadQuantity(request, PointsPerDecadeKey, Dimension.None, problems);
        if (source is null || output is null || start is null || stop is null || points is null)
        {
            return null;
        }

        if (start <= 0)
        {
            problems.Add(Strings.SimPositive(Strings.SimField(FrequencyStart)));
            return null;
        }

        if (stop <= start)
        {
            problems.Add(Strings.SimOrder(Strings.SimField(FrequencyStop), Strings.SimField(FrequencyStart)));
            return null;
        }

        if (points != Math.Floor(points.Value) || points < 1 || points > MaxPointsPerDecade)
        {
            problems.Add(Strings.SimPointsPerDecade(MaxPointsPerDecade));
            return null;
        }

        return CheckPoints(points.Value * Math.Log10(stop.Value / start.Value), problems)
            ? new SimulationSettings(SimulationAnalysis.Ac, source, output, start.Value, stop.Value, 0, (int)points.Value)
            : null;
    }

    private static SimulationSettings? ParseTran(SimulationRequest request, List<string> problems)
    {
        var step = ReadQuantity(request, StepKey, Dimension.Time, problems);
        var stop = ReadQuantity(request, StopKey, Dimension.Time, problems);
        if (step is null || stop is null)
        {
            return null;
        }

        if (step <= 0)
        {
            problems.Add(Strings.SimPositive(Strings.SimField(StepKey)));
            return null;
        }

        if (stop <= step)
        {
            problems.Add(Strings.SimOrder(Strings.SimField(StopKey), Strings.SimField(StepKey)));
            return null;
        }

        return CheckPoints(stop.Value / step.Value, problems)
            ? new SimulationSettings(SimulationAnalysis.Tran, Stop: stop.Value, Step: step.Value)
            : null;
    }

    private static bool CheckPoints(double points, List<string> problems)
    {
        if (points <= MaxPoints)
        {
            return true;
        }

        problems.Add(Strings.SimTooManyPoints(
            QuantityFormatter.FormatNumber(Math.Ceiling(points), 6),
            QuantityFormatter.FormatNumber(MaxPoints, 6)));
        return false;
    }

    private static string? ReadSource(SimulationRequest request, CircuitModel model, List<string> problems)
    {
        var id = request.Setting(Source);
        if (id is null)
        {
            problems.Add(Strings.SimMissing(Strings.SimField(Source)));
            return null;
        }

        var component = model.Components.FirstOrDefault(item => item.Id == id);
        if (component is null || !IsVoltageSource(component))
        {
            problems.Add(Strings.SimNotASource(id));
            return null;
        }

        return id;
    }

    /// <summary>Components that become a SPICE voltage source: they can be swept and carry the AC input.</summary>
    public static bool IsVoltageSource(Component component) => component.Type is
        ComponentLibrary.DcVoltageSource or ComponentLibrary.Battery or ComponentLibrary.SolarPanel;

    private static double? ReadQuantity(SimulationRequest request, string key, Dimension dimension, List<string> problems)
    {
        var text = request.Setting(key);
        if (text is null)
        {
            problems.Add(Strings.SimMissing(Strings.SimField(key)));
            return null;
        }

        try
        {
            var value = QuantityParser.Parse(text, dimension).Value;
            if (!double.IsFinite(value))
            {
                problems.Add(Strings.SimBadValue(Strings.SimField(key), text));
                return null;
            }

            return value;
        }
        catch (QuantityFormatException exception)
        {
            problems.Add(Strings.SimBadValueBecause(Strings.SimField(key), exception.Message));
            return null;
        }
    }
}
