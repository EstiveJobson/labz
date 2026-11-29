using Labz.Core.Engine;
using Labz.Modules.Circuits;

namespace Labz.Bridge;

public static class SolveProjection
{
    public static SolveResultPayload Project(SchematicState state, DcSolution solution, int significantDigits)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(solution);
        var scales = Scales(solution);
        var componentIds = state.Components.Select(component => component.Id).ToHashSet(StringComparer.Ordinal);
        var nodes = new List<QuantityView>();
        foreach (var result in solution.Results.All)
        {
            if (IsNodeVoltage(result.ResultId, componentIds))
            {
                nodes.Add(ToView(result, significantDigits, scales));
            }
        }

        var components = new List<QuantityView>();
        foreach (var component in state.Components)
        {
            AddIfPresent(components, solution, component.Id + ".V", significantDigits, scales);
            AddIfPresent(components, solution, component.Id + ".I", significantDigits, scales);
        }

        return new SolveResultPayload
        {
            Nodes = nodes,
            Components = components,
        };
    }

    public static Dictionary<string, double> Scales(DcSolution solution)
    {
        var scales = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var result in solution.Results.All)
        {
            var magnitude = Math.Abs(result.Value);
            if (!scales.TryGetValue(result.Unit, out var current) || magnitude > current)
            {
                scales[result.Unit] = magnitude;
            }
        }

        return scales;
    }

    public static bool IsNodeVoltage(string resultId, IReadOnlySet<string> componentIds)
    {
        if (string.IsNullOrEmpty(resultId) || !resultId.EndsWith(".V", StringComparison.Ordinal) || resultId.Length < 3)
        {
            return false;
        }

        var prefix = resultId[..^2];
        return prefix.Length > 0 && !prefix.Contains('.') && !componentIds.Contains(prefix);
    }

    private static void AddIfPresent(
        List<QuantityView> target,
        DcSolution solution,
        string resultId,
        int significantDigits,
        IReadOnlyDictionary<string, double> scales)
    {
        if (solution.Results.TryGet(resultId, out var result) && result is not null)
        {
            target.Add(ToView(result, significantDigits, scales));
        }
    }

    private static QuantityView ToView(EngineResult result, int significantDigits, IReadOnlyDictionary<string, double> scales)
    {
        var dot = result.ResultId.LastIndexOf('.');
        var scale = scales.TryGetValue(result.Unit, out var found) ? found : 0;
        return new QuantityView
        {
            Id = dot > 0 ? result.ResultId[..dot] : result.ResultId,
            Value = result.Value,
            Unit = result.Unit,
            ResultId = result.ResultId,
            Display = ResultText.Format(result, significantDigits, scale),
        };
    }
}
