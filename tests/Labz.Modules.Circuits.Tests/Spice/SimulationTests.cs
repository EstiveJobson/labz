using Labz.Core.Modules;
using Labz.Modules.Circuits.Spice;
using Labz.Spice;

namespace Labz.Modules.Circuits.Tests.Spice;

/// <summary>ngspice keeps global state, so every test that loads it runs in this one serial collection.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class NgspiceCollection
{
    public const string Name = "ngspice";
}

/// <summary>
/// SIM-3 to SIM-6 and SIM-9 against the hand calculations of old SPEC §9 with the §9.6 tolerances:
/// 0.5% for linear quantities (RC, Scenario B), 3% where the LED model is involved (Scenarios A and C),
/// and a transient time step of at most τ/1000.
/// </summary>
[Collection(NgspiceCollection.Name)]
[Trait("Category", "Spice")]
public sealed class SimulationTests
{
    private const double Linear = 0.005;
    private const double WithLeds = 0.03;

    private static readonly CircuitSimulator Simulator = new();

    [Fact]
    public void Op_on_ref1_scenario_a_is_within_3_percent()
    {
        var values = Done(Simulator.Simulate(SpiceCircuits.Ref1(s1: false, s2: true), SpiceCircuits.Op())).Values;
        const double I = 3 / 15.1;

        Within(-values.Get("BAT1.I").Value, I, WithLeds);
        Within(values.Get("node.N_BAT.V").Value, 12.0 - (0.1 * I), WithLeds);
        Within(values.Get("R1.I").Value, I / 10, WithLeds);
    }

    [Fact]
    public void Op_on_ref1_scenario_b_is_within_half_a_percent()
    {
        var values = Done(Simulator.Simulate(SpiceCircuits.Ref1(s1: true, s2: false), SpiceCircuits.Op())).Values;
        const double Ich = 6 / 5.1;

        Within(values.Get("BAT1.I").Value, Ich, Linear);
        Within(values.Get("node.N_BAT.V").Value, 12.0 + (0.1 * Ich), Linear);
        Within(-values.Get("PV1.I").Value, Ich, Linear);
    }

    [Fact]
    public void Op_on_ref1_scenario_c_is_within_3_percent()
    {
        var values = Done(Simulator.Simulate(SpiceCircuits.Ref1(s1: true, s2: true), SpiceCircuits.Op())).Values;
        const double V = 1863.0 / 154.0;

        Within(values.Get("node.N_BAT.V").Value, V, WithLeds);
        Within(-values.Get("PV1.I").Value, (18 - V) / 5, WithLeds);
        Within(values.Get("BAT1.I").Value, (V - 12) / 0.1, WithLeds);
        Within(values.Get("R1.I").Value, (V - 9) / 15 / 10, WithLeds);
    }

    [Fact]
    public void Tran_on_the_rc_reference_matches_at_1_s_and_5_s()
    {
        // τ = RC = 1 s, so a 1 ms step is τ/1000 (old SPEC §9.6).
        var outcome = Done(Simulator.Simulate(SpiceCircuits.RcTransient(), SpiceCircuits.Tran("1 ms", "5 s")));
        var time = outcome.Sweep!.Values;
        var vc = outcome.Series.Single(series => series.Id == "node.OUT.V").Values;

        Assert.True(time.Zip(time.Skip(1), (a, b) => b - a).Max() <= 1e-3 * (1 + 1e-9));
        Within(CircuitSimulator.Interpolate(time, vc, 1.0), 12 * (1 - Math.Exp(-1)), Linear);
        Within(CircuitSimulator.Interpolate(time, vc, 5.0), 12 * (1 - Math.Exp(-5)), Linear);
        Assert.Equal(7.5854, Math.Round(12 * (1 - Math.Exp(-1)), 4));
        Assert.Equal(11.919, Math.Round(12 * (1 - Math.Exp(-5)), 3));
        Assert.DoesNotContain(outcome.Series, series => series.Default);
    }

