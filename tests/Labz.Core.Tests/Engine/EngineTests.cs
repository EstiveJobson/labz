using Labz.Core.Engine;
using Labz.Core.Units;

namespace Labz.Core.Tests.Engine;

public class EngineTests
{
    [Fact]
    public void Ohm_formulas_are_registered_and_dimension_checked()
    {
        var registry = StandardFormulas.Create();

        var current = registry.Evaluate("ohm.I=V/R", Quantity.Of(3, KnownUnits.Volt), Quantity.Of(15.1, KnownUnits.Ohm));

        Assert.Equal(Dimension.Current, current.Dimension);
        Assert.Equal(3 / 15.1, current.Value, 1e-15);
        Assert.Throws<DimensionMismatchException>(() =>
            registry.Evaluate("ohm.I=V/R", Quantity.Of(3, KnownUnits.Ampere), Quantity.Of(15.1, KnownUnits.Ohm)));
    }

    [Fact]
    public void Energy_formulas_work_in_their_display_units()
    {
        var registry = StandardFormulas.Create();

        var whPerDay = registry.EvaluateWorking(
            "energy.Wh_day", Quantity.Of(2.384106, KnownUnits.Watt), Quantity.Of(6, KnownUnits.Hour));
        var runtime = registry.EvaluateWorking(
            "energy.runtime_h",
            Quantity.Of(7, KnownUnits.AmpereHour),
            Quantity.Of(0.5, KnownUnits.Dimensionless),
            Quantity.Of(0.198675, KnownUnits.Ampere));

        Assert.Equal(2.384106 * 6, whPerDay, 1e-12);
        Assert.Equal(3.5 / 0.198675, runtime, 1e-12);
    }

    [Fact]
    public void Solver_and_input_formulas_are_registered_but_not_evaluable()
    {
        var registry = StandardFormulas.Create();

        Assert.Equal(FormulaKind.Solver, registry.Get(StandardFormulas.MnaDc).Kind);
        Assert.Equal(FormulaKind.Sum, registry.Get(StandardFormulas.PowerBalance).Kind);
        Assert.Equal(FormulaKind.Sum, registry.Get(StandardFormulas.PowerLoad).Kind);
        Assert.Equal(FormulaKind.Input, registry.Get(StandardFormulas.InputParameter).Kind);
        Assert.Throws<InvalidOperationException>(() => registry.EvaluateWorking(StandardFormulas.MnaDc));
        Assert.Throws<InvalidOperationException>(() => registry.EvaluateWorking(StandardFormulas.PowerBalance));
    }

    [Fact]
    public void A_formula_id_registers_once()
    {
        var registry = StandardFormulas.Create();
        Assert.Throws<InvalidOperationException>(() => registry.Register(Formula.Solver(StandardFormulas.MnaDc)));
    }

    // CORE-6: every result carries resultId, value, unit, formula id and input ids, and traces back.
    [Fact]
    public void Results_carry_their_trace_and_untraced_ones_are_reported()
    {
        var registry = StandardFormulas.Create();
        var store = new ResultStore();
        store.Add(new EngineResult("R1.resistance", 150, KnownUnits.Ohm, StandardFormulas.InputParameter, []));
        store.Add(new EngineResult("R1.I", 0.0198675, KnownUnits.Ampere, StandardFormulas.MnaDc, ["R1.resistance"]));
        store.Add(new EngineResult("R1.P", 0.059208, KnownUnits.Watt, "ohm.P=I2R", ["R1.I", "R1.resistance"]));

        Assert.Empty(store.FindUntraced(registry));
        var result = store.Get("R1.I");
        Assert.Equal(("R1.I", 0.0198675, "A", "mna.dc"), (result.ResultId, result.Value, result.Unit.Symbol, result.FormulaId));
        Assert.Equal(["R1.resistance"], result.InputIds);
        Assert.Equal("19,87 mA", result.Display);

        store.Add(new EngineResult("X.P", 1, KnownUnits.Watt, "made.up", ["missing"]));
        Assert.Equal(2, store.FindUntraced(registry).Count);
        Assert.Throws<InvalidOperationException>(() =>
            store.Add(new EngineResult("R1.I", 0, KnownUnits.Ampere, StandardFormulas.MnaDc, [])));
    }

    [Fact]
    public void Dense_solver_solves_a_small_system()
    {
        double[,] matrix = { { 2, 1 }, { 1, 3 } };
        var solution = DenseLinearSolver.Solve(matrix, [3, 5]);
        Assert.Equal(0.8, solution[0], 1e-12);
        Assert.Equal(1.4, solution[1], 1e-12);
    }

    [Fact]
    public void Dense_solver_handles_badly_scaled_rows()
    {
        double[,] matrix = { { 1e-16, 0 }, { 0, 1e16 } };
        var solution = DenseLinearSolver.Solve(matrix, [1e-16, 1e16]);
        Assert.Equal(1, solution[0], 1e-12);
        Assert.Equal(1, solution[1], 1e-12);
    }

    [Fact]
    public void Dense_solver_reports_a_singular_system_in_pt_BR()
    {
        double[,] matrix = { { 1, 2 }, { 2, 4 } };
        var error = Assert.Throws<SingularLinearSystemException>(() => DenseLinearSolver.Solve(matrix, [1, 2]));
        Assert.Equal("O sistema de equações do circuito não tem solução única.", error.Message);
    }

    [Fact]
    public void Dense_solver_observes_cancellation()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        double[,] matrix = { { 1, 0 }, { 0, 1 } };
        Assert.Throws<OperationCanceledException>(() => DenseLinearSolver.Solve(matrix, [1, 1], cancelled.Token));
    }
}
