using System.Text.Json;
using Labz.Core.Project;
using Labz.Modules.Circuits.Editing;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Project;
using Labz.Modules.Circuits.Validation;

namespace Labz.Modules.Circuits.Assistant;

/// <summary>Why a proposal was refused: a stable code and a pt-BR sentence ready to show.</summary>
public sealed record ProposalReason(string Code, string Message);

/// <summary>One part of an accepted circuit proposal, as Grok described it.</summary>
public sealed record ProposedComponent(string Id, string Type, string? Role, IReadOnlyList<KeyValuePair<string, string>> Params);

/// <summary>
/// A circuit proposal that passed every check of old SPEC §7.4. <see cref="Circuit"/> has no layout yet;
/// <see cref="AutoLayout"/> places it. Its values are still "não verificado" until the engine calculates them (D5).
/// </summary>
public sealed record CircuitProposal(
    string Summary,
    IReadOnlyList<string> Assumptions,
    IReadOnlyList<ProposedComponent> Components,
    CircuitDocument Circuit);

/// <summary>Either a proposal or the reasons it was refused, never both and never part of one.</summary>
public sealed record CircuitProposalResult(CircuitProposal? Proposal, IReadOnlyList<ProposalReason> Reasons)
{
    public bool Accepted => Proposal is not null;
}

/// <summary>
/// Reads Grok's idea → circuit reply (<c>circuit-proposal.v0</c>) and checks it in the order of old SPEC §7.4:
/// the JSON parses; it matches the schema; types are known; params parse with the right dimension; every pin
/// exists and is connected at most once; there is exactly one ground net, named 0; then the circuit validator
/// (floating parts, source loops, unconnected pins, sane ranges). Any failure refuses the whole proposal.
/// </summary>
public static class CircuitProposalReader
{
    public const string GroundNet = "0";

    public static CircuitProposalResult Read(string? reply)
    {
        if (!ProposalJson.TryParse(reply, out var document))
        {
            return Refused(new ProposalReason(ProblemCodes.InvalidJson, Strings.ProposalInvalidJson()));
        }

        using (document)
        {
            var root = document!.RootElement;
            if (ProposalSchemas.FirstCircuitError(root) is { } location)
            {
                var unknown = UnknownTypes(root);
                return unknown.Count > 0
                    ? new CircuitProposalResult(null, unknown)
                    : Refused(new ProposalReason(ProblemCodes.Schema, Strings.ProposalSchema(location)));
            }

            return Check(root);
        }
    }

    private static CircuitProposalResult Check(JsonElement root)
    {
        var reasons = new List<ProposalReason>();
        var circuit = new CircuitDocument();
        var proposed = new List<ProposedComponent>();
        var byId = new Dictionary<string, ComponentDocument>(StringComparer.Ordinal);

        foreach (var item in root.GetProperty("components").EnumerateArray())
        {
            var id = item.GetProperty("id").GetString()!;
            var type = item.GetProperty("type").GetString()!;
            var definition = ComponentLibrary.Get(type);
            if (byId.ContainsKey(id))
            {
                reasons.Add(new ProposalReason(ProblemCodes.DuplicateId, Strings.ProposalDuplicateId(id)));
                continue;
            }

            var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
            var shown = new List<KeyValuePair<string, string>>();
            foreach (var param in item.GetProperty("params").EnumerateArray())
            {
                var name = param.GetProperty("name").GetString()!;
                var value = param.GetProperty("value").GetString()!.Trim();
                if (!parameters.TryAdd(name, value))
                {
                    reasons.Add(new ProposalReason(ProblemCodes.DuplicateParameter, Strings.ProposalDuplicateParameter(id, name)));
                    continue;
                }

                shown.Add(new KeyValuePair<string, string>(name, value));
            }

            var component = new ComponentDocument
            {
                Id = id,
                Type = type,
                Params = parameters,
                Pins = [.. definition.Pins],
                Layout = new LayoutDocument(),
            };
            byId[id] = component;
            circuit.Components.Add(component);
            var role = item.TryGetProperty("role", out var roleElement) ? roleElement.GetString() : null;
            proposed.Add(new ProposedComponent(id, type, string.IsNullOrWhiteSpace(role) ? null : role.Trim(), shown));
        }

        ReadConnections(root, circuit, byId, reasons);
        ReadUsage(root, circuit, byId, reasons);
        if (reasons.Count == 0)
        {
            CheckGround(circuit, byId, reasons);
        }

        if (reasons.Count > 0)
        {
            return new CircuitProposalResult(null, reasons);
        }

        var project = new ProjectDocument { Modules = new ProjectModules { Circuits = circuit } };
        var map = CircuitProjectMapper.Map(project);
        if (map.Model is null)
        {
            return new CircuitProposalResult(null, Reasons(map.Problems));
        }

        var problems = CircuitValidator.Validate(map.Model).Where(problem => problem.Blocking).ToList();
        if (problems.Count > 0)
        {
            return new CircuitProposalResult(null, Reasons(problems));
        }

        var summary = root.GetProperty("summary").GetString()!.Trim();
        var assumptions = root.TryGetProperty("assumptions", out var list)
            ? list.EnumerateArray().Select(entry => entry.GetString()!.Trim()).ToList()
            : [];
        return new CircuitProposalResult(new CircuitProposal(summary, assumptions, proposed, circuit), []);
    }

