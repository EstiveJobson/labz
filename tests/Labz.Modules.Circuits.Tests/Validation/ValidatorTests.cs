using Labz.Core.Modules;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Validation;

namespace Labz.Modules.Circuits.Tests.Validation;

public sealed class ValidatorTests
{
    /// <summary>A 5 V source driving R1 to ground: the base the fixtures below break.</summary>
    private static CircuitBuilder Valid() => new CircuitBuilder()
        .Source("V1", "5 V")
        .Resistor("R1", "1 kΩ")
        .Ground()
        .Net("N1", "V1.+", "R1.1")
        .Net("0", "V1.-", "R1.2", "GND.g");

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Ref1_scenarios_are_valid(bool s1, bool s2)
    {
        var model = Samples.Ref1().WithSwitch("S1", s1).WithSwitch("S2", s2);

        Assert.Empty(CircuitValidator.Validate(model));
    }

    [Fact]
    public void Valid_fixture_has_no_problems()
    {
        Assert.Empty(CircuitValidator.Validate(Valid().Build()));
    }

    [Fact]
    public void Missing_ground_is_reported()
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Resistor("R1", "1 kΩ")
            .Net("N1", "V1.+", "R1.1")
            .Net("N2", "V1.-", "R1.2")
            .Build();

        var problem = Assert.Single(CircuitValidator.Validate(model));

