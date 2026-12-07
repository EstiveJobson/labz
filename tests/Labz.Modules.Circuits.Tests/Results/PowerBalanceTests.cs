using Labz.Core.Engine;
using Labz.Modules.Circuits.Energy;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Results;
using Labz.Modules.Circuits.Solver;

namespace Labz.Modules.Circuits.Tests.Results;

/// <summary>The CIR-11 power balance band (D12) and the problem raised when it does not close.</summary>
public sealed class PowerBalanceTests
{
    [Theory]
    [InlineData(0, 0, 1e-9)]
    [InlineData(1, 1, 1e-9)]
    [InlineData(1e3, 10, 1e-9)]
    [InlineData(1e4, 0, 1e-8)]
    [InlineData(0, 5e3, 5e-9)]
    [InlineData(2e4, 3e4, 3e-8)]
    public void Balance_limit_is_the_largest_of_the_three_bands(double absolutePower, double absoluteVoltage, double expected)
    {
        Assert.Equal(expected, CircuitResults.BalanceLimit(absolutePower, absoluteVoltage), 1e-21);
    }

    [Fact]
    public void Balance_limit_never_drops_below_one_nanowatt()
    {
        Assert.Equal(1e-9, CircuitResults.BalanceLimit(1e-6, 1e-6));
    }

    [Fact]
    public void A_forced_imbalance_reports_power_balance_in_pt_BR()
    {
        // V1 delivers 10 W while R1 absorbs only 5 W, so the sum of powers is -5 W.
        var model = Divider();
        var solution = new DcSolution(
            new Dictionary<string, double>(StringComparer.Ordinal) { ["N1"] = 10, ["0"] = 0 },
            new Dictionary<string, ComponentState>(StringComparer.Ordinal)
            {
                ["V1"] = new(10, -1),
                ["R1"] = new(10, 0.5),
            },
            [],
            []);

        var problems = CircuitResults.Add(new ResultStore(), CircuitFormulas.Create(), model, solution);

        var problem = Assert.Single(problems);
        Assert.Equal(ProblemCodes.PowerBalance, problem.Code);
        Assert.True(problem.Blocking);
        Assert.Empty(problem.ComponentIds);
        Assert.Equal("O balanço de potência não fechou (sobra de -5 W). O resultado não é confiável.", problem.Message);
    }

    [Fact]
    public void An_imbalance_inside_the_band_is_not_reported()
    {
        // 0.5 nW off is inside the 1 nW floor.
        var model = Divider();
        var solution = new DcSolution(
            new Dictionary<string, double>(StringComparer.Ordinal) { ["N1"] = 10, ["0"] = 0 },
            new Dictionary<string, ComponentState>(StringComparer.Ordinal)
            {
                ["V1"] = new(10, -1),
                ["R1"] = new(10, 1 - 5e-11),
            },
            [],
            []);

        var store = new ResultStore();
        Assert.Empty(CircuitResults.Add(store, CircuitFormulas.Create(), model, solution));
        Assert.True(store.Contains(CircuitResults.BalancePower));
    }

    private static CircuitModel Divider() => new CircuitBuilder()
        .Source("V1", "10 V")
        .Resistor("R1", "10 Ω")
        .Ground()
        .Net("N1", "V1.+", "R1.1")
        .Net("0", "V1.-", "R1.2", "GND.g")
        .Build();
}
