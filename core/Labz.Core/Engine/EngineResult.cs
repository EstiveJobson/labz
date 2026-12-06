using Labz.Core.Units;

namespace Labz.Core.Engine;

/// <summary>
/// One number produced by the engine (CORE-6): its id, its value in <see cref="Unit"/>, the formula
/// that produced it, and the ids of the results it was computed from.
/// </summary>
public sealed record EngineResult
{
    public EngineResult(string resultId, double value, Unit unit, string formulaId, IReadOnlyList<string> inputIds)
    {
        if (string.IsNullOrWhiteSpace(resultId))
        {
            throw new ArgumentException("A result id is required.", nameof(resultId));
        }

        if (string.IsNullOrWhiteSpace(formulaId))
        {
            throw new ArgumentException("A formula id is required.", nameof(formulaId));
        }

        ResultId = resultId;
        Value = value;
        Unit = unit ?? throw new ArgumentNullException(nameof(unit));
        FormulaId = formulaId;
        InputIds = inputIds?.ToArray() ?? throw new ArgumentNullException(nameof(inputIds));
    }

    public string ResultId { get; }

    /// <summary>The value expressed in <see cref="Unit"/> (for example hours for a runtime, not seconds).</summary>
    public double Value { get; }

    public Unit Unit { get; }

    public string FormulaId { get; }

    public IReadOnlyList<string> InputIds { get; }

    public Quantity Quantity => Quantity.Of(Value, Unit);

    /// <summary>The value formatted for the UI in pt-BR, for example "19,87 mA".</summary>
    public string Display => QuantityFormatter.Format(Quantity, Unit);
}
