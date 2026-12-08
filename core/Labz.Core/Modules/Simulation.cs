using Labz.Core.Engine;
using Labz.Core.Units;

namespace Labz.Core.Modules;

/// <summary>The analyses a module simulator runs (plan R5).</summary>
public enum SimulationAnalysis
{
    /// <summary>DC operating point (<c>.op</c>).</summary>
    Op,

    /// <summary>DC sweep of one source (<c>.dc</c>).</summary>
    Dc,

    /// <summary>Small-signal frequency response (<c>.ac</c>).</summary>
    Ac,

    /// <summary>Time-domain response (<c>.tran</c>).</summary>
    Tran,
}

/// <summary>How a simulation ended.</summary>
public enum SimulationStatus
{
    Done,

    /// <summary>The request or the circuit has a blocking problem; nothing was run.</summary>
    Blocked,

    /// <summary>The simulator ran and reported an error.</summary>
    Failed,

    Cancelled,

    /// <summary>The simulator could not be loaded (for example a missing ngspice.dll).</summary>
    Unavailable,
}

/// <summary>
/// A simulation request. <see cref="Settings"/> holds the values exactly as the user typed them
/// ("9 V", "1 ms", "100"); the module parses and checks them.
/// </summary>
public sealed record SimulationRequest(SimulationAnalysis Analysis, IReadOnlyDictionary<string, string> Settings)
{
    public string? Setting(string name) =>
        Settings.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}

/// <summary>
/// Progress of a simulation that can also say it is waiting for the previous run to end (a run that did
/// not halt in time keeps the simulator busy, PR16-P2-crash). <see cref="Waiting"/> is called with true when
/// the wait starts and with false when this run starts.
/// </summary>
public interface ISimulationProgress : IProgress<double>
{
    void Waiting(bool waiting);
}

/// <summary>The swept variable of a simulation: the time, the frequency, or the swept source value.</summary>
public sealed record SimulationSweep(string Label, Unit Unit, bool Logarithmic, IReadOnlyList<double> Values);

/// <summary>
/// One simulated curve over <see cref="SimulationSweep.Values"/>, in <see cref="Unit"/>.
/// <see cref="ResultId"/> uses the engine's ids (for example <c>node.N_BAT.V</c>), so a curve can be matched to an engine result.
/// <see cref="Default"/> marks one of the main curves a plot shows first (set for <c>.dc</c> only).
/// </summary>
public sealed record SimulationSeries(string Id, string ResultId, string Label, Unit Unit, IReadOnlyList<double> Values, bool Default = false);

/// <summary>
/// The outcome of a simulation. <see cref="Values"/> holds single numbers (the operating point,
/// or derived values such as the cut-off frequency), each with a formula id (CORE-6).
/// <see cref="Message"/> is pt-BR; <see cref="Log"/> is the simulator's raw output.
/// </summary>
public sealed record SimulationOutcome(
    SimulationStatus Status,
    SimulationAnalysis Analysis,
    string? Message,
    IReadOnlyList<ModuleProblem> Problems,
    SimulationSweep? Sweep,
    IReadOnlyList<SimulationSeries> Series,
    ResultStore Values,
    IReadOnlyList<string> Log)
{
    public static SimulationOutcome Without(SimulationStatus status, SimulationAnalysis analysis, string? message, IReadOnlyList<ModuleProblem> problems, IReadOnlyList<string> log) =>
        new(status, analysis, message, problems, null, [], new ResultStore(), log);
}
