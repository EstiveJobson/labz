using System.Text.Json;
using FluentAssertions;
using Labz.Bridge;

namespace Labz.Bridge.Tests;

public class BridgeContractTests
{
    [Fact]
    public void Embedded_schema_matches_the_repo_file()
    {
        var file = File.ReadAllText(Path.Combine(RepoPaths.Root, "schemas", "bridge.v1.json"));
        Normalize(BridgeSchema.Text).Should().Be(Normalize(file));
    }

    [Fact]
    public void Known_types_match_the_schema()
    {
        using var document = JsonDocument.Parse(BridgeSchema.Text);
        var names = new List<string>();
        foreach (var definition in document.RootElement.GetProperty("$defs").EnumerateObject())
        {
            if (definition.Value.TryGetProperty("properties", out var properties)
                && properties.TryGetProperty("type", out var typeProperty)
                && typeProperty.TryGetProperty("const", out var constant)
                && constant.ValueKind == JsonValueKind.String)
            {
                names.Add(constant.GetString()!);
            }
        }

        names.Should().BeEquivalentTo(BridgeKinds.All);
    }

    [Fact]
    public void Valid_fixtures_match_the_schema()
    {
        foreach (var file in Directory.GetFiles(RepoPaths.Fixture("valid"), "*.json"))
        {
            BridgeSchema.IsValid(File.ReadAllText(file)).Should().BeTrue(Path.GetFileName(file));
        }
    }

    [Fact]
    public void Invalid_json_fixtures_do_not_match_the_schema()
    {
        var files = Directory.GetFiles(RepoPaths.Fixture("invalid"), "*.json");
        files.Should().NotBeEmpty();
        foreach (var file in files)
        {
            BridgeSchema.IsValid(File.ReadAllText(file)).Should().BeFalse(Path.GetFileName(file));
        }
    }

    [Theory]
    [InlineData("malformed.txt", "malformed_json", null)]
    [InlineData("unknown-type.json", "unknown_type", "cmd-bad-type")]
    [InlineData("wrong-version.json", "wrong_version", "cmd-bad-version")]
    [InlineData("schema-invalid.json", "schema_invalid", "cmd-bad-payload")]
    public void Invalid_fixture_is_rejected_without_changing_state(string file, string code, string? replyTo)
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        session.Handle(File.ReadAllText(RepoPaths.Fixture("valid", "add-component.json")));
        var before = session.Capture();
        var events = session.Handle(File.ReadAllText(RepoPaths.Fixture("invalid", file)));

        events.Should().ContainSingle();
        var error = BridgeAssert.Read<ErrorPayload>(events[0]);
        error.Type.Should().Be("error");
        error.ReplyTo.Should().Be(replyTo);
        error.Payload.Code.Should().Be(code);
        error.Payload.Message.Should().Contain("não");
        session.Capture().SameAs(before).Should().BeTrue();
    }

    [Fact]
    public void Add_component_fixture_places_a_resistor_and_the_reply_validates()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        var events = session.Handle(File.ReadAllText(RepoPaths.Fixture("valid", "add-component.json")));
        var state = BridgeAssert.Read<StateChangedPayload>(events.Single());
        state.ReplyTo.Should().Be("cmd-add");
        state.Payload.Components.Should().ContainSingle();
        state.Payload.Components[0].Id.Should().Be("R1");
        state.Payload.Components[0].X.Should().Be(100);
        state.Payload.Components[0].Y.Should().Be(80);
        BridgeAssert.MatchesDrawing(session, events[0]);
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
}
