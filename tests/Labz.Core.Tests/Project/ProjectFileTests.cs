using System.Text.Json.Nodes;
using Labz.Core.Project;

namespace Labz.Core.Tests.Project;

public class ProjectFileTests
{
    private static string Sample => File.ReadAllText(RepoPaths.Ref1Sample);

    [Fact]
    public void Embedded_schema_matches_the_repo_file()
    {
        var repo = File.ReadAllText(Path.Combine(RepoPaths.Root, "schemas", "project.v0.json"));
        Assert.Equal(repo.Replace("\r\n", "\n", StringComparison.Ordinal).Trim(),
            ProjectSchemaValidator.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim());
    }

    [Fact]
    public void The_REF_1_sample_opens_at_the_current_version()
    {
        var result = ProjectLoader.Load(Sample);

        Assert.Equal(ProjectLoadStatus.Success, result.Status);
        Assert.False(result.Migrated);
        var circuits = result.Document!.Modules.Circuits;
        Assert.Equal(45, circuits.Components.Count);
        Assert.Equal(34, circuits.Nets.Count);
        Assert.Contains(circuits.UsageProfiles, profile => profile.Target == "PV1" && profile.HoursPerDay == 5);
        Assert.Contains(circuits.UsageProfiles, profile => profile.Target == "LOAD" && profile.HoursPerDay == 6);
    }

    // CORE-4 (file level): save then open gives the same document, and results are never written.
    [Fact]
    public void Save_then_open_round_trips_the_REF_1_document()
    {
        var first = ProjectLoader.Load(Sample).Document!;
        var saved = ProjectLoader.Save(first);
        var second = ProjectLoader.Load(saved);

        Assert.Equal(ProjectLoadStatus.Success, second.Status);
        Assert.Equal(saved, ProjectLoader.Save(second.Document!));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Sample), JsonNode.Parse(saved)), "Saving changed the sample's content.");
        Assert.DoesNotContain("\"results\"", saved, StringComparison.Ordinal);
    }

    // CORE-5: a newer or unknown version is refused in pt-BR without a crash.
    [Theory]
    [InlineData("0.2")]
    [InlineData("0.10")]
    [InlineData("1.0")]
    [InlineData("9")]
    public void A_newer_version_is_refused_in_pt_BR(string version)
    {
        var result = ProjectLoader.Load(WithVersion(version));

        Assert.Equal(ProjectLoadStatus.NewerVersion, result.Status);
        Assert.Null(result.Document);
        Assert.Equal("Este projeto foi criado por uma versão mais nova do LABZ e não pode ser aberto.", result.Error);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.2.3")]
    [InlineData("")]
    public void An_unreadable_version_is_refused_in_pt_BR(string version)
    {
        var result = ProjectLoader.Load(WithVersion(version));
        Assert.Equal(ProjectLoadStatus.Invalid, result.Status);
        Assert.Equal("O arquivo do projeto não é válido.", result.Error);
    }

    // CORE-5: an older version is migrated.
    [Theory]
    [InlineData("0.0")]
    [InlineData("0")]
    public void The_legacy_draft_version_is_migrated(string version)
    {
        var current = JsonNode.Parse(Sample)!.AsObject();
        var circuits = current["modules"]!["circuits"]!.DeepClone();
        current.Remove("modules");
        current["circuit"] = circuits;
        current["schemaVersion"] = version;

        var result = ProjectLoader.Load(current.ToJsonString());

        Assert.Equal(ProjectLoadStatus.Success, result.Status);
        Assert.True(result.Migrated);
        Assert.Equal(ProjectVersions.Current, result.Document!.SchemaVersion);
        Assert.Equal(45, result.Document.Modules.Circuits.Components.Count);
    }

    [Theory]
    [InlineData("not json", "O arquivo do projeto não é válido.")]
    [InlineData("[1]", "O arquivo do projeto não é válido.")]
    [InlineData("{ \"schemaVersion\": \"0.1\", \"schemaVersion\": \"0.1\" }", "O arquivo do projeto não é válido.")]
    [InlineData("{ \"schemaVersion\": \"0.1\" }", "O arquivo do projeto não é válido.")]
    public void Invalid_files_are_refused_in_pt_BR(string json, string message)
    {
        var result = ProjectLoader.Load(json);
        Assert.Equal(ProjectLoadStatus.Invalid, result.Status);
        Assert.Equal(message, result.Error);
    }

    [Fact]
    public void Structural_problems_name_the_part_in_pt_BR()
    {
        Assert.Equal("O projeto repete o componente \"R1\".", Error(root => Components(root)[1]!["id"] = "R1"));
        Assert.Equal("O componente \"R1\" não tem o pino \"9\".", Error(root => FirstConnection(root, "N_LOAD", 1)[1] = "9"));
        Assert.Equal("O pino \"R1.1\" está ligado mais de uma vez.", Error(root => FirstConnection(root, "N_LOAD", 2)[0] = "R1"));
        Assert.Equal("A rotação de um componente deve ser 0, 90, 180 ou 270 graus.", Error(root => Components(root)[0]!["layout"]!["rotation"] = 45));
        Assert.Equal("As horas por dia devem ser um número entre 0 e 24.", Error(root => root["modules"]!["circuits"]!["usageProfiles"]![0]!["hoursPerDay"] = 25));
    }

    private static string WithVersion(string version)
    {
        var root = JsonNode.Parse(Sample)!.AsObject();
        root["schemaVersion"] = version;
        return root.ToJsonString();
    }

    private static string? Error(Action<JsonObject> mutate)
    {
        var root = JsonNode.Parse(Sample)!.AsObject();
        mutate(root);
        return ProjectLoader.Load(root.ToJsonString()).Error;
    }

    private static JsonArray Components(JsonObject root) => root["modules"]!["circuits"]!["components"]!.AsArray();

    private static JsonArray FirstConnection(JsonObject root, string net, int index) =>
        root["modules"]!["circuits"]!["nets"]!.AsArray()
            .First(candidate => candidate!["id"]!.GetValue<string>() == net)!["connections"]![index]!.AsArray();
}
