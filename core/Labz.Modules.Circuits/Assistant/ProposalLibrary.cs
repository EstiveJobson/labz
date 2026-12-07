using System.Text;
using Labz.Modules.Circuits.Library;

namespace Labz.Modules.Circuits.Assistant;

/// <summary>
/// The parts list the idea prompt gives Grok: every component type with its pins and parameters, read from
/// <see cref="ComponentLibrary"/> so the prompt never drifts from what the proposal reader accepts.
/// </summary>
public static class ProposalLibrary
{
    /// <summary>One line per type: "- resistor: pins 1, 2; parameters: resistance (Ω, required), powerRating (W, default 0,25 W)".</summary>
    public static string Describe()
    {
        var text = new StringBuilder();
        foreach (var definition in ComponentLibrary.All)
        {
            text.Append("- ").Append(definition.Type).Append(": pins ").Append(string.Join(", ", definition.Pins));
            if (definition.Parameters.Count == 0)
            {
                text.Append("; no parameters");
            }
            else
            {
                text.Append("; parameters: ").Append(string.Join(", ", definition.Parameters.Select(Parameter)));
            }

            text.Append('\n');
        }

        return text.ToString().TrimEnd('\n');
    }

    private static string Parameter(ParameterDefinition parameter)
    {
        var notes = new List<string>();
        if (parameter.Kind == ParameterKind.Quantity)
        {
            notes.Add(parameter.Unit!.Display.Length == 0 ? "a plain number" : parameter.Unit.Display);
        }
        else if (parameter.Choices is { } choices)
        {
            notes.Add("one of " + string.Join(" or ", choices));
        }
        else
        {
            notes.Add("text");
        }

        if (parameter.Required)
        {
            notes.Add("required");
        }
        else if (parameter.Default is { } value)
        {
            notes.Add("default " + value);
        }

        return $"{parameter.Name} ({string.Join(", ", notes)})";
    }
}