        Assert.Equal(ProblemCodes.MissingGround, problem.Code);
        Assert.Equal("O circuito não tem terra. Ligue um componente Terra ao circuito.", problem.Message);
        Assert.Equal(["V1", "R1"], problem.ComponentIds);
    }

    // PR15-P3-4: a blank project opened with the blocking "não tem terra" before anything was drawn.
    [Fact]
    public void An_empty_circuit_has_no_problems_but_one_part_still_needs_a_ground()
    {
        Assert.Empty(CircuitValidator.Validate(new CircuitBuilder().Build()));

        var one = new CircuitBuilder().Resistor("R1", "1 kΩ").Build();
        var problems = CircuitValidator.Validate(one);
        Assert.Contains(problems, problem => problem.Code == ProblemCodes.MissingGround && problem.Blocking && problem.ComponentIds.SequenceEqual(["R1"]));
    }

    // PR15-P2-1: a net named "0" used to count as ground on its own, so a circuit with no Terra still solved.
    [Fact]
    public void A_net_named_0_is_not_a_ground()
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Resistor("R1", "1 kΩ")
            .Net("N1", "V1.+", "R1.1")
            .Net("0", "V1.-", "R1.2")
            .Build();

        var problem = Assert.Single(CircuitValidator.Validate(model));

        Assert.Equal(ProblemCodes.MissingGround, problem.Code);
        Assert.True(problem.Blocking);
    }

    // PR15-P2-1: a source whose network touches ground only through an LED has no return path, so no
    // ground reference, even though every part is structurally connected to the Terra.
    [Fact]
    public void A_source_tied_to_ground_only_through_an_led_has_no_ground_reference()
    {
        var model = new CircuitBuilder()
            .Source("V1", "12 V")
            .Resistor("R1", "470 Ω")
            .Resistor("R2", "1 kΩ")
            .Led("D1")
            .Ground()
            .Net("N1", "V1.+", "R1.1")
            .Net("N2", "R1.2", "D1.A")
            .Net("N3", "V1.-", "R2.1")
            .Net("NG", "D1.K", "R2.2", "GND.g")
            .Build();
        Assert.Empty(CircuitValidator.Validate(model));

        var cut = new CircuitBuilder()
            .Source("V1", "12 V")
            .Resistor("R1", "470 Ω")
            .Led("D1")
            .Ground()
            .Net("N1", "V1.+", "R1.1")
            .Net("N2", "R1.2", "D1.A", "R2.2")
            .Net("NG", "D1.K", "GND.g")
            .Resistor("R2", "1 kΩ")
            .Net("N3", "V1.-", "R2.1")
            .Build();

        var problem = Assert.Single(CircuitValidator.Validate(cut));
        Assert.Equal(ProblemCodes.FloatingNode, problem.Code);
        Assert.True(problem.Blocking);
        Assert.Equal(["D1", "R1", "R2", "V1"], problem.ComponentIds);
    }

    // A source loop behind a capacitor still solves as an island (docs/engine.md): no ground-reference problem.
    [Fact]
    public void A_source_loop_behind_a_capacitor_keeps_its_ground_reference()
    {
        var model = new CircuitBuilder()
            .Add("BAT1", ComponentLibrary.Battery, ("nominalVoltage", "12 V"), ("internalResistance", "0,1 Ω"), ("capacity", "7 Ah"), ("usableDepthOfDischarge", "0,5"))
            .Resistor("R1", "100 Ω")
            .Add("C1", ComponentLibrary.Capacitor, ("capacitance", "1 µF"))
            .Ground()
            .Net("NP", "BAT1.+", "R1.1")
            .Net("NM", "BAT1.-", "R1.2", "C1.1")
            .Net("NG", "C1.2", "GND.g")
            .Build();

        Assert.Empty(CircuitValidator.Validate(model));
    }

    // PR15-P2-1: with a Terra that touches nothing else, the rest of the circuit has no path to ground.
    [Fact]
    public void A_circuit_cut_off_from_its_terra_is_floating_and_blocking()
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Resistor("R1", "1 kΩ")
            .Ground()
            .Net("N1", "V1.+", "R1.1")
            .Net("0", "V1.-", "R1.2")
            .Build();

        var problems = CircuitValidator.Validate(model);

        var floating = Assert.Single(problems, problem => problem.Code == ProblemCodes.FloatingNode);
        Assert.True(floating.Blocking);
        Assert.Equal(["R1", "V1"], floating.ComponentIds);
    }

    [Fact]
    public void Floating_part_is_reported_with_its_components()
    {
        var model = Valid()
            .Resistor("R5", "10 Ω")
            .Resistor("R6", "10 Ω")
            .Net("X", "R5.1", "R6.1")
            .Net("Y", "R5.2", "R6.2")
            .Build();

        var problem = Assert.Single(CircuitValidator.Validate(model));

        Assert.Equal(ProblemCodes.FloatingNode, problem.Code);
        Assert.Equal("Os componentes R5, R6 não têm ligação com o terra.", problem.Message);
        Assert.Equal(["R5", "R6"], problem.ComponentIds);
    }

    [Fact]
    public void Unconnected_pin_is_reported()
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Resistor("R1", "1 kΩ")
            .Resistor("R2", "1 kΩ")
            .Ground()
            .Net("N1", "V1.+", "R1.1", "R2.1")
            .Net("0", "V1.-", "R1.2", "GND.g")
            .Build();

        var problem = Assert.Single(CircuitValidator.Validate(model));
        Assert.Equal(ProblemCodes.UnconnectedPin, problem.Code);
        Assert.Equal("O pino 2 de R2 não está ligado.", problem.Message);
        Assert.Equal(["R2"], problem.ComponentIds);
    }

    [Fact]
    public void Source_shorted_by_a_closed_switch_is_reported()
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Resistor("R1", "1 kΩ")
            .Switch("S1", closed: true)
            .Ground()
            .Net("N1", "V1.+", "R1.1", "S1.1")
            .Net("0", "V1.-", "R1.2", "S1.2", "GND.g")
            .Build();

        var problem = Assert.Single(CircuitValidator.Validate(model));

        Assert.Equal(ProblemCodes.SourceShorted, problem.Code);
        Assert.Equal("A fonte V1 está em curto: seus terminais estão ligados sem resistência.", problem.Message);
        Assert.Equal(["V1", "S1"], problem.ComponentIds);
    }

    [Fact]
    public void Open_switch_across_a_source_is_not_a_short()
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Resistor("R1", "1 kΩ")
            .Switch("S1", closed: false)
            .Ground()
            .Net("N1", "V1.+", "R1.1", "S1.1")
            .Net("0", "V1.-", "R1.2", "S1.2", "GND.g")
            .Build();

        Assert.Empty(CircuitValidator.Validate(model));
    }

    [Fact]
    public void Battery_with_both_pins_on_one_net_is_shorted()
    {
        var model = new CircuitBuilder()
            .Add("BAT1", ComponentLibrary.Battery,
                ("nominalVoltage", "12 V"), ("internalResistance", "0,1 Ω"), ("capacity", "7 Ah"), ("usableDepthOfDischarge", "0,5"))
            .Ground()
            .Net("0", "BAT1.+", "BAT1.-", "GND.g")
            .Build();

        var problem = Assert.Single(CircuitValidator.Validate(model));

        Assert.Equal(ProblemCodes.SourceShorted, problem.Code);
        Assert.Equal(["BAT1"], problem.ComponentIds);
    }

    [Fact]
    public void Two_sources_in_parallel_form_a_loop()
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Source("V2", "3 V")
            .Resistor("R1", "1 kΩ")
            .Ground()
            .Net("N1", "V1.+", "V2.+", "R1.1")
            .Net("0", "V1.-", "V2.-", "R1.2", "GND.g")
            .Build();

        var problem = Assert.Single(CircuitValidator.Validate(model));

        Assert.Equal(ProblemCodes.SourceLoop, problem.Code);
        Assert.Equal(
            "Os componentes V2, V1 formam um laço sem resistência (fontes de tensão, chaves fechadas ou indutores).",
            problem.Message);
        Assert.Equal(["V2", "V1"], problem.ComponentIds);
    }

    [Fact]
    public void Led_straight_across_a_source_has_no_resistor()
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Led("D1")
            .Ground()
            .Net("N1", "V1.+", "D1.A")
            .Net("0", "V1.-", "D1.K", "GND.g")
            .Build();

        var problem = Assert.Single(CircuitValidator.Validate(model));

        Assert.Equal(ProblemCodes.LedWithoutResistor, problem.Code);
        Assert.Equal("O LED D1 está ligado a uma fonte sem resistor em série (D1, V1).", problem.Message);
        Assert.Equal(["D1", "V1"], problem.ComponentIds);
    }

    [Fact]
    public void Led_bridged_by_a_closed_switch_and_antiparallel_leds_are_allowed()
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Resistor("R1", "150 Ω")
            .Led("D1")
            .Led("D2")
            .Switch("S1", closed: true)
            .Ground()
            .Net("N1", "V1.+", "R1.1")
            .Net("N2", "R1.2", "D1.A", "D2.K", "S1.1")
            .Net("0", "V1.-", "D1.K", "D2.A", "S1.2", "GND.g")
            .Build();

        Assert.Empty(CircuitValidator.Validate(model));
    }

    [Theory]
    [InlineData("0,5 mΩ")]
    [InlineData("2 TΩ")]
    public void Resistance_outside_1_mOhm_to_1_TOhm_is_reported(string resistance)
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Resistor("R1", resistance)
            .Ground()
            .Net("N1", "V1.+", "R1.1")
            .Net("0", "V1.-", "R1.2", "GND.g")
            .Build();

        var problem = Assert.Single(CircuitValidator.Validate(model));

        Assert.Equal(ProblemCodes.OutOfRange, problem.Code);
        Assert.StartsWith("A resistência de R1 (", problem.Message, StringComparison.Ordinal);
        Assert.EndsWith("está fora da faixa permitida (de 1 mΩ a 1 TΩ).", problem.Message, StringComparison.Ordinal);
        Assert.Equal(["R1"], problem.ComponentIds);
    }

    [Theory]
    [InlineData("1 mΩ")]
    [InlineData("1 TΩ")]
    public void Resistance_at_the_range_limits_is_accepted(string resistance)
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Resistor("R1", resistance)
            .Ground()
            .Net("N1", "V1.+", "R1.1")
            .Net("0", "V1.-", "R1.2", "GND.g")
            .Build();

        Assert.Empty(CircuitValidator.Validate(model));
    }

    [Fact]
    public void Depth_of_discharge_above_one_is_reported()
    {
        var model = Samples.Ref1().WithValue("BAT1", "usableDepthOfDischarge", new Core.Units.Quantity(1.5, Core.Units.Dimension.None));

        var problem = Assert.Single(CircuitValidator.Validate(model));

        Assert.Equal("A profundidade de descarga útil de BAT1 (1,5) deve ser maior que 0 e no máximo 1.", problem.Message);
    }

    [Fact]
    public void Every_problem_names_components_and_is_pt_BR()
    {
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Source("V2", "5 V")
            .Resistor("R1", "0,1 mΩ")
            .Resistor("R2", "1 kΩ")
            .Net("N1", "V1.+", "V2.+", "R1.1")
            .Net("N2", "V1.-", "V2.-", "R1.2", "R2.1")
            .Build();

        var problems = CircuitValidator.Validate(model);

        Assert.Contains(problems, problem => problem.Code == ProblemCodes.UnconnectedPin);
        Assert.Contains(problems, problem => problem.Code == ProblemCodes.OutOfRange);
        Assert.Contains(problems, problem => problem.Code == ProblemCodes.MissingGround);
        Assert.Contains(problems, problem => problem.Code == ProblemCodes.SourceLoop);
        Assert.All(problems, AssertPtBr);
    }

    private static void AssertPtBr(ModuleProblem problem)
    {
        Assert.True(problem.Blocking);
        Assert.NotEmpty(problem.ComponentIds);
        Assert.DoesNotContain("exception", problem.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" the ", problem.Message, StringComparison.Ordinal);
    }
}
