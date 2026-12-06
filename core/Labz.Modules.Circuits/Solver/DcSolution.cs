using Labz.Core.Modules;

namespace Labz.Modules.Circuits.Solver;

/// <summary>
/// The DC state of one component, with the passive sign convention: <see cref="Current"/> flows
/// into the first pin (1, + or A) and a positive V·I means the component absorbs power.
/// </summary>
/// <param name="Voltage">First pin minus second pin, or null when the pins are in different DC islands.</param>
/// <param name="Current">Current into the first pin, in amperes.</param>
public sealed record ComponentState(double? Voltage, double Current);

/// <summary>A solved DC operating point.</summary>
public sealed class DcSolution
{
    public DcSolution(
        IReadOnlyDictionary<string, double> netVoltages,
        IReadOnlyDictionary<string, ComponentState> components,
        IReadOnlyList<string> ledsOff,
        IReadOnlyList<string> undeterminedNets)
    {
        NetVoltages = netVoltages;
        Components = components;
        LedsOff = ledsOff;
        UndeterminedNets = undeterminedNets;
    }

    /// <summary>Voltage to ground of every net that has a DC path to ground.</summary>
    public IReadOnlyDictionary<string, double> NetVoltages { get; }

    /// <summary>The state of every two-pin component, by id.</summary>
    public IReadOnlyDictionary<string, ComponentState> Components { get; }

    /// <summary>LEDs that do not conduct and were treated as open (ENG-1).</summary>
    public IReadOnlyList<string> LedsOff { get; }

    /// <summary>Nets with no DC path to ground: their voltage to ground is undetermined.</summary>
    public IReadOnlyList<string> UndeterminedNets { get; }
}

/// <summary>A solution, or the problems that stopped the solver.</summary>
public sealed record DcSolveResult(DcSolution? Solution, IReadOnlyList<ModuleProblem> Problems);
