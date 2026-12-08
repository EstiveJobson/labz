using System.Text.Json;
using Labz.Core.Modules;
using Labz.Core.Project;
using Labz.Core.Units;
using Labz.Modules.Circuits.Editing;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Project;
using Labz.Modules.Circuits.Validation;

namespace Labz.Modules.Circuits.Assistant;

/// <summary>
/// One proposed value change. <see cref="From"/> is the value the project holds now, as stored, not the
/// text Grok wrote; <see cref="To"/> is Grok's new value, trimmed.
/// </summary>
public sealed record ParamChange(string ComponentId, string Parameter, string From, string To, string Reason)
{
    public string Target => ComponentId + "." + Parameter;
}

/// <summary>
/// Grok's answer to a question: an explanation (checked number by number later, AI-6) and zero or more
/// changes. The changes are only a proposal until the user accepts them and the engine recalculates (D5).
/// </summary>
public sealed record ChangeProposal(string Explanation, IReadOnlyList<ParamChange> Changes);

public sealed record ChangeProposalResult(ChangeProposal? Proposal, IReadOnlyList<ProposalReason> Reasons)
{
    public bool Accepted => Proposal is not null;
}

/// <summary>
/// Reads Grok's reply to a question (<c>change-proposal.v0</c>) against the current circuit. Every change must
/// name an existing parameter, carry a value that parses, start from the value the project holds now, and
/// leave a circuit with no new problem. One bad change refuses them all: a proposal is never applied in part.
/// </summary>
public static class ChangeProposalReader
{
    public static ChangeProposalResult Read(string? reply, CircuitDocument current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (!ProposalJson.TryParse(reply, out var document))
        {
            return Refused(new ProposalReason(ProblemCodes.InvalidJson, Strings.ProposalInvalidJson()));
        }

        using (document)
        {
            var root = document!.RootElement;
            if (ProposalSchemas.FirstChangeError(root) is { } location)
            {
                return Refused(new ProposalReason(ProblemCodes.Schema, Strings.ProposalSchema(location)));
            }

            var reasons = new List<ProposalReason>();
            var changes = new List<ParamChange>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in root.GetProperty("changes").EnumerateArray())
            {
                var change = ReadChange(item, current, reasons);
                if (change is null)
                {
                    continue;
                }

                if (!seen.Add(change.Target))
                {
                    reasons.Add(new ProposalReason(ProblemCodes.ChangeDuplicate, Strings.ChangeDuplicate(change.Target)));
                    continue;
                }

                changes.Add(change);
            }

            if (reasons.Count == 0 && changes.Count > 0)
            {
                reasons.AddRange(NewProblems(current, changes));
            }

            if (reasons.Count > 0)
            {
                return new ChangeProposalResult(null, reasons);
            }

            var explanation = root.GetProperty("explanation").GetString()!.Trim();
            return new ChangeProposalResult(new ChangeProposal(explanation, changes), []);
        }
    }

    /// <summary>Applies the changes to a copy of the circuit. The caller's circuit is never touched.</summary>
    public static CircuitDocument Apply(CircuitDocument current, IEnumerable<ParamChange> changes)
    {
        var copy = CircuitCloner.Clone(current);
        foreach (var change in changes)
        {
            copy.Components.First(component => component.Id == change.ComponentId).Params[change.Parameter] = change.To;
        }

        return copy;
    }

    private static ParamChange? ReadChange(JsonElement item, CircuitDocument current, List<ProposalReason> reasons)
    {
        var target = item.GetProperty("target").GetString()!.Trim();
        var from = item.GetProperty("from").GetString()!.Trim();
        var to = item.GetProperty("to").GetString()!.Trim();
        var reason = item.GetProperty("reason").GetString()!.Trim();

        var dot = target.LastIndexOf('.');
        var component = dot > 0 ? current.Components.FirstOrDefault(entry => entry.Id == target[..dot]) : null;
        var parameter = component is not null && ComponentLibrary.TryGet(component.Type, out var definition)
            ? definition.Parameter(target[(dot + 1)..])
            : null;
        if (component is null || parameter is null)
        {
            reasons.Add(new ProposalReason(ProblemCodes.ChangeTarget, Strings.ChangeTarget(target)));
            return null;
        }

        var now = component.Params.GetValueOrDefault(parameter.Name) ?? parameter.Default ?? string.Empty;
        switch (parameter.Kind)
        {
            case ParameterKind.Quantity:
                try
                {
                    QuantityParser.Parse(to, parameter.Unit!.Dimension);
                }
                catch (QuantityFormatException exception)
                {
                    reasons.Add(new ProposalReason(ProblemCodes.BadValue, Strings.BadValue(component.Id, parameter.Name, exception.Message)));
                    return null;
                }

                if (!SameQuantity(now, from, parameter.Unit.Dimension))
                {
                    reasons.Add(new ProposalReason(ProblemCodes.ChangeStale, Strings.ChangeStale(component.Id, parameter.Name, Shown(now), Shown(from))));
                    return null;
                }

                break;
            case ParameterKind.Choice:
                if (!parameter.Choices!.Contains(to, StringComparer.Ordinal))
                {
                    reasons.Add(new ProposalReason(
                        ProblemCodes.BadValue,
                        Strings.BadChoice(component.Id, parameter.Name, string.Join(", ", parameter.Choices!.Select(Strings.ChoiceLabel)))));
                    return null;
                }

                if (!string.Equals(now, from, StringComparison.Ordinal))
                {
                    reasons.Add(new ProposalReason(ProblemCodes.ChangeStale, Strings.ChangeStale(component.Id, parameter.Name, Shown(now), Shown(from))));
                    return null;
                }

                break;
            default:
                if (!string.Equals(now, from, StringComparison.Ordinal))
                {
                    reasons.Add(new ProposalReason(ProblemCodes.ChangeStale, Strings.ChangeStale(component.Id, parameter.Name, Shown(now), Shown(from))));
                    return null;
                }

                break;
        }

        return new ParamChange(component.Id, parameter.Name, now, to, reason);
    }

    /// <summary>The value written as <paramref name="from"/> equals the stored value, after unit parsing.</summary>
    private static bool SameQuantity(string now, string from, Dimension dimension)
    {
        if (now.Length == 0 || from.Length == 0)
        {
            return now.Length == from.Length;
        }

        try
        {
            var a = QuantityParser.Parse(now, dimension).Value;
            var b = QuantityParser.Parse(from, dimension).Value;
            return a == b || Math.Abs(a - b) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b));
        }
        catch (QuantityFormatException)
        {
            return false;
        }
    }

    /// <summary>Problems the changed circuit has that the current one does not.</summary>
    private static IEnumerable<ProposalReason> NewProblems(CircuitDocument current, IReadOnlyList<ParamChange> changes)
    {
        var before = Problems(current).Select(Key).ToHashSet(StringComparer.Ordinal);
        return CircuitProposalReader.Reasons(Problems(Apply(current, changes)).Where(problem => !before.Contains(Key(problem))));
    }

    private static IReadOnlyList<ModuleProblem> Problems(CircuitDocument circuit)
    {
        var map = CircuitProjectMapper.Map(new ProjectDocument { Modules = new ProjectModules { Circuits = circuit } });
        return map.Model is null
            ? map.Problems
            : CircuitValidator.Validate(map.Model).Where(problem => problem.Blocking).ToList();
    }

    private static string Key(ModuleProblem problem) => problem.Code + "\n" + problem.Message;

    private static string Shown(string value) => value.Length == 0 ? "—" : value;

    private static ChangeProposalResult Refused(ProposalReason reason) => new(null, [reason]);
}
