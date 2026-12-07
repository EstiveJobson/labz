using System.Text.Json;
using Labz.Core.Project;
using Labz.Modules.Circuits.Assistant;
using Labz.Modules.Circuits.Model;
using Labz.Modules.Circuits.Project;
using Labz.Modules.Circuits.Solver;

namespace Labz.Modules.Circuits.Tests.Assistant;

// AI-2 and AI-3: Grok's proposals are checked against the schema and old SPEC §7.4, and refused in full.
public class ProposalReaderTests
{
    public static string CircuitFixtures => Path.Combine(RepoPaths.Root, "schemas", "fixtures", "circuit-proposal.v0");

    public static string ChangeFixtures => Path.Combine(RepoPaths.Root, "schemas", "fixtures", "change-proposal.v0");

    public static TheoryData<string> ValidCircuits() => Files(Path.Combine(CircuitFixtures, "valid"));

    public static TheoryData<string, string> InvalidCircuits() => Expected(Path.Combine(CircuitFixtures, "invalid"));

    public static TheoryData<string> ValidChanges() => Files(Path.Combine(ChangeFixtures, "valid"));

    public static TheoryData<string, string> InvalidChanges() => Expected(Path.Combine(ChangeFixtures, "invalid"));

    [Fact]
    public void Embedded_schemas_match_the_repo_files()
    {
        Assert.Equal(Normalize(File.ReadAllText(Path.Combine(RepoPaths.Root, "schemas", "circuit-proposal.v0.json"))), Normalize(ProposalSchemas.CircuitText));
        Assert.Equal(Normalize(File.ReadAllText(Path.Combine(RepoPaths.Root, "schemas", "change-proposal.v0.json"))), Normalize(ProposalSchemas.ChangeText));
    }

    [Fact]
    public void There_are_at_least_ten_malformed_circuit_fixtures_and_every_file_has_an_expectation()
    {
        var folder = Path.Combine(CircuitFixtures, "invalid");
        var files = Directory.GetFiles(folder).Select(path => Path.GetFileName(path)).Where(name => name != "expected.json").Order().ToList();
        var expected = ReadExpected(folder).Keys.Order().ToList();
        Assert.Equal(expected, files);
        Assert.True(files.Count >= 10, $"AI-3 needs 10 or more malformed fixtures, found {files.Count}.");
        foreach (var code in new[] { "unknown_type", "bad_value", "unconnected_pin", "missing_ground", "out_of_range" })
        {
            Assert.Contains(code, ReadExpected(folder).Values);
        }
    }

    [Theory]
    [MemberData(nameof(ValidCircuits))]
    public void A_valid_proposal_becomes_a_circuit_that_solves(string file)
    {
        var result = CircuitProposalReader.Read(File.ReadAllText(Path.Combine(CircuitFixtures, "valid", file)));
        Assert.True(result.Accepted, string.Join(" | ", result.Reasons.Select(reason => reason.Code + ": " + reason.Message)));
        Assert.Empty(result.Reasons);
        var map = CircuitProjectMapper.Map(new ProjectDocument { Modules = new ProjectModules { Circuits = result.Proposal!.Circuit } });
        Assert.Empty(map.Problems);
        Assert.True(new CircuitsModule().Calculate(new ProjectDocument { Modules = new ProjectModules { Circuits = result.Proposal.Circuit } }).Succeeded);
    }

    [Theory]
    [MemberData(nameof(InvalidCircuits))]
    public void A_malformed_proposal_is_refused_in_full_with_a_reason(string file, string code)
    {
        var result = CircuitProposalReader.Read(File.ReadAllText(Path.Combine(CircuitFixtures, "invalid", file)));
        Assert.False(result.Accepted);
        Assert.Null(result.Proposal);
        Assert.NotEmpty(result.Reasons);
        Assert.Equal(code, result.Reasons[0].Code);
        Assert.All(result.Reasons, reason => Assert.False(string.IsNullOrWhiteSpace(reason.Message)));
    }

    [Fact]
    public void Reasons_are_ptbr_sentences_that_name_the_part()
    {
        var result = CircuitProposalReader.Read(File.ReadAllText(Path.Combine(CircuitFixtures, "invalid", "unknown-type.json")));
        Assert.Contains("R1", result.Reasons[0].Message);
        Assert.Contains("transistor", result.Reasons[0].Message);

        var dangling = CircuitProposalReader.Read(File.ReadAllText(Path.Combine(CircuitFixtures, "invalid", "dangling-pin.json")));
        Assert.Contains("R2", dangling.Reasons[0].Message);
        Assert.Contains("não está ligado", dangling.Reasons[0].Message);
    }

