using System.Globalization;
using System.Text.Json.Nodes;

namespace Labz.Core.Project;

/// <summary>The project file schema versions this core knows.</summary>
public static class ProjectVersions
{
    /// <summary>The version written by this core (old SPEC §6.1).</summary>
    public const string Current = "0.1";

    /// <summary>
    /// The pre-release draft shape (a root <c>circuit</c> object). It was never shipped; it exists so
    /// the migration pipeline is exercised by a real step.
    /// </summary>
    public const string Legacy = "0.0";
}

/// <summary>One step that rewrites a project file from one schema version to the next.</summary>
public interface IProjectMigration
{
    string FromVersion { get; }

    string ToVersion { get; }

    JsonObject Apply(JsonObject document);
}

public enum ProjectMigrationStatus
{
    Current,
    Migrated,
    Newer,
    OlderUnsupported,
    Invalid,
}

public sealed record ProjectMigrationResult(ProjectMigrationStatus Status, JsonObject? Document);

/// <summary>Walks version to version until the document is at <see cref="ProjectVersions.Current"/>.</summary>
public static class ProjectMigrationPipeline
{
    private static readonly IProjectMigration[] Steps = [new LegacyDraftMigration()];

    public static IReadOnlyList<IProjectMigration> Migrations => Steps;

    public static ProjectMigrationResult Migrate(JsonObject document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!TryReadVersion(document, out var version) || !TryParseVersion(version, out var parsed))
        {
            return new ProjectMigrationResult(ProjectMigrationStatus.Invalid, null);
        }

        var current = ParseVersion(ProjectVersions.Current);
        if (parsed.CompareTo(current) > 0)
        {
            return new ProjectMigrationResult(ProjectMigrationStatus.Newer, null);
        }

        var migrated = false;
        while (version != ProjectVersions.Current)
        {
            var from = ParseVersion(version);
            var step = Steps.FirstOrDefault(candidate => ParseVersion(candidate.FromVersion) == from);
            if (step is null)
            {
                return new ProjectMigrationResult(ProjectMigrationStatus.OlderUnsupported, null);
            }

            document = step.Apply(document);
            version = step.ToVersion;
            migrated = true;
        }

        return new ProjectMigrationResult(migrated ? ProjectMigrationStatus.Migrated : ProjectMigrationStatus.Current, document);
    }

    internal static bool TryReadVersion(JsonObject document, out string version)
    {
        version = string.Empty;
        if (document["schemaVersion"] is not JsonValue value || !value.TryGetValue<string>(out var text)
            || string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        version = text;
        return true;
    }

    /// <summary>Reads "major" or "major.minor" as numbers, so "0.10" is newer than "0.9".</summary>
    internal static bool TryParseVersion(string text, out (int Major, int Minor) version)
    {
        version = default;
        var parts = text.Split('.');
        if (parts.Length is < 1 or > 2
            || !parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit))
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major))
        {
            return false;
        }

        var minor = 0;
        if (parts.Length == 2 && !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out minor))
        {
            return false;
        }

        version = (major, minor);
        return true;
    }

    private static (int Major, int Minor) ParseVersion(string text) =>
        TryParseVersion(text, out var version) ? version : throw new InvalidOperationException($"Bad version '{text}'.");
}

/// <summary>Moves the draft 0.0 root <c>circuit</c> object to <c>modules.circuits</c> (old SPEC §6.1).</summary>
public sealed class LegacyDraftMigration : IProjectMigration
{
    public string FromVersion => ProjectVersions.Legacy;

    public string ToVersion => ProjectVersions.Current;

    public JsonObject Apply(JsonObject document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var circuit = document["circuit"] as JsonObject ?? new JsonObject();
        document.Remove("circuit");
        foreach (var name in new[] { "components", "nets", "usageProfiles", "analyses" })
        {
            circuit[name] ??= new JsonArray();
        }

        document["modules"] = new JsonObject { ["circuits"] = circuit };
        document["history"] ??= new JsonArray();
        document["idea"] ??= string.Empty;
        document["schemaVersion"] = ToVersion;
        return document;
    }
}
