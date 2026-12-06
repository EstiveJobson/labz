using Labz.Core.Units;
using Labz.Modules.Circuits.Energy;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Tests.Energy;

/// <summary>CIR-7 to CIR-10 on REF-1 (old SPEC §9.2–9.4), compared as in <see cref="Ref1Assert"/>.</summary>
public sealed class EnergyTests
{
    private static CircuitModel Scenario(bool s1, bool s2) => Samples.Ref1().WithSwitch("S1", s1).WithSwitch("S2", s2);

    [Fact]
    public void Scenario_A_rating_is_ok_at_23_7_percent()
    {
        var result = Engine.Solve(Scenario(s1: false, s2: true));

        var ratio = result.Value("R1.rating");
        Assert.Equal(23.7, Math.Round(ratio * 100, 1, MidpointRounding.AwayFromZero));
        Assert.Equal(RatingStatus.Ok, PowerRating.Classify(ratio));
        Assert.Equal("OK", PowerRating.Label(PowerRating.Classify(ratio)));
        Assert.Empty(result.Notes(ProblemCodes.RatingWarning));
        Assert.Empty(result.Notes(ProblemCodes.RatingExceeded));
    }

    [Fact]
    public void Fifteen_ohm_resistors_exceed_their_rating()
    {
        // CIR-7 with D3: only the status "excede a potência" is asserted.
        var model = Scenario(s1: false, s2: true);
        for (var branch = 1; branch <= 10; branch++)
        {
            model = model.WithValue($"R{branch}", "resistance", Quantity.Of(15, KnownUnits.Ohm));
        }

        var result = Engine.Solve(model);

        Assert.Equal("excede a potência", PowerRating.Label(PowerRating.Classify(result.Value("R1.rating"))));
        Assert.Contains("R1", result.Notes(ProblemCodes.RatingExceeded));
    }

    [Fact]
    public void Scenario_A_energy_per_day_runtime_and_autonomy()
    {
        var result = Engine.Solve(Scenario(s1: false, s2: true));
        const double I = 3 / 15.1;
        const double WhPerDay = 12.0 * I * 6;

        // CIR-8
        Ref1Assert.Matches(result.Value("BAT1.discharge.P"), 12.0 * I, 2.384106, 6);
        Ref1Assert.Matches(result.Value("BAT1.energy.Wh_day"), WhPerDay, 14.3046, 4);
        Assert.Equal(KnownUnits.WattHourPerDay, result.Results.Get("BAT1.energy.Wh_day").Unit);
        // Usable capacity: 3.5 Ah, or 42.0 Wh at 12 V.
        Ref1Assert.Matches(result.Value("BAT1.energy.usable_Ah"), 7.0 * 0.5, 3.5, 1);
        Ref1Assert.Matches(result.Value("BAT1.energy.usable_Wh"), 7.0 * 0.5 * 12, 42.0, 1);
        // CIR-9
        Ref1Assert.Matches(result.Value("BAT1.energy.runtime_h"), 3.5 / I, 17.617, 3);
        Ref1Assert.Matches(result.Value("BAT1.energy.autonomy_d"), 42.0 / WhPerDay, 2.936, 3);
        Assert.Equal("2,936 dias", result.Results.Get("BAT1.energy.autonomy_d").Display);
        Assert.False(result.Results.Contains("BAT1.energy.recharge_h"));
    }

    [Fact]
    public void Scenario_B_charge_current_recharge_time_and_charge_per_day()
    {
        var result = Engine.Solve(Scenario(s1: true, s2: false));
        const double Ich = 6 / 5.1;

        // CIR-10
        Ref1Assert.Matches(result.Value("BAT1.I"), Ich, 1.176471, 6);
        Ref1Assert.Matches(result.Value("BAT1.energy.recharge_h"), 3.5 / Ich, 2.975, 3);
        Ref1Assert.Matches(result.Value("BAT1.energy.charge_Wh_day"), 12.0 * Ich * 5, 70.588, 3);
        Assert.Equal(1.0, result.Value(CircuitEnergy.ChargeEfficiencyId));
        Assert.Equal(5, result.Value(CircuitEnergy.UsageId("PV1")));
        Assert.False(result.Results.Contains("BAT1.energy.runtime_h"));
    }

    [Fact]
    public void Scenario_C_charge_current_and_rating()
    {
        var result = Engine.Solve(Scenario(s1: true, s2: true));
        const double V = 1863.0 / 154;

        // CIR-10
        Ref1Assert.Matches(result.Value("BAT1.I"), (V - 12) / 0.1, 0.974026, 6);
        Assert.True(result.Results.Contains("BAT1.energy.recharge_h"));
        // CIR-7: 0.063959 W on a 0.25 W resistor is OK.
        Assert.Equal(RatingStatus.Ok, PowerRating.Classify(result.Value("R1.rating")));
    }

    [Theory]
    [InlineData(0.4999, RatingStatus.Ok)]
    [InlineData(0.5, RatingStatus.Warning)]
    [InlineData(1.0, RatingStatus.Warning)]
    [InlineData(1.0001, RatingStatus.Exceeded)]
    public void Rating_thresholds_are_50_and_100_percent(double ratio, RatingStatus expected)
    {
        Assert.Equal(expected, PowerRating.Classify(ratio));
    }

    [Theory]
    [InlineData("1 W", RatingStatus.Exceeded, "R1 excede a potência: dissipa 1,44 W e a potência nominal é 1 W.")]
    [InlineData("2 W", RatingStatus.Warning, "R1 está acima de 50% da potência nominal (1,44 W de 2 W): atenção.")]
    [InlineData("5 W", RatingStatus.Ok, null)]
    public void Rating_notes_are_pt_BR_and_non_blocking(string rating, RatingStatus expected, string? message)
    {
        var result = Engine.Solve(new CircuitBuilder()
            .Source("V1", "12 V")
            .Add("R1", "resistor", ("resistance", "100 Ω"), ("powerRating", rating))
            .Ground()
            .Net("N1", "V1.+", "R1.1").Net("0", "V1.-", "R1.2", "GND.g")
            .Build());

        Assert.Equal(expected, PowerRating.Classify(result.Value("R1.rating")));
        var notes = result.Problems.Where(problem => problem.Code.StartsWith("rating_", StringComparison.Ordinal)).ToList();
        if (message is null)
        {
            Assert.Empty(notes);
            return;
        }

        var note = Assert.Single(notes);
        Assert.False(note.Blocking);
        Assert.Equal(message, note.Message);
    }

    [Fact]
    public void Every_result_traces_to_registered_formulas_and_inputs()
    {
        // CORE-6 across all three scenarios, energy results included.
        foreach (var (s1, s2) in new[] { (false, true), (true, false), (true, true) })
        {
            var result = Engine.Module.Calculate(Scenario(s1, s2), TestContext.Current.CancellationToken);
            Assert.NotEmpty(result.Results.All);
            Assert.Empty(result.Results.FindUntraced(Engine.Module.Formulas));
            Assert.All(result.Results.All, item => Assert.True(Engine.Module.Formulas.TryGet(item.FormulaId, out _)));
        }
    }
}
