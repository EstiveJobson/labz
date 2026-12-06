using System.Text.Json;
using System.Text.Json.Nodes;

namespace Labz.Core.Project;

public enum ProjectLoadStatus
{
    Success,
    NewerVersion,
    OlderVersion,
    Invalid,
}

/// <summary>The outcome of opening a project file. <see cref="Error"/> is pt-BR and ready to show.</summary>
public sealed record ProjectLoadResult(ProjectLoadStatus Status, ProjectDocument? Document, string? Error, bool Migrated)
{
    public static ProjectLoadResult Success(ProjectDocument document, bool migrated) =>
        new(ProjectLoadStatus.Success, document, null, migrated);

    public static ProjectLoadResult Failure(ProjectLoadStatus status, string error) => new(status, null, error, false);
}

/// <summary>
/// Opens <c>project.labz.json</c> (CORE-4, CORE-5). It never throws for bad input: it parses
/// strictly, migrates older versions, refuses newer ones, validates against the schema, and checks
/// the structure. Results are never part of the file.
/// </summary>
public static class ProjectLoader
{
    public static ProjectLoadResult Load(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Invalid(Strings.ProjectInvalidFile());
        }

        JsonObject root;
        try
        {
            // Strict pass first: JsonNode accepts duplicate keys, JsonDocument can refuse them.
            using (JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false }))
            {
            }

            if (JsonNode.Parse(json) is not JsonObject parsed)
            {
                return Invalid(Strings.ProjectInvalidFile());
            }

            root = parsed;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return Invalid(Strings.ProjectInvalidFile());
        }

        var migration = ProjectMigrationPipeline.Migrate(root);
        switch (migration.Status)
        {
            case ProjectMigrationStatus.Newer:
                return ProjectLoadResult.Failure(ProjectLoadStatus.NewerVersion, Strings.ProjectNewerVersion());
            case ProjectMigrationStatus.OlderUnsupported:
                return ProjectLoadResult.Failure(ProjectLoadStatus.OlderVersion, Strings.ProjectOlderVersion());
            case ProjectMigrationStatus.Invalid:
                return Invalid(Strings.ProjectInvalidFile());
        }

        try
        {
            using var canonical = JsonDocument.Parse(migration.Document!.ToJsonString());
            if (!ProjectSchemaValidator.IsValid(canonical.RootElement))
            {
                return Invalid(Strings.ProjectInvalidFile());
            }

            var document = canonical.Deserialize<ProjectDocument>(ProjectJson.Options);
            if (document is null)
            {
                return Invalid(Strings.ProjectInvalidFile());
            }

            var problem = ProjectStructure.Check(document);
            return problem is null
                ? ProjectLoadResult.Success(document, migration.Status == ProjectMigrationStatus.Migrated)
                : Invalid(problem);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or FormatException)
        {
            return Invalid(Strings.ProjectInvalidFile());
        }
    }

    /// <summary>Writes the document as indented UTF-8 JSON text, always at the current schema version.</summary>
    public static string Save(ProjectDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        document.SchemaVersion = ProjectVersions.Current;
        return ProjectJson.Serialize(document);
    }

    private static ProjectLoadResult Invalid(string error) => ProjectLoadResult.Failure(ProjectLoadStatus.Invalid, error);
}

/// <summary>Structural checks the schema cannot express.</summary>
internal static class ProjectStructure
{
    public static string? Check(ProjectDocument document)
    {
        var circuits = document.Modules.Circuits;
        var components = new Dictionary<string, ComponentDocument>(StringComparer.Ordinal);
        foreach (var component in circuits.Components)
        {
            if (!components.TryAdd(component.Id, component))
            {
                return Strings.ProjectDuplicateComponent(component.Id);
            }

            if (!double.IsFinite(component.Layout.X) || !double.IsFinite(component.Layout.Y)
                || !double.IsFinite(component.Layout.Rotation))
            {
                return Strings.ProjectNonFiniteNumber();
            }

            if (component.Layout.Rotation is not (0 or 90 or 180 or 270))
            {
                return Strings.ProjectRotationStep();
            }
        }

        foreach (var profile in circuits.UsageProfiles)
        {
            if (!double.IsFinite(profile.HoursPerDay) || profile.HoursPerDay is < 0 or > 24)
            {
                return Strings.ProjectUsageHours();
            }
        }

        var netIds = new HashSet<string>(StringComparer.Ordinal);
        var seenPins = new HashSet<string>(StringComparer.Ordinal);
        foreach (var net in circuits.Nets)
        {
            if (!netIds.Add(net.Id))
            {
                return Strings.ProjectDuplicateNet(net.Id);
            }

            foreach (var connection in net.Connections)
            {
                if (!components.TryGetValue(connection.ComponentId, out var component))
                {
                    return Strings.ProjectUnknownComponent(net.Id, connection.ComponentId);
                }

                if (!component.Pins.Contains(connection.Pin, StringComparer.Ordinal))
                {
                    return Strings.ProjectUnknownPin(component.Id, connection.Pin);
                }

                if (!seenPins.Add(component.Id + "." + connection.Pin))
                {
                    return Strings.ProjectPinConnectedTwice(component.Id, connection.Pin);
                }
            }
        }

        return null;
    }
}
