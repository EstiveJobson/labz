using Labz.Core.Engine;
using Labz.Core.Modules;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Results;

namespace Labz.Modules.Circuits.Tests;

/// <summary>Runs the module and checks what every solved fixture must satisfy.</summary>
internal static class Engine
{
    public static readonly CircuitsModule Module = new();

    /// <summary>Calculates, then asserts success, CIR-11 (|ΣP| ≤ 1e-9 W) and CORE-6 (every result traces).</summary>
    public static ModuleCalculation Solve(CircuitModel model)
    {
        var calculation = Module.Calculate(model, TestContext.Current.CancellationToken);
        Assert.True(calculation.Succeeded, string.Join("\n", calculation.Problems.Select(problem => problem.Message)));
        Assert.True(
            Math.Abs(calculation.Results.Get(CircuitResults.BalancePower).Value) <= 1e-9,
            $"Power balance {calculation.Results.Get(CircuitResults.BalancePower).Value} W");
        Assert.Empty(calculation.Results.FindUntraced(Module.Formulas));
        return calculation;
    }

    public static double Value(this ModuleCalculation calculation, string resultId) => calculation.Results.Get(resultId).Value;

    public static IReadOnlyList<string> Notes(this ModuleCalculation calculation, string code) =>
        calculation.Problems.Where(problem => problem.Code == code).SelectMany(problem => problem.ComponentIds).ToList();
}

/// <summary>
/// REF-1 checks (ENG-2, old SPEC §9.6): the engine is within 1e-6 relative error of the §9 hand
/// calculation, and that hand calculation, rounded to the decimals printed in §9, equals the
/// printed value. The printed values alone are rounded too coarsely to be compared at 1e-6.
/// </summary>
internal static class Ref1Assert
{
    public const double RelativeTolerance = 1e-6;

    public static void Matches(double actual, double handCalculation, double printed, int decimals)
    {
        Assert.Equal(printed, Math.Round(handCalculation, decimals, MidpointRounding.AwayFromZero));
        var error = Math.Abs(actual - handCalculation) / Math.Abs(handCalculation);
        Assert.True(error <= RelativeTolerance, $"{actual} vs {handCalculation}: relative error {error:E2}");
    }
}