    // SIM-5, also at 5 points per decade, where interpolating on a linear axis would miss (PR16-P3-3, I01).
    [Theory]
    [InlineData("100")]
    [InlineData("5")]
    public void Ac_on_the_rc_low_pass_finds_the_cutoff_with_minus_3_db_and_minus_45_degrees(string pointsPerDecade)
    {
        var outcome = Done(Simulator.Simulate(SpiceCircuits.RcLowPass(), SpiceCircuits.Ac("V1", "OUT", "10 Hz", "100 kHz", pointsPerDecade)));
        var fc = 1 / (2 * Math.PI * 1e3 * 100e-9);
        var frequency = outcome.Sweep!.Values;
        var gain = outcome.Series.Single(series => series.Id == "node.OUT.V.dB").Values;
        var phase = outcome.Series.Single(series => series.Id == "node.OUT.V.phase").Values;

        Assert.Equal(1591.55, Math.Round(fc, 2));
        Within(outcome.Values.Get("ac.OUT.fc").Value, fc, Linear);
        Assert.InRange(CircuitSimulator.LogInterpolate(frequency, gain, fc), -3.01 - 0.05, -3.01 + 0.05);
        Assert.InRange(CircuitSimulator.LogInterpolate(frequency, phase, fc), -45 - 0.5, -45 + 0.5);
        Assert.InRange(outcome.Values.Get("ac.OUT.gainAtFc").Value, -3.01 - 0.05, -3.01 + 0.05);
        Assert.InRange(outcome.Values.Get("ac.OUT.phaseAtFc").Value, -45 - 0.5, -45 + 0.5);
        Assert.Equal("dB", outcome.Values.Get("ac.OUT.gainAtFc").Unit.Symbol);
        Assert.DoesNotContain(outcome.Series, series => series.Default);
        Assert.Null(outcome.Message);
    }

    // UX-AC: REF-1 scenario A (S1 open) cuts PV1 off from the LED strings: no noise plot, a pt-BR explanation.
    [Fact]
    public void Ac_from_a_source_cut_off_by_an_open_switch_explains_it_and_plots_nothing()
    {
        var outcome = Done(Simulator.Simulate(SpiceCircuits.Ref1(s1: false, s2: true), SpiceCircuits.Ac("PV1", "N10AB", "10 Hz", "100 kHz", "10")));

        Assert.Equal(
            "A fonte PV1 está desligada do circuito (por exemplo, por uma chave aberta), então nada chega à saída. Feche o caminho e simule de novo.",
            outcome.Message);
        Assert.Empty(outcome.Series);
        Assert.Null(outcome.Sweep);
        Assert.Empty(outcome.Values.All);
        Assert.NotEmpty(outcome.Log);
    }

    // UX-AC: REF-1 scenario B (S1 closed) reaches the battery node, but with no C or L the response is flat:
    // the plot stays, with a message that says why.
    [Fact]
    public void Ac_on_a_circuit_with_no_capacitor_or_inductor_keeps_the_flat_plot_and_says_why()
    {
        var outcome = Done(Simulator.Simulate(SpiceCircuits.Ref1(s1: true, s2: false), SpiceCircuits.Ac("PV1", "N_BAT", "10 Hz", "100 kHz", "10")));

        Assert.Equal(
            "O circuito não tem capacitor nem indutor, então a resposta é plana em todas as frequências. Adicione um C ou um L para ver uma curva.",
            outcome.Message);
        var gain = outcome.Series.Single(series => series.Id == "node.N_BAT.V.dB").Values;
        Assert.True(gain.Max() - gain.Min() < 1e-6, "flat");
        Assert.InRange(gain[0], -60, -20);
        Assert.DoesNotContain(outcome.Problems, problem => problem.Code == ProblemCodes.SimulationNoCutoff);
    }

