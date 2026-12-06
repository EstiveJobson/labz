using Labz.Core.Units;

namespace Labz.Core.Engine;

/// <summary>One input or the output of a registered formula, with the unit the pure function speaks.</summary>
public sealed record FormulaPort(string Name, Dimension Dimension, Unit Unit);

/// <summary>How a formula produces its number.</summary>
public enum FormulaKind
{
    /// <summary>A closed-form pure function of its inputs.</summary>
    Expression,

    /// <summary>A solver (for example the MNA DC solver). The number comes from a system of equations.</summary>
    Solver,

    /// <summary>A value the user entered (a component parameter or a usage setting), recorded so results can trace to it.</summary>
    Input,

    /// <summary>The sum of its input results, all in one unit (for example the power balance).</summary>
    Sum,
}

/// <summary>
/// A named formula. Expression formulas are pure functions: arguments and the returned
/// <see cref="Quantity"/> are SI, and <see cref="EvaluateWorking"/> returns the number in
/// <see cref="Output"/>'s unit. Solver and input formulas only identify where a number came from.
/// </summary>
public sealed class Formula
{
    private readonly Func<IReadOnlyList<double>, double>? _evaluate;

    public Formula(
        string id,
        IReadOnlyList<FormulaPort> inputs,
        FormulaPort output,
        Func<IReadOnlyList<double>, double> evaluate)
        : this(id, FormulaKind.Expression, inputs, output, evaluate ?? throw new ArgumentNullException(nameof(evaluate)))
    {
    }

    private Formula(
        string id,
        FormulaKind kind,
        IReadOnlyList<FormulaPort> inputs,
        FormulaPort? output,
        Func<IReadOnlyList<double>, double>? evaluate)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("A formula id is required.", nameof(id));
        }

        Id = id;
        Kind = kind;
        Inputs = inputs?.ToArray() ?? throw new ArgumentNullException(nameof(inputs));
        Output = output;
        _evaluate = evaluate;
    }

    /// <summary>A formula whose numbers come from a solver, not from a closed-form expression.</summary>
    public static Formula Solver(string id) => new(id, FormulaKind.Solver, [], null, null);

    /// <summary>A formula that records a value entered by the user.</summary>
    public static Formula Input(string id) => new(id, FormulaKind.Input, [], null, null);

    /// <summary>A formula whose result is the sum of its input results.</summary>
    public static Formula Sum(string id) => new(id, FormulaKind.Sum, [], null, null);

    public string Id { get; }

    public FormulaKind Kind { get; }

    public IReadOnlyList<FormulaPort> Inputs { get; }

    /// <summary>The output port of an expression formula; null for solver, input and sum formulas.</summary>
    public FormulaPort? Output { get; }

    public Quantity Evaluate(params Quantity[] arguments) => Evaluate((IReadOnlyList<Quantity>)arguments);

    public Quantity Evaluate(IReadOnlyList<Quantity> arguments)
    {
        var value = EvaluateWorking(arguments);
        return new Quantity(Output!.Unit.ToSi(value), Output.Dimension);
    }

    public double EvaluateWorking(params Quantity[] arguments) => EvaluateWorking((IReadOnlyList<Quantity>)arguments);

    public double EvaluateWorking(IReadOnlyList<Quantity> arguments)
    {
        if (_evaluate is null)
        {
            throw new InvalidOperationException($"Formula '{Id}' is a {Kind} formula and cannot be evaluated.");
        }

        return _evaluate(ToWorkingUnits(arguments));
    }

    private double[] ToWorkingUnits(IReadOnlyList<Quantity> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Count != Inputs.Count)
        {
            throw new ArgumentException($"Formula '{Id}' expects {Inputs.Count} arguments.", nameof(arguments));
        }

        var working = new double[arguments.Count];
        for (var i = 0; i < arguments.Count; i++)
        {
            if (arguments[i].Dimension != Inputs[i].Dimension)
            {
                throw new DimensionMismatchException(arguments[i].Dimension, Inputs[i].Dimension);
            }

            working[i] = Inputs[i].Unit.FromSi(arguments[i].Value);
        }

        return working;
    }
}
