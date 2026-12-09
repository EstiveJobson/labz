using Labz.Core.Project;
using Labz.Modules.Circuits.Editing;

namespace Labz.Modules.Circuits.Model;

/// <summary>
/// Ground in the editor comes only from a Terra (ground) component (PR15-P2-1). Older files, and the
/// assistant's circuit proposals, name the ground net "0"; that id used to make a hidden ground of its
/// own, so a project kept working after its Terra was deleted. On load, such a net gets a fresh id.
/// </summary>
public static class GroundNets
{
    /// <summary>The net id that older files and circuit proposals use for ground.</summary>
    public const string LegacyId = "0";

    /// <summary>
    /// Renames the net with the id "0", if any, to the smallest free <c>N{n}</c>. Its connections stay as they
    /// are, so a circuit with a Terra on that net solves exactly as before. Returns true when it renamed one.
    /// </summary>
    public static bool RenameLegacyGround(CircuitDocument circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        var legacy = circuit.Nets.FirstOrDefault(net => net.Id == LegacyId);
        if (legacy is null)
        {
            return false;
        }

        legacy.Id = CircuitEditor.NextId("N", circuit.Nets.Select(net => net.Id));
        return true;
    }
}