    private static void ReadConnections(
        JsonElement root,
        CircuitDocument circuit,
        Dictionary<string, ComponentDocument> byId,
        List<ProposalReason> reasons)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var nets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var connection in root.GetProperty("connections").EnumerateArray())
        {
            var netId = connection.GetProperty("net").GetString()!.Trim();
            if (!nets.Add(netId))
            {
                reasons.Add(new ProposalReason(ProblemCodes.DuplicateNet, Strings.ProposalDuplicateNet(netId)));
                continue;
            }

            var net = new NetDocument { Id = netId };
            foreach (var pinElement in connection.GetProperty("pins").EnumerateArray())
            {
                var text = pinElement.GetString()!;
                var dot = text.IndexOf('.', StringComparison.Ordinal);
                var (componentId, pin) = (text[..dot], text[(dot + 1)..]);
                if (!byId.TryGetValue(componentId, out var component))
                {
                    reasons.Add(new ProposalReason(ProblemCodes.UnknownComponent, Strings.ProposalUnknownComponent(netId, text)));
                    continue;
                }

                if (!component.Pins.Contains(pin, StringComparer.Ordinal))
                {
                    reasons.Add(new ProposalReason(ProblemCodes.UnknownPin, Strings.ProposalUnknownPin(componentId, pin)));
                    continue;
                }

                if (!used.Add(text))
                {
                    reasons.Add(new ProposalReason(ProblemCodes.PinReused, Strings.ProposalPinReused(text)));
                    continue;
                }

                net.Connections.Add(new PinEndpoint { ComponentId = componentId, Pin = pin });
            }

            circuit.Nets.Add(net);
        }
    }

    private static void ReadUsage(
        JsonElement root,
        CircuitDocument circuit,
        Dictionary<string, ComponentDocument> byId,
        List<ProposalReason> reasons)
    {
        if (!root.TryGetProperty("usage", out var usage))
        {
            return;
        }

        foreach (var entry in usage.EnumerateArray())
        {
            var target = entry.GetProperty("target").GetString()!.Trim();
            var isTarget = target == Model.UsageSettings.LoadTarget
                || (byId.TryGetValue(target, out var panel) && panel.Type == ComponentLibrary.SolarPanel);
            double hours;
            try
            {
                hours = CircuitEditor.ParseHours(entry.GetProperty("hoursPerDay").GetString()!.Trim());
            }
            catch (EditException)
            {
                isTarget = false;
                hours = 0;
            }

            if (!isTarget || circuit.UsageProfiles.Any(profile => profile.Target == target))
            {
                reasons.Add(new ProposalReason(ProblemCodes.BadUsage, Strings.ProposalBadUsage(target)));
                continue;
            }

            circuit.UsageProfiles.Add(new UsageProfileDocument { Target = target, HoursPerDay = hours });
        }
    }

    /// <summary>Old SPEC §7.4 item 6: at least one ground part, and every ground pin in the one net named 0.</summary>
    private static void CheckGround(CircuitDocument circuit, Dictionary<string, ComponentDocument> byId, List<ProposalReason> reasons)
    {
        var grounds = byId.Values.Where(component => component.Type == ComponentLibrary.Ground).Select(component => component.Id).ToHashSet(StringComparer.Ordinal);
        if (grounds.Count == 0)
        {
            reasons.Add(new ProposalReason(ProblemCodes.MissingGround, Strings.MissingGround()));
            return;
        }

        var groundNets = circuit.Nets
            .Where(net => net.Connections.Any(pin => grounds.Contains(pin.ComponentId)))
            .Select(net => net.Id)
            .ToList();
        if (groundNets.Count != 1 || groundNets[0] != GroundNet)
        {
            reasons.Add(new ProposalReason(ProblemCodes.GroundNet, Strings.ProposalGroundNet()));
        }
    }

    private static List<ProposalReason> UnknownTypes(JsonElement root)
    {
        var reasons = new List<ProposalReason>();
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("components", out var components)
            || components.ValueKind != JsonValueKind.Array)
        {
            return reasons;
        }

        foreach (var item in components.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("type", out var type)
                && type.ValueKind == JsonValueKind.String
                && !ComponentLibrary.TryGet(type.GetString()!, out _))
            {
                var id = item.TryGetProperty("id", out var idElement) && idElement.ValueKind == JsonValueKind.String ? idElement.GetString()! : "?";
                reasons.Add(new ProposalReason(ProblemCodes.UnknownType, Strings.UnknownType(id, type.GetString()!)));
            }
        }

        return reasons;
    }

    internal static List<ProposalReason> Reasons(IEnumerable<Labz.Core.Modules.ModuleProblem> problems) =>
        [.. problems.Select(problem => new ProposalReason(problem.Code, problem.Message))];

    private static CircuitProposalResult Refused(ProposalReason reason) => new(null, [reason]);
}
