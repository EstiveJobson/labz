using Labz.Core.Project;
using Labz.Modules.Circuits.Drawing;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Assistant;

/// <summary>
/// Writes what an accepted assistant proposal did into the project's <c>history</c>, with source
/// <c>grok</c> (AI-7, old SPEC §6.1), and builds the project an accepted idea becomes (old flow F1).
/// </summary>
public static class AssistantHistory
{
    public const string GrokSource = "grok";

    public const string UserSource = "user";

    /// <summary>One entry per changed value: "R1.resistance: 150 Ω → 180 Ω".</summary>
    public static void RecordChanges(ProjectDocument project, IEnumerable<ParamChange> changes, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(changes);
        foreach (var change in changes)
        {
            project.History.Add(new ProjectHistoryEntry
            {
                At = at,
                Source = GrokSource,
                Change = Strings.HistoryChange(change.Target, change.From.Length == 0 ? "—" : change.From, change.To),
            });
        }
    }

    /// <summary>
    /// A new project from an accepted circuit proposal: the laid-out circuit, the idea as typed, and one
    /// history entry with source grok. The proposal's circuit is copied, never shared.
    /// </summary>
    public static ProjectDocument NewProject(CircuitProposal proposal, string idea, string name, string id, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        var circuit = Editing.CircuitCloner.Clone(proposal.Circuit);
        AutoLayout.Place(circuit);

        // The proposal names its ground net "0"; in a project, ground comes only from the Terra (PR15-P2-1).
        GroundNets.RenameLegacyGround(circuit);
        return new ProjectDocument
        {
            Id = id,
            Name = name,
            CreatedAt = at,
            Idea = idea,
            Modules = new ProjectModules { Circuits = circuit },
            History =
            [
                new ProjectHistoryEntry { At = at, Source = GrokSource, Change = Strings.HistoryIdea(proposal.Summary) },
            ],
        };
    }
}
