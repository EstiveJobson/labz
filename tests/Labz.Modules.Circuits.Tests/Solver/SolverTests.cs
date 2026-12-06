using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Solver;

namespace Labz.Modules.Circuits.Tests.Solver;

public sealed class SolverTests
{
    [Fact]
    public void Forward_led_conducts_with_a_fixed_drop()
    {
        var result = Engine.Solve(new CircuitBuilder()
            .Source("V1", "5 V").Resistor("R1", "100 Ω").Led("D1", "3 V").Ground()
            .Net("N1", "V1.+", "R1.1").Net("N2", "R1.2", "D1.A").Net("0", "V1.-", "D1.K", "GND.g")
            .Build());

        Assert.Equal(0.02, result.Value("D1.I"), 12);
        Assert.Equal(3, result.Value("D1.V"), 12);
        Assert.Empty(result.Notes(ProblemCodes.LedOff));
    }

    [Fact]
    public void Reversed_led_is_open_and_reported()
    {
        // ENG-1: a reverse-biased LED is treated as open; the whole 5 V appears across it.
        var result = Engine.Solve(new CircuitBuilder()
            .Source("V1", "5 V").Resistor("R1", "150 Ω").Led("D1").Ground()
            .Net("N1", "V1.+", "R1.1").Net("N2", "R1.2", "D1.K").Net("0", "V1.-", "D1.A", "GND.g")
            .Build());

        Assert.Equal(0, result.Value("D1.I"));
        Assert.Equal(-5, result.Value("D1.V"), 12);
        Assert.Equal(0, result.Value("R1.I"));
        var note = Assert.Single(result.Problems, problem => problem.Code == ProblemCodes.LedOff);
        Assert.False(note.Blocking);
        Assert.Equal(["D1"], note.ComponentIds);
        Assert.Equal(
            "O LED D1 não conduz (polarização reversa ou tensão abaixo de Vf) e foi tratado como aberto.",
            note.Message);
    }

