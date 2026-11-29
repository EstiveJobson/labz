using System.Text.Json;
using Json.Schema;

namespace Labz.Bridge;

public static class BridgeSchema
{
    private const string ResourceName = "Labz.Bridge.bridge.v1.json";

    public static string Text { get; } = ReadText();

    private static readonly JsonSchema Schema = Load();

    public static bool IsValid(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, Strict());
            return Schema.Evaluate(document.RootElement).IsValid;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal static JsonDocumentOptions Strict() => new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
    };

    private static JsonSchema Load()
    {
        return JsonSchema.FromText(Text, new BuildOptions { Dialect = Dialect.Draft202012 });
    }

    private static string ReadText()
    {
        using var stream = typeof(BridgeSchema).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded schema '{ResourceName}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
