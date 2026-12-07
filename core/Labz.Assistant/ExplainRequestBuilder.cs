using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Labz.Core.Engine;

namespace Labz.Assistant;

/// <summary>
/// Builds the user message of a question (old SPEC §7.3): the question, the project without layout, every
/// engine result as <c>{resultId, value, unit, display, formula}</c> sorted by id, and the warnings. Only
/// engine output goes in: Grok gets nothing it would have to compute from (AI-5).
/// </summary>
public static class ExplainRequestBuilder
{
    // Compact: the message is a string inside the request, so indentation would only cost tokens.
    private static readonly JsonSerializerOptions WriteOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string UserMessage(string question, JsonNode project, IEnumerable<EngineResult> results, IEnumerable<string> warnings)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(warnings);
        var list = new JsonArray();
        foreach (var result in results.OrderBy(result => result.ResultId, StringComparer.Ordinal))
        {
            list.Add(new JsonObject
            {
                ["resultId"] = result.ResultId,
                ["value"] = result.Value,
                ["unit"] = result.Unit.Symbol,
                ["display"] = result.Display,
                ["formula"] = result.FormulaId,
            });
        }

        var message = new JsonObject
        {
            ["question"] = question.Trim(),
            ["project"] = WithoutLayout(project.DeepClone()),
            ["results"] = list,
            ["warnings"] = new JsonArray([.. warnings.Select(warning => (JsonNode?)JsonValue.Create(warning))]),
        };
        return message.ToJsonString(WriteOptions);
    }

    /// <summary>The request of a question: the system prompt with the never-compute rule, then the message.</summary>
    public static AssistantRequest Request(string model, string userMessage, string schemaName, JsonObject schema) =>
        new(model, [new AssistantMessage("system", AssistantPrompts.Question), new AssistantMessage("user", userMessage)], schemaName, schema);

    /// <summary>Removes every <c>layout</c> property: drawing positions mean nothing to the explanation.</summary>
    internal static JsonNode WithoutLayout(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                obj.Remove("layout");
                foreach (var (_, child) in obj.ToList())
                {
                    if (child is not null)
                    {
                        WithoutLayout(child);
                    }
                }

                break;
            case JsonArray array:
                foreach (var child in array)
                {
                    if (child is not null)
                    {
                        WithoutLayout(child);
                    }
                }

                break;
        }

        return node;
    }
}
