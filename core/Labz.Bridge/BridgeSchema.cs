using System.Text.Json;
using Json.Schema;

namespace Labz.Bridge;

/// <summary>The embedded copy of <c>schemas/bridge.v1.json</c> and its validator.</summary>
public static class BridgeSchema
{
    private const string ResourceName = "Labz.Bridge.bridge.v1.json";

    public static string Text { get; } = ReadText();

    private static readonly JsonSchema Schema =
        JsonSchema.FromText(Text, new BuildOptions { Dialect = Dialect.Draft202012 });

    public static bool IsValid(JsonElement message) => Schema.Evaluate(message).IsValid;

    /// <summary>Parses strictly and validates. Returns false for text that is not JSON.</summary>
    public static bool IsValid(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, BridgeJson.StrictDocument);
            return IsValid(document.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string ReadText()
    {
        using var stream = typeof(BridgeSchema).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded schema '{ResourceName}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
