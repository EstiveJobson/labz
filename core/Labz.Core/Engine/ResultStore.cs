namespace Labz.Core.Engine;

/// <summary>Results of one calculation run, looked up by result id.</summary>
public sealed class ResultStore
{
    private readonly Dictionary<string, EngineResult> _results = new(StringComparer.Ordinal);

    public IReadOnlyList<EngineResult> All => _results.Values.ToArray();

    public void Add(EngineResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!_results.TryAdd(result.ResultId, result))
        {
            throw new InvalidOperationException($"Duplicate result id '{result.ResultId}'.");
        }
    }

    public EngineResult Get(string resultId)
    {
        if (TryGet(resultId, out var result))
        {
            return result!;
        }

        throw new KeyNotFoundException($"No engine result '{resultId}'.");
    }

    public bool TryGet(string resultId, out EngineResult? result)
    {
        if (resultId is null)
        {
            result = null;
            return false;
        }

        return _results.TryGetValue(resultId, out result);
    }

    public bool Contains(string resultId) => resultId is not null && _results.ContainsKey(resultId);

    /// <summary>
    /// Lists every break in traceability (CORE-6): a result whose formula is not registered, or an
    /// input id that is not itself a result in this store. Empty when every number can be traced.
    /// </summary>
    public IReadOnlyList<string> FindUntraced(FormulaRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        var problems = new List<string>();
        foreach (var result in _results.Values)
        {
            if (!registry.TryGet(result.FormulaId, out _))
            {
                problems.Add($"{result.ResultId}: formula '{result.FormulaId}' is not registered");
            }

            foreach (var input in result.InputIds)
            {
                if (!_results.ContainsKey(input))
                {
                    problems.Add($"{result.ResultId}: input '{input}' is not a result");
                }
            }
        }

        return problems;
    }
}