    [Fact]
    public void Dc_sweep_of_bat1_matches_the_load_line_and_is_monotonic_below_10_v()
    {
        var outcome = Done(Simulator.Simulate(SpiceCircuits.Ref1(s1: false, s2: true), SpiceCircuits.Dc("BAT1", "9 V", "13 V", "10 mV")));
        var voltage = outcome.Sweep!.Values;
        var load = new double[voltage.Count];
        foreach (var branch in Enumerable.Range(1, 10))
        {
            var current = outcome.Series.Single(series => series.Id == $"R{branch}.I").Values;
            for (var i = 0; i < load.Length; i++)
            {
                load[i] += current[i];
            }
        }

        Assert.Equal(9.0, voltage[0], 9);
        Assert.Equal(13.0, voltage[^1], 9);
        for (var i = 0; i < voltage.Count; i++)
        {
            if (voltage[i] >= 10 - 1e-9)
            {
                Within(load[i], (voltage[i] - 9) / 15.1, WithLeds);
            }
        }

        // D4: from 9 V to 10 V the curve rises without a step. No current can rise faster than the
        // 15.1 Ω of resistance in the loop allows, so a larger jump between points is a discontinuity.
        for (var i = 1; i < voltage.Count && voltage[i] <= 10 + 1e-9; i++)
        {
            Assert.True(load[i] >= load[i - 1], $"not monotonic at {voltage[i]} V");
            Assert.True(load[i] - load[i - 1] <= (voltage[i] - voltage[i - 1]) / 15.0, $"jump at {voltage[i]} V");
        }
    }

    // UX-DC: REF-1 has dozens of curves; the core marks the main ones and still returns all of them.
    [Fact]
    public void Dc_sweep_of_ref1_marks_four_to_six_main_curves_per_axis_and_keeps_every_curve()
    {
        var outcome = Done(Simulator.Simulate(SpiceCircuits.Ref1(s1: false, s2: true), SpiceCircuits.Dc("BAT1", "9 V", "13 V", "100 mV")));
        var marked = outcome.Series.Where(series => series.Default).Select(series => series.Id).ToList();

        foreach (var group in outcome.Series.GroupBy(series => series.Unit.Symbol))
        {
            Assert.InRange(group.Count(series => series.Default), 4, DcDefaults.MaxPerAxis);
        }

        Assert.Contains("BAT1.I", marked);
        Assert.Contains("node.N_BAT.V", marked);
        Assert.Contains("PV1.I", marked);
        Assert.Contains("node.N_LOAD.V", marked);
        Assert.All(Enumerable.Range(1, 10), branch => Assert.Contains(outcome.Series, series => series.Id == $"R{branch}.I"));
        Assert.True(outcome.Series.Count > 2 * DcDefaults.MaxPerAxis, $"{outcome.Series.Count} curves");
    }

    [Fact]
    public void The_fitted_led_drops_3_00_v_at_20_ma_in_ngspice()
    {
        var offset = LedSpiceModel.Offset(3.0);
        var saturation = LedSpiceModel.JunctionSaturationCurrent(3.0, 0.020);
        var run = new NgspiceSession().Run(
        [
            "* SIM-9 LED at 20 mA",
            "i1 0 a DC 0.02",
            $"v_vf a j DC {NetlistWriter.Number(offset)}",
            "d1 j 0 m_led",
            $".model m_led D(IS={NetlistWriter.Number(saturation)} N={NetlistWriter.Number(LedSpiceModel.EmissionCoefficient)} RS=0)",
            ".op",
            ".end",
        ]);

        Assert.Equal(SpiceRunStatus.Done, run.Status);
        Assert.InRange(run.Vector("a")!.Real[0], 3.00 - 0.02, 3.00 + 0.02);
    }

    [Fact]
    public void A_missing_dll_is_unavailable_in_ptbr_and_the_engine_still_solves()
    {
        var missing = new CircuitSimulator(new NgspiceSession(Path.Combine(Path.GetTempPath(), "labz-no-ngspice", "ngspice.dll")));

        var outcome = missing.Simulate(SpiceCircuits.Ref1(s1: false, s2: true), SpiceCircuits.Op());

        Assert.Equal(SimulationStatus.Unavailable, outcome.Status);
        Assert.Contains("ngspice", outcome.Message, StringComparison.Ordinal);
        Assert.Contains("continuam funcionando", outcome.Message, StringComparison.Ordinal);
        Engine.Solve(SpiceCircuits.Ref1(s1: false, s2: true));
    }

