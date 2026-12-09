using System.Globalization;
using Labz.Core.Modules;
using Labz.Core.Project;
using Labz.Core.Units;
using Labz.Modules.Circuits.Drawing;
using Labz.Modules.Circuits.Editing;
using Labz.Modules.Circuits.Library;
using Labz.Modules.Circuits.Model;

namespace Labz.Bridge;

/// <summary>
/// Turns the core's circuit into the views the web draws. Values are formatted here, in the core,
/// so the web never parses or formats a number (G1, BRG-2).
/// </summary>
public static class StateProjector
{
    /// <summary>The view of a component, or null for a type the library does not know.</summary>
    public static ComponentView? Component(ComponentDocument component)
    {
        ArgumentNullException.ThrowIfNull(component);
        if (!ComponentLibrary.TryGet(component.Type, out var definition))
        {
            return null;
        }

        var parameters = definition.Parameters.Select(parameter => Param(component, parameter)).ToList();
        var pins = Geometry.Pins(component)
            .Select(pin => new PinView(pin.Pin, PinLabel(pin.Pin), pin.At.X, pin.At.Y))
            .ToList();
        return new ComponentView(
            component.Id,
            component.Type,
            definition.DisplayName,
            component.Layout.X,
            component.Layout.Y,
            Geometry.NormalizeRotation(component.Layout.Rotation),
            Summary(definition, parameters),
            parameters,
            pins);
    }

    public static WireView Wire(WireRoute wire)
    {
        ArgumentNullException.ThrowIfNull(wire);
        return new WireView(
            wire.Id,
            wire.NetId,
            new PinRefView(wire.From.ComponentId, wire.From.Pin),
            new PinRefView(wire.To.ComponentId, wire.To.Pin),
            [.. wire.Points.Select(point => new PointView(point.X, point.Y))]);
    }

    /// <summary>Problems numbered from 1, in the order the module reports them.</summary>
    public static IReadOnlyList<ProblemView> Problems(IReadOnlyList<ModuleProblem> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        return [.. problems.Select((problem, index) =>
            new ProblemView(index + 1, problem.Code, problem.Message, problem.ComponentIds, problem.Blocking))];
    }

    /// <summary>Load hours per day and peak-sun hours for every solar panel, as display strings.</summary>
    public static UsageView Usage(CircuitDocument circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);
        var load = new UsageEntryView(UsageSettings.LoadTarget, Strings.UsageLoadLabel, Hours(circuit, UsageSettings.LoadTarget));
        var panels = circuit.Components
            .Where(component => component.Type == ComponentLibrary.SolarPanel)
            .Select(component => new UsageEntryView(component.Id, Strings.UsagePanelLabel(component.Id), Hours(circuit, component.Id)))
            .ToList();
        return new UsageView(load, panels);
    }

    public static HistoryView History(CircuitEditor editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        return new HistoryView(editor.CanUndo, editor.CanRedo);
    }

    /// <summary>The newest project history entries, newest first, or null when there are none (R6).</summary>
    public static IReadOnlyList<HistoryEntryView>? ProjectHistory(ProjectDocument project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var entries = project.History
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Change))
            .Select((entry, index) => (entry, index))
            .OrderByDescending(item => item.entry.At)
            .ThenByDescending(item => item.index)
            .Take(MaxHistory)
            .Select(item => new HistoryEntryView(
                item.entry.At.ToString("dd'/'MM'/'yyyy HH':'mm", CultureInfo.InvariantCulture),
                item.entry.Source == "grok" ? "grok" : "user",
                Clip(item.entry.Change.Trim(), 400)))
            .ToList();
        return entries.Count == 0 ? null : entries;
    }

    /// <summary>Cuts a text to <paramref name="max"/> characters, ending with an ellipsis when cut.</summary>
    internal static string Clip(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    private const int MaxHistory = 50;

    private static ParamView Param(ComponentDocument component, ParameterDefinition parameter)
    {
        var text = component.Params.TryGetValue(parameter.Name, out var written) ? written : parameter.Default;
        var display = parameter.Kind switch
        {
            ParameterKind.Quantity => QuantityDisplay(text, parameter.Unit!),
            ParameterKind.Choice => text ?? string.Empty,
            _ => text ?? string.Empty,
        };
        var choices = parameter.Choices?.Select(choice => new ChoiceView(choice, Capitalize(ComponentLibrary.ChoiceLabel(choice)))).ToList();
        return new ParamView(
            parameter.Name,
            Capitalize(ComponentLibrary.ParameterLabel(parameter.Name)),
            parameter.Kind switch
            {
                ParameterKind.Quantity => "quantity",
                ParameterKind.Choice => "choice",
                _ => "text",
            },
            display,
            parameter.Unit?.Display ?? string.Empty,
            parameter.Required,
            choices);
    }

    // A value that parses is shown in the core's own format ("0,25 W" becomes "250 mW"); one that
    // does not, from a hand-edited file, is shown as written so the person can fix it. A dimensionless
    // value is a plain number with no SI prefix: "0,5", never "500 m" (PR15-P2-2).
    private static string QuantityDisplay(string? text, Unit unit)
    {
        if (text is null)
        {
            return string.Empty;
        }

        try
        {
            var quantity = QuantityParser.Parse(text, unit.Dimension);
            return unit.Dimension == Dimension.None
                ? QuantityFormatter.FormatNumber(quantity.Value)
                : QuantityFormatter.Format(quantity, unit).Trim();
        }
        catch (QuantityFormatException)
        {
            return text;
        }
    }

    private static string Summary(ComponentDefinition definition, IReadOnlyList<ParamView> parameters)
    {
        if (definition.Type == ComponentLibrary.Switch)
        {
            var state = parameters.First(parameter => parameter.Name == "state").Display;
            return state.Length == 0 ? string.Empty : ComponentLibrary.ChoiceLabel(state);
        }

        var main = definition.Parameters.FirstOrDefault(parameter => parameter.Required && parameter.Kind == ParameterKind.Quantity);
        return main is null ? string.Empty : parameters.First(parameter => parameter.Name == main.Name).Display;
    }

    private static string Hours(CircuitDocument circuit, string target)
    {
        var profile = circuit.UsageProfiles.FirstOrDefault(entry => entry.Target == target);
        return profile is null ? string.Empty : QuantityFormatter.Format(Quantity.Of(profile.HoursPerDay, KnownUnits.Hour), KnownUnits.Hour);
    }

    private static string PinLabel(string pin) => pin == "-" ? "−" : pin;

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.InvariantCulture) + text[1..];
}