    [Fact]
    public void Three_leds_below_their_total_forward_voltage_are_all_off()
    {
        // ENG-1: 5 V cannot drive three 3 V LEDs in series, so none conducts.
        var result = Engine.Solve(new CircuitBuilder()
            .Source("V1", "5 V").Resistor("R1", "150 Ω").Led("DA").Led("DB").Led("DC").Ground()
            .Net("N1", "V1.+", "R1.1").Net("N2", "R1.2", "DA.A").Net("NAB", "DA.K", "DB.A").Net("NBC", "DB.K", "DC.A")
            .Net("0", "V1.-", "DC.K", "GND.g")
            .Build());

        Assert.Equal(["DA", "DB", "DC"], result.Notes(ProblemCodes.LedOff));
        Assert.All(["DA", "DB", "DC", "R1"], id => Assert.Equal(0, result.Value(id + ".I")));
        // The nodes between the LEDs have no DC path to ground: their voltage is undetermined.
        Assert.False(result.Results.Contains("node.NAB.V"));
        Assert.False(result.Results.Contains("DA.V"));
        Assert.Equal(5, result.Value("node.N2.V"), 12);
        var note = Assert.Single(result.Problems, problem => problem.Code == ProblemCodes.UndeterminedNode);
        Assert.False(note.Blocking);
        Assert.Contains("NAB, NBC", note.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Led_with_the_lower_forward_voltage_takes_the_current()
    {
        var result = Engine.Solve(new CircuitBuilder()
            .Source("V1", "5 V").Resistor("R1", "100 Ω").Led("D1", "3 V").Led("D2", "2 V").Ground()
            .Net("N1", "V1.+", "R1.1").Net("N2", "R1.2", "D1.A", "D2.A").Net("0", "V1.-", "D1.K", "D2.K", "GND.g")
            .Build());

        Assert.Equal(0.03, result.Value("D2.I"), 12);
        Assert.Equal(0, result.Value("D1.I"));
        Assert.Equal(["D1"], result.Notes(ProblemCodes.LedOff));
    }

    [Fact]
    public void Antiparallel_leds_conduct_one_way_only()
    {
        var result = Engine.Solve(new CircuitBuilder()
            .Source("V1", "5 V").Resistor("R1", "100 Ω").Led("D1").Led("D2").Ground()
            .Net("N1", "V1.+", "R1.1").Net("N2", "R1.2", "D1.K", "D2.A").Net("0", "V1.-", "D1.A", "D2.K", "GND.g")
            .Build());

        Assert.Equal(0.02, result.Value("D2.I"), 12);
        Assert.Equal(0, result.Value("D1.I"));
        Assert.Equal(["D1"], result.Notes(ProblemCodes.LedOff));
    }

    [Fact]
    public void Led_bridged_by_a_closed_switch_is_off()
    {
        var result = Engine.Solve(new CircuitBuilder()
            .Source("V1", "5 V").Resistor("R1", "100 Ω").Led("D1").Switch("S1", closed: true).Ground()
            .Net("N1", "V1.+", "R1.1").Net("N2", "R1.2", "D1.A", "S1.1").Net("0", "V1.-", "D1.K", "S1.2", "GND.g")
            .Build());

        Assert.Equal(0.05, result.Value("S1.I"), 12);
        Assert.Equal(0, result.Value("D1.I"));
        Assert.Equal(["D1"], result.Notes(ProblemCodes.LedOff));
    }

    [Theory]
    [InlineData("5 V", "1 kΩ")]
    [InlineData("12 V", "10 Ω")]
    [InlineData("-5 V", "1 kΩ")]
    [InlineData("0,3 V", "100 Ω")]
    public void Diode_satisfies_shockley_and_kirchhoff(string voltage, string resistance)
    {
        var model = new CircuitBuilder()
            .Source("V1", voltage).Resistor("R1", resistance).Add("D1", ComponentLibrary.Diode).Ground()
            .Net("N1", "V1.+", "R1.1").Net("N2", "R1.2", "D1.A").Net("0", "V1.-", "D1.K", "GND.g")
            .Build();
        var result = Engine.Solve(model);
        var diode = model.Component("D1");

        var current = result.Value("D1.I");
        Assert.Equal(current, result.Value("R1.I"), 15);
        Assert.Equal(model.Component("V1").Value("voltage"), result.Value("R1.V") + result.Value("D1.V"), 9);
        var junction = result.Value("D1.V") - (current * diode.Value("RS"));
        var (shockley, _) = DcSolver.Shockley(diode.Value("IS"), diode.Value("N") * DcSolver.ThermalVoltage, junction);
        var expected = shockley + (DcSolver.Gmin * junction);
        Assert.True(Math.Abs(current - expected) <= (1e-6 * Math.Max(Math.Abs(expected), diode.Value("IS"))) + 1e-15, $"{current} vs {expected}");
    }

    [Fact]
    public void Island_behind_an_open_switch_has_undetermined_voltages()
    {
        var result = Engine.Solve(new CircuitBuilder()
            .Source("V1", "5 V").Switch("S1", closed: false).Resistor("R1", "1 kΩ").Resistor("R2", "1 kΩ")
            .Add("C1", ComponentLibrary.Capacitor, ("capacitance", "10 µF")).Ground()
            .Net("N1", "V1.+", "S1.1", "R2.1").Net("N2", "S1.2", "R1.1").Net("N3", "R1.2", "C1.1")
            .Net("0", "V1.-", "R2.2", "C1.2", "GND.g")
            .Build());

        Assert.False(result.Results.Contains("node.N2.V"));
        Assert.False(result.Results.Contains("S1.V"));
        Assert.Equal(0, result.Value("S1.I"));
        Assert.Equal(0, result.Value("R1.V"));
        Assert.Equal(0.005, result.Value("R2.I"), 12);
    }

    [Fact]
    public void Battery_loop_isolated_by_a_capacitor_still_has_a_current()
    {
        var result = Engine.Solve(new CircuitBuilder()
            .Add("BAT1", ComponentLibrary.Battery,
                ("nominalVoltage", "12 V"), ("internalResistance", "1 Ω"), ("capacity", "7 Ah"), ("usableDepthOfDischarge", "0,5"))
            .Resistor("R1", "11 Ω")
            .Add("C1", ComponentLibrary.Capacitor, ("capacitance", "1 µF")).Ground()
            .Net("NP", "BAT1.+", "R1.1").Net("NM", "BAT1.-", "R1.2", "C1.1").Net("0", "C1.2", "GND.g")
            .Build());

        Assert.Equal(-1, result.Value("BAT1.I"), 12);
        Assert.Equal(11, result.Value("BAT1.V"), 12);
        Assert.False(result.Results.Contains("node.NP.V"));
    }

    [Fact]
    public void Cancellation_is_observed()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() => Engine.Module.Calculate(Samples.Ref1(), source.Token));
    }

    [Fact]
    public void Invalid_circuit_is_not_solved()
    {
        var calculation = Engine.Module.Calculate(new CircuitBuilder()
            .Source("V1", "5 V").Led("D1").Ground()
            .Net("N1", "V1.+", "D1.A").Net("0", "V1.-", "D1.K", "GND.g")
            .Build(), TestContext.Current.CancellationToken);

        Assert.False(calculation.Succeeded);
        Assert.Empty(calculation.Results.All);
        Assert.Equal(ProblemCodes.LedWithoutResistor, Assert.Single(calculation.Problems).Code);
    }
}