    [Fact]
    public void A_bad_setting_is_blocked_with_a_ptbr_message_and_nothing_runs()
    {
        var outcome = Simulator.Simulate(SpiceCircuits.RcTransient(), SpiceCircuits.Tran("abc", "5 s"));

        Assert.Equal(SimulationStatus.Blocked, outcome.Status);
        Assert.StartsWith("O campo \"Passo\" da simulação é inválido", outcome.Message, StringComparison.Ordinal);
        Assert.Empty(outcome.Log);
    }

    [Fact]
    public void An_error_in_ngspice_reads_erro_na_simulacao_with_the_raw_log()
    {
        // Two capacitors in series leave the middle node with no DC path: the engine reports it as
        // undetermined, ngspice cannot find an operating point there.
        var model = new CircuitBuilder()
            .Source("V1", "5 V")
            .Add("C1", Circuits.Library.ComponentLibrary.Capacitor, ("capacitance", "1 µF"))
            .Add("C2", Circuits.Library.ComponentLibrary.Capacitor, ("capacitance", "1 µF"))
            .Ground()
            .Net("IN", "V1.+", "C1.1")
            .Net("MID", "C1.2", "C2.1")
            .Net("0", "V1.-", "C2.2", "GND.g")
            .Build();

        var outcome = Simulator.Simulate(model, SpiceCircuits.Op());

        Assert.True(outcome.Status == SimulationStatus.Failed, $"{outcome.Status}\n{string.Join("\n", outcome.Log)}");
        Assert.StartsWith("Erro na simulação: ", outcome.Message, StringComparison.Ordinal);
        Assert.NotEmpty(outcome.Log);
    }
    [Fact]
    public void The_simulated_circuit_is_not_changed()
    {
        var model = SpiceCircuits.Ref1(s1: false, s2: true);
        var before = model.Canonical();

        Simulator.Simulate(model, SpiceCircuits.Dc("BAT1", "9 V", "13 V", "100 mV"));

        Assert.Equal(before, model.Canonical());
    }

    // PR16-P3-2 (SIM-8): ngspice warns but finishes: Done, one non-blocking simulation_warning note in pt-BR,
    // and the warning in the log. No circuit the editor accepts makes ngspice 47 warn, so a diode shorted to
    // ground with a bad model parameter is added: it carries no current and changes no value.
    [Fact]
    public void A_run_with_an_ngspice_warning_is_done_with_a_warning_note_and_the_log_line()
    {
        var simulator = new CircuitSimulator
        {
            NetlistForTests = lines => [.. lines.Take(lines.Count - 1), "Dlabzwarn 0 0 labzwarn", ".model labzwarn D(IS=1e-14 FOO=1)", lines[^1]],
        };

        var outcome = Done(simulator.Simulate(SpiceCircuits.RcLowPass(), SpiceCircuits.Op()));

        var note = Assert.Single(outcome.Problems);
        Assert.Equal(ProblemCodes.SimulationWarning, note.Code);
        Assert.False(note.Blocking);
        Assert.Equal(Strings.SimWarnings(1), note.Message);
        Assert.Equal("O ngspice emitiu 1 aviso(s). Veja o log da simulação.", note.Message);
        Assert.Contains(outcome.Log, line => line.StartsWith("stderr Warning: Model issue", StringComparison.Ordinal));
    }

    private static SimulationOutcome Done(SimulationOutcome outcome)
    {
        Assert.True(outcome.Status == SimulationStatus.Done, $"{outcome.Status}: {outcome.Message}\n{string.Join("\n", outcome.Log.TakeLast(20))}");
        return outcome;
    }

    private static void Within(double actual, double expected, double tolerance)
    {
        var error = Math.Abs(actual - expected) / Math.Abs(expected);
        Assert.True(error <= tolerance, $"{actual} vs {expected}: relative error {error:P3} over {tolerance:P1}");
    }
}
