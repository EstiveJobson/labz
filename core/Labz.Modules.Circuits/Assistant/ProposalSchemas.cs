using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace Labz.Modules.Circuits.Assistant;

/// <summary>
/// The embedded copies of <c>schemas/circuit-proposal.v0.json</c> and <c>schemas/change-proposal.v0.json</c>.
/// The same text is the structured-output schema sent to Grok and the schema its reply is checked against.
/// </summary>
public static class ProposalSchemas
{
    public const string CircuitName = "circuit-proposal.v0";

    public const string ChangeName = "change-proposal.v0";

    public static string CircuitText { get; } = Read("Labz.Modules.Circuits.circuit-proposal.v0.json");

    public static string ChangeText { get; } = Read("Labz.Modules.Circuits.change-proposal.v0.json");

    private static readonly JsonSchema Circuit = Build(CircuitText);

    private static readonly JsonSchema Change = Build(ChangeText);

    /// <summary>
    /// The schema as structured output takes it: the same rules without the keywords that only document it
    /// (<c>$schema</c>, <c>$id</c>, <c>title</c>, <c>description</c>).
    /// </summary>
    public static JsonObject ForStructuredOutput(string text)
    {
        var node = JsonNode.Parse(text)!.AsObject();
        node.Remove("$schema");
        node.Remove("$id");
        node.Remove("title");
        node.Remove("description");
        return node;
    }

    /// <summary>The JSON pointer of the first failure, or null when the instance is valid.</summary>
    internal static string? FirstCircuitError(JsonElement instance) => FirstError(Circuit, instance);

    internal static string? FirstChangeError(JsonElement instance) => FirstError(Change, instance);

    private static string? FirstError(JsonSchema schema, JsonElement instance)
    {
        var results = schema.Evaluate(instance, new EvaluationOptions { OutputFormat = OutputFormat.List });
        if (results.IsValid)
        {
            return null;
        }

        var failed = results.Details?
            .Where(detail => !detail.IsValid && detail.Errors is { Count: > 0 })
            .Select(detail => detail.InstanceLocation.ToString())
            .OrderByDescending(location => location.Length)
            .FirstOrDefault();
        return string.IsNullOrEmpty(failed) ? "/" : failed;
    }

    private static JsonSchema Build(string text) =>
        JsonSchema.FromText(text, new BuildOptions { Dialect = Dialect.Draft202012 });

    private static string Read(string resource)
    {
        using var stream = typeof(ProposalSchemas).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded schema '{resource}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
