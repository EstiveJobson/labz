using Labz.Core.Modules;
using Labz.Core.Project;
using Labz.Core.Units;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;

namespace Labz.Modules.Circuits.Project;

/// <summary>The outcome of reading a project's circuit: a model, or the problems that stop one.</summary>
public sealed record CircuitMapResult(CircuitModel? Model, IReadOnlyList<ModuleProblem> Problems);

/// <summary>
/// Turns <c>modules.circuits</c> of a project document into a <see cref="CircuitModel"/>. Parameter
/// text is parsed with the units library; a value that does not parse, a missing required value, an
/// unknown parameter or wrong pins become pt-BR problems that name the component.
/// </summary>
public static class CircuitProjectMapper
{
    public static CircuitMapResult Map(ProjectDocument project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var circuits = project.Modules.Circuits;
        var problems = new List<ModuleProblem>();
        var components = new List<Component>();

        foreach (var document in circuits.Components)
        {
            if (!ComponentLibrary.TryGet(document.Type, out var definition))
            {
                problems.Add(Problem(ProblemCodes.UnknownType, Strings.UnknownType(document.Id, document.Type), document.Id));
                continue;
            }

            if (!document.Pins.SequenceEqual(definition.Pins, StringComparer.Ordinal))
            {
                problems.Add(Problem(ProblemCodes.WrongPins, Strings.WrongPins(document.Id, string.Join(", ", definition.Pins)), document.Id));
                continue;
            }

            var component = ReadComponent(document, definition, problems);
            if (component is not null)
            {
                components.Add(component);
            }
        }

        var nets = circuits.Nets
            .Select(net => new Net(net.Id, net.Connections.Select(pin => new PinRef(pin.ComponentId, pin.Pin)).ToList()))
            .ToList();

        var panels = components.Where(component => component.Type == ComponentLibrary.SolarPanel)
            .Select(component => component.Id)
            .ToHashSet(StringComparer.Ordinal);
        double? loadHours = null;
        var peakSun = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var profile in circuits.UsageProfiles)
        {
            if (profile.Target == UsageSettings.LoadTarget)
            {
                loadHours = profile.HoursPerDay;
            }
            else if (panels.Contains(profile.Target))
            {
                peakSun[profile.Target] = profile.HoursPerDay;
            }
        }

        return problems.Count > 0
            ? new CircuitMapResult(null, problems)
            : new CircuitMapResult(new CircuitModel(components, nets, new UsageSettings(loadHours, peakSun)), problems);
    }

    private static Component? ReadComponent(ComponentDocument document, ComponentDefinition definition, List<ModuleProblem> problems)
    {
        var values = new Dictionary<string, Quantity>(StringComparer.Ordinal);
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var ok = true;

        foreach (var name in document.Params.Keys)
        {
            if (definition.Parameter(name) is null)
            {
                problems.Add(Problem(ProblemCodes.UnknownParameter, Strings.UnknownParameter(document.Id, name), document.Id));
                ok = false;
            }
        }

        foreach (var parameter in definition.Parameters)
        {
            var text = document.Params.TryGetValue(parameter.Name, out var written) ? written : parameter.Default;
            if (text is null)
            {
                if (parameter.Required)
                {
                    problems.Add(Problem(ProblemCodes.MissingParameter, Strings.MissingParameter(document.Id, Strings.ParameterLabel(parameter.Name)), document.Id));
                    ok = false;
                }

                continue;
            }

            switch (parameter.Kind)
            {
                case ParameterKind.Quantity:
                    try
                    {
                        var quantity = QuantityParser.Parse(text, parameter.Unit!.Dimension);
                        values[parameter.Name] = quantity;
                    }
                    catch (QuantityFormatException exception)
                    {
                        problems.Add(Problem(ProblemCodes.BadValue, Strings.BadValue(document.Id, Strings.ParameterLabel(parameter.Name), exception.Message), document.Id));
                        ok = false;
                    }

                    break;
                case ParameterKind.Choice when !parameter.Choices!.Contains(text, StringComparer.Ordinal):
                    problems.Add(Problem(ProblemCodes.BadValue, Strings.BadChoice(document.Id, Strings.ParameterLabel(parameter.Name), string.Join(", ", parameter.Choices!.Select(Strings.ChoiceLabel))), document.Id));
                    ok = false;
                    break;
                default:
                    texts[parameter.Name] = text;
                    break;
            }
        }

        return ok ? new Component(document.Id, document.Type, values, texts) : null;
    }

    private static ModuleProblem Problem(string code, string message, string componentId) => new(code, message, [componentId]);
}
