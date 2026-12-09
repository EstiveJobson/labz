using Labz.Core.Project;

namespace Labz.Bridge;

/// <summary>
/// The REF-1 scenarios (PR15-P3-11): A is night (S1 open, S2 closed), B is day with only the battery charging
/// (S1 closed, S2 open), C is day with the load on (both closed). Only the REF-1 example has them; another
/// circuit with switches named S1 and S2 does not.
/// </summary>
public static class Ref1Scenarios
{
    /// <summary>The id of the embedded REF-1 sample, which saving and reopening keep.</summary>
    public const string ProjectId = "3f1c0a7e-5b44-4d2a-8c11-0a1b2c3d4e5f";

    private static readonly Dictionary<string, (string S1, string S2)> States = new(StringComparer.Ordinal)
    {
        ["A"] = ("open", "closed"),
        ["B"] = ("closed", "open"),
        ["C"] = ("closed", "closed"),
    };

    /// <summary>True when the project is REF-1 and still has both scenario switches.</summary>
    public static bool Apply(string? projectId, CircuitDocument circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        return projectId == ProjectId
            && circuit.Components.Count(component => component.Type == "switch" && component.Id is "S1" or "S2") == 2;
    }

    /// <summary>The switch states of a scenario, or null when the id is not A, B or C.</summary>
    public static (string S1, string S2)? StatesOf(string scenario) =>
        States.TryGetValue(scenario, out var states) ? states : null;
}