    [Fact]
    public void A_code_fence_around_the_json_is_tolerated_but_prose_is_not()
    {
        var json = File.ReadAllText(Path.Combine(CircuitFixtures, "valid", "rc-filter.json"));
        Assert.True(CircuitProposalReader.Read("```json\n" + json + "\n```").Accepted);
        Assert.Equal(ProblemCodes.InvalidJson, CircuitProposalReader.Read("Aqui está: " + json).Reasons[0].Code);
        Assert.Equal(ProblemCodes.InvalidJson, CircuitProposalReader.Read(null).Reasons[0].Code);
    }

    [Fact]
    public void The_ref1_proposal_matches_the_ref1_sample_values_and_topology()
    {
        var result = CircuitProposalReader.Read(File.ReadAllText(Path.Combine(CircuitFixtures, "valid", "ref1.json")));
        var circuit = result.Proposal!.Circuit;
        Assert.Equal(45, circuit.Components.Count);
        Assert.Equal(10, circuit.Components.Count(component => component.Type == "resistor"));
        Assert.Equal(30, circuit.Components.Count(component => component.Type == "led"));
        Assert.Contains(circuit.UsageProfiles, profile => profile.Target == "LOAD" && profile.HoursPerDay == 6);
        Assert.Contains(circuit.UsageProfiles, profile => profile.Target == "PV1" && profile.HoursPerDay == 5);

        // Scenario A as the sample ships (S1 open, S2 closed): the same total current, CIR-5 headline value.
        var calc = new CircuitsModule().Calculate(new ProjectDocument { Modules = new ProjectModules { Circuits = circuit } });
        Assert.True(calc.Succeeded);
        Assert.Equal(-0.198675, calc.Results.Get("BAT1.I").Value, 1e-6);
    }

    [Theory]
    [MemberData(nameof(ValidChanges))]
    public void A_valid_change_proposal_is_read_against_ref1(string file)
    {
        var circuit = Samples.Ref1Document().Modules.Circuits;
        var before = JsonSerializer.Serialize(circuit);
        var result = ChangeProposalReader.Read(File.ReadAllText(Path.Combine(ChangeFixtures, "valid", file)), circuit);
        Assert.True(result.Accepted, string.Join(" | ", result.Reasons.Select(reason => reason.Message)));
        Assert.Equal(before, JsonSerializer.Serialize(circuit));
    }

    [Theory]
    [MemberData(nameof(InvalidChanges))]
    public void A_bad_change_proposal_is_refused_in_full(string file, string code)
    {
        var circuit = Samples.Ref1Document().Modules.Circuits;
        var before = JsonSerializer.Serialize(circuit);
        var result = ChangeProposalReader.Read(File.ReadAllText(Path.Combine(ChangeFixtures, "invalid", file)), circuit);
        Assert.False(result.Accepted);
        Assert.Equal(code, result.Reasons[0].Code);
        Assert.Equal(before, JsonSerializer.Serialize(circuit));
    }

    [Fact]
    public void A_change_keeps_the_stored_from_value_and_applies_on_a_copy()
    {
        var circuit = Samples.Ref1Document().Modules.Circuits;
        var result = ChangeProposalReader.Read(File.ReadAllText(Path.Combine(ChangeFixtures, "valid", "r1-to-180.json")), circuit);
        var change = Assert.Single(result.Proposal!.Changes);
        Assert.Equal("R1.resistance", change.Target);
        Assert.Equal("180 Ω", change.To);
        Assert.Equal(circuit.Components.First(component => component.Id == "R1").Params["resistance"], change.From);

        var applied = ChangeProposalReader.Apply(circuit, result.Proposal.Changes);
        Assert.Equal("180 Ω", applied.Components.First(component => component.Id == "R1").Params["resistance"]);
        Assert.NotEqual("180 Ω", circuit.Components.First(component => component.Id == "R1").Params["resistance"]);
    }

    [Fact]
    public void A_change_proposal_that_breaks_one_value_applies_none()
    {
        var circuit = Samples.Ref1Document().Modules.Circuits;
        const string reply = """
            { "explanation": "Duas mudanças.", "changes": [
              { "target": "R1.resistance", "from": "150 Ω", "to": "180 Ω", "reason": "a" },
              { "target": "R2.resistance", "from": "150 Ω", "to": "0,1 mΩ", "reason": "b" } ] }
            """;
        var result = ChangeProposalReader.Read(reply, circuit);
        Assert.False(result.Accepted);
        Assert.Equal(ProblemCodes.OutOfRange, Assert.Single(result.Reasons).Code);
    }

    private static TheoryData<string> Files(string folder)
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(folder).Select(Path.GetFileName).Order())
        {
            data.Add(file!);
        }

        return data;
    }

    private static TheoryData<string, string> Expected(string folder)
    {
        var data = new TheoryData<string, string>();
        foreach (var (file, code) in ReadExpected(folder).OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            data.Add(file, code);
        }

        return data;
    }

    private static Dictionary<string, string> ReadExpected(string folder) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(folder, "expected.json")))!;

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
