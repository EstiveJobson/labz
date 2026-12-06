using System.Text.Json;
using Json.Schema;

namespace Labz.Core.Project;

/// <summary>The embedded copy of <c>schemas/project.v0.json</c> and its validator.</summary>
public static class ProjectSchemaValidator
{
    private const string ResourceName = "Labz.Core.project.v0.json";

    public static string Text { get; } = ReadText();

    private static readonly JsonSchema Schema =
        JsonSchema.FromText(Text, new BuildOptions { Dialect = Dialect.Draft202012 });

    public static bool IsValid(JsonElement instance) => Schema.Evaluate(instance).IsValid;

    private static string ReadText()
    {
        using var stream = typeof(ProjectSchemaValidator).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded schema '{ResourceName}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
