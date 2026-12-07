namespace Labz.Spice;

/// <summary>How an ngspice run ended.</summary>
public enum SpiceRunStatus
{
    Done,
    Failed,
    Cancelled,

    /// <summary>ngspice.dll (or a library it imports) could not be loaded.</summary>
    Unavailable,
}

/// <summary>Stable codes for why a run did not finish. They are logged; the pt-BR text lives in the callers.</summary>
public static class SpiceFailureCodes
{
    public const string LibraryMissing = "library_missing";
    public const string LibraryLoadFailed = "library_load_failed";
    public const string NetlistRejected = "netlist_rejected";
    public const string SimulationError = "simulation_error";
    public const string SimulatorExit = "simulator_exit";
    public const string HaltTimeout = "halt_timeout";
}

/// <summary>One ngspice vector. <see cref="Imaginary"/> is set for complex (AC) vectors only.</summary>
public sealed record SpiceVector(string Name, double[] Real, double[]? Imaginary)
{
    public bool IsComplex => Imaginary is not null;

    public int Length => Real.Length;
}

/// <summary>
/// The result of one ngspice run: its status, the vectors of the plot it produced (names in lower case,
/// as ngspice writes them), every line ngspice printed, and the lines that report errors.
/// </summary>
public sealed record SpiceRun(
    SpiceRunStatus Status,
    string? FailureCode,
    IReadOnlyDictionary<string, SpiceVector> Vectors,
    IReadOnlyList<string> Log,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings)
{
    public SpiceVector? Vector(string name) =>
        Vectors.TryGetValue(name.ToLowerInvariant(), out var vector) ? vector : null;
}
