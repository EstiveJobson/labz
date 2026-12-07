using Labz.Core.Modules;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Tests.Spice;

/// <summary>The simulation references of old SPEC §9.5 and the REF-1 scenarios, as circuits and requests.</summary>
internal static class SpiceCircuits
{
    /// <summary>12 V step into R = 1 kΩ and C = 1000 µF (τ = 1 s), capacitor starting at 0 V.</summary>
    public static CircuitModel RcTransient() => Rc("1000 µF");

    /// <summary>RC low-pass: R = 1 kΩ, C = 100 nF, fc = 1/(2πRC) = 1591.55 Hz.</summary>
    public static CircuitModel RcLowPass() => Rc("100 nF");

    public static CircuitModel Ref1(bool s1, bool s2) => Samples.Ref1().WithSwitch("S1", s1).WithSwitch("S2", s2);

    public static SimulationRequest Op() => new(SimulationAnalysis.Op, new Dictionary<string, string>());

    public static SimulationRequest Dc(string source, string start, string stop, string step) => new(
        SimulationAnalysis.Dc,
        new Dictionary<string, string> { ["source"] = source, ["start"] = start, ["stop"] = stop, ["step"] = step });

    public static SimulationRequest Ac(string source, string output, string fStart, string fStop, string pointsPerDecade) => new(
        SimulationAnalysis.Ac,
        new Dictionary<string, string>
        {
            ["source"] = source,
            ["output"] = output,
            ["fStart"] = fStart,
            ["fStop"] = fStop,
            ["pointsPerDecade"] = pointsPerDecade,
        });

    public static SimulationRequest Tran(string step, string stop) => new(
        SimulationAnalysis.Tran,
        new Dictionary<string, string> { ["step"] = step, ["stop"] = stop });

    private static CircuitModel Rc(string capacitance) => new CircuitBuilder()
        .Source("V1", "12 V")
        .Resistor("R1", "1 kΩ")
        .Add("C1", ComponentLibrary.Capacitor, ("capacitance", capacitance), ("initialVoltage", "0 V"))
        .Ground()
        .Net("IN", "V1.+", "R1.1")
        .Net("OUT", "R1.2", "C1.1")
        .Net("0", "V1.-", "C1.2", "GND.g")
        .Build();
}
