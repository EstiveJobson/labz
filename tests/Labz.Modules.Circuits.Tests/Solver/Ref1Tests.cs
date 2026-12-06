using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Tests.Solver;

/// <summary>CIR-5: REF-1 scenarios A, B and C from old SPEC §9.2–9.4, from the sample file.</summary>
public sealed class Ref1Tests
{
    private static readonly string[] Branches = Enumerable.Range(1, 10).Select(index => index.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    private static CircuitModel Scenario(bool s1, bool s2) => Samples.Ref1().WithSwitch("S1", s1).WithSwitch("S2", s2);

    [Fact]
    public void Scenario_A_night_battery_to_leds()
    {
        var result = Engine.Solve(Scenario(s1: false, s2: true));
        const double I = 3 / 15.1;

        Ref1Assert.Matches(-result.Value("BAT1.I"), I, 0.198675, 6);
        Ref1Assert.Matches(result.Value("BAT1.V"), 12.0 - (0.1 * I), 11.980132, 6);
        Ref1Assert.Matches(result.Value("node.N_BAT.V"), 12.0 - (0.1 * I), 11.980132, 6);
        Ref1Assert.Matches(result.Value("load.P"), (12.0 - (0.1 * I)) * I, 2.380159, 6);
        Ref1Assert.Matches(result.Value("BAT1.Rint.P"), I * I * 0.1, 0.003947, 6);
        Ref1Assert.Matches(-result.Value("BAT1.emf.P"), 12.0 * I, 2.384106, 6);
        foreach (var branch in Branches)
        {
            Ref1Assert.Matches(result.Value($"R{branch}.I"), I / 10, 0.0198675, 7);
            Ref1Assert.Matches(result.Value($"R{branch}.P"), (I / 10) * (I / 10) * 150, 0.059208, 6);
            var ledPower = result.Value($"L{branch}A.P") + result.Value($"L{branch}B.P") + result.Value($"L{branch}C.P");
            Ref1Assert.Matches(ledPower, 3 * 3.0 * (I / 10), 0.178808, 6);
        }

        Assert.Equal("19,87 mA", result.Results.Get("R1.I").Display);
        Assert.Empty(result.Notes(ProblemCodes.LedOff));
    }

    [Fact]
    public void Scenario_B_day_charge_only()
    {
        var result = Engine.Solve(Scenario(s1: true, s2: false));
        const double Ich = 6 / 5.1;

        Ref1Assert.Matches(result.Value("BAT1.I"), Ich, 1.176471, 6);
        Ref1Assert.Matches(result.Value("BAT1.V"), 12.0 + (0.1 * Ich), 12.117647, 6);
        Ref1Assert.Matches(-result.Value("PV1.P"), (12.0 + (0.1 * Ich)) * Ich, 14.256055, 6);
        Ref1Assert.Matches(result.Value("BAT1.emf.P"), 12.0 * Ich, 14.117647, 6);
        Ref1Assert.Matches(result.Value("PV1.Rs.P"), Ich * Ich * 5, 6.920415, 6);
        Ref1Assert.Matches(-result.Value("PV1.emf.P"), 18 * Ich, 21.176471, 6);

        // ENG-1: with S2 open the LEDs carry no current, so all thirty are off and reported.
        Assert.Equal(30, result.Notes(ProblemCodes.LedOff).Count);
        foreach (var branch in Branches)
        {
            Assert.Equal(0, result.Value($"R{branch}.I"));
            Assert.Equal(0, result.Value($"L{branch}A.I"));
        }
    }

    [Fact]
    public void Scenario_C_day_charging_with_the_load_on()
    {
        var result = Engine.Solve(Scenario(s1: true, s2: true));
        const double V = 1863.0 / 154;
        const double Ipv = (18 - V) / 5;
        const double Iload = (V - 9) / 15;
        const double Ibat = (V - 12) / 0.1;

        Ref1Assert.Matches(result.Value("node.N_BAT.V"), V, 12.097403, 6);
        Ref1Assert.Matches(-result.Value("PV1.I"), Ipv, 1.180519, 6);
        Ref1Assert.Matches(result.Value("S2.I"), Iload, 0.206494, 6);
        Ref1Assert.Matches(result.Value("BAT1.I"), Ibat, 0.974026, 6);
        Ref1Assert.Matches(-result.Value("PV1.emf.P"), 18 * Ipv, 21.249351, 6);
        Ref1Assert.Matches(result.Value("PV1.Rs.P"), Ipv * Ipv * 5, 6.968131, 6);
        Ref1Assert.Matches(result.Value("load.P"), V * Iload, 2.498035, 6);
        Ref1Assert.Matches(result.Value("BAT1.emf.P"), 12 * Ibat, 11.688312, 6);
        Ref1Assert.Matches(result.Value("BAT1.Rint.P"), Ibat * Ibat * 0.1, 0.094873, 6);
        foreach (var branch in Branches)
        {
            Ref1Assert.Matches(result.Value($"R{branch}.I"), Iload / 10, 0.0206494, 7);
            Ref1Assert.Matches(result.Value($"R{branch}.P"), (Iload / 10) * (Iload / 10) * 150, 0.063959, 6);
        }

        Assert.Equal("20,65 mA", result.Results.Get("R1.I").Display);
    }

    [Fact]
    public void Sample_file_as_saved_is_scenario_A()
    {
        var calculation = Engine.Module.Calculate(Samples.Ref1Document(), TestContext.Current.CancellationToken);

        Assert.True(calculation.Succeeded);
        Ref1Assert.Matches(-calculation.Value("BAT1.I"), 3 / 15.1, 0.198675, 6);
    }

    [Fact]
    public void Every_component_has_V_I_and_P_with_the_passive_sign()
    {
        var result = Engine.Solve(Scenario(s1: false, s2: true));

        foreach (var component in Samples.Ref1().Components.Where(component => component.Pins.Count == 2))
        {
            Assert.True(result.Results.Contains(component.Id + ".I"), component.Id);
            Assert.True(result.Results.Contains(component.Id + ".P"), component.Id);
        }

        // The battery delivers (negative), the resistors and LEDs absorb (positive).
        Assert.True(result.Value("BAT1.P") < 0);
        Assert.True(result.Value("R1.P") > 0);
        Assert.True(result.Value("L1A.P") > 0);
        Assert.Equal(0, result.Value("S2.P"));
    }
}
