using System.Text;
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
        [InlineData("coordinate-out-of-range.json", "schema_invalid", "cmd-range")]
        [InlineData("coordinate-not-finite.json", "schema_invalid", "cmd-infinite")]
        [InlineData("version-not-number.json", "wrong_version", "cmd-version-type")]
        [InlineData("id-too-long.json", "schema_invalid", null)]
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
        error.Payload.Message.Should().NotContain("(Parameter");
        session.Capture().SameAs(before).Should().BeTrue();
    }

    [Fact]
    public void String_version_is_not_reported_as_version_one()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        var events = session.Handle(File.ReadAllText(RepoPaths.Fixture("invalid", "version-not-number.json")));
        var error = BridgeAssert.Read<ErrorPayload>(events.Single());
        error.Payload.Code.Should().Be(BridgeKinds.WrongVersion);
        error.Payload.Message.Should().Contain("número");
        error.Payload.Message.Should().NotContain("não é suportada");
    }

    [Fact]
    public void Decimal_one_is_the_same_version_as_integer_one()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        var json = """{"v":1.0,"type":"addComponent","id":"one","payload":{"componentType":"resistor","x":0,"y":0}}""";
        BridgeSchema.IsValid(json).Should().BeTrue();
        var state = BridgeAssert.Read<StatePatchPayload>(session.Handle(json).Single());
        state.ReplyTo.Should().Be("one");
        session.Schematic.State.Components.Should().ContainSingle();
    }

    [Fact]
    public void Runtime_english_is_replaced_before_it_reaches_the_ui()
    {
        EditorSession.ForDisplay("Could not find file 'C:\\labz'.").Should().Be(EditorSession.ActionFailedMessage);
        EditorSession.ForDisplay("Value cannot be null. (Parameter 'x')").Should().Be(EditorSession.ActionFailedMessage);
        EditorSession.ForDisplay(".NET number values cannot be written as valid JSON.").Should().Be(EditorSession.ActionFailedMessage);
        EditorSession.ForDisplay("O componente \"R1\" não existe.").Should().Be("O componente \"R1\" não existe.");
    }

    [Fact]
    public void Out_of_range_and_non_finite_coordinates_name_the_limit()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        foreach (var file in new[] { "coordinate-out-of-range.json", "coordinate-not-finite.json" })
        {
            var error = BridgeAssert.Read<ErrorPayload>(
                session.Handle(File.ReadAllText(RepoPaths.Fixture("invalid", file))).Single());
            error.Payload.Code.Should().Be(BridgeKinds.SchemaInvalid);
            error.Payload.Message.Should().Contain("finito").And.Contain("100000");
            session.Schematic.State.Components.Should().BeEmpty();
        }
    }

    [Fact]
    public void Coordinate_bounds_are_inclusive()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        var events = session.Handle(
            """{"v":1,"type":"addComponent","id":"edge","payload":{"componentType":"resistor","x":100000,"y":-100000}}""");
        var state = BridgeAssert.Read<StatePatchPayload>(events.Single());
        state.ReplyTo.Should().Be("edge");
        state.Payload.Components.Should().ContainSingle();
        state.Payload.Components![0].X.Should().Be(100000);
        state.Payload.Components[0].Y.Should().Be(-100000);

        var over = session.Handle(
            """{"v":1,"type":"addComponent","id":"over","payload":{"componentType":"resistor","x":100001,"y":0}}""");
        var error = BridgeAssert.Read<ErrorPayload>(over.Single());
        error.Payload.Code.Should().Be(BridgeKinds.SchemaInvalid);
        error.ReplyTo.Should().Be("over");
        session.Schematic.State.Components.Should().ContainSingle();
    }

    [Theory]
    [InlineData(64, true)]
    [InlineData(65, false)]
    [InlineData(200, false)]
    public void Message_id_length_is_64(int length, bool accepted)
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        var id = new string('a', length);
        var events = session.Handle(
            "{\"v\":1,\"type\":\"addComponent\",\"id\":\"" + id + "\",\"payload\":{\"componentType\":\"resistor\",\"x\":0,\"y\":0}}");
        if (accepted)
        {
            BridgeAssert.Read<StatePatchPayload>(events.Single()).ReplyTo.Should().Be(id);
            session.Schematic.State.Components.Should().ContainSingle();
            return;
        }

        var error = BridgeAssert.Read<ErrorPayload>(events.Single());
        error.Payload.Code.Should().Be(BridgeKinds.SchemaInvalid);
        error.ReplyTo.Should().BeNull();
        session.Schematic.State.Components.Should().BeEmpty();
    }

    [Fact]
    public void Messages_over_64_kibibytes_are_rejected_before_they_can_apply()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        var core = """{"v":1,"type":"addComponent","id":"sized","payload":{"componentType":"resistor","x":0,"y":0}}""";
        var exact = core + new string(' ', 65536 - Encoding.UTF8.GetByteCount(core));
        Encoding.UTF8.GetByteCount(exact).Should().Be(65536);
        BridgeAssert.Read<StatePatchPayload>(session.Handle(exact).Single()).ReplyTo.Should().Be("sized");

        var before = session.Capture();
        var over = session.Handle(exact + " ");
        var error = BridgeAssert.Read<ErrorPayload>(over.Single());
        error.Payload.Code.Should().Be(BridgeKinds.MalformedJson);
        error.ReplyTo.Should().BeNull();
        error.Payload.Message.Should().Contain("64 KB");
        session.Capture().SameAs(before).Should().BeTrue();
    }

    [Theory]
    [InlineData("duplicate-property.json")]
    [InlineData("trailing-comma.json")]
    public void Duplicate_properties_and_trailing_commas_are_malformed(string file)
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        var before = session.Capture();
        var events = session.Handle(File.ReadAllText(RepoPaths.Fixture("syntax", file)));
        var error = BridgeAssert.Read<ErrorPayload>(events.Single());
        error.Payload.Code.Should().Be(BridgeKinds.MalformedJson);
        error.ReplyTo.Should().BeNull();
        error.Payload.Message.Should().Contain("não");
        session.Capture().SameAs(before).Should().BeTrue();
    }

    [Fact]
    public void Add_component_fixture_places_a_resistor_and_the_reply_validates()
    {
        var session = EditorSession.CreateBlank(new FixedClock());
        var events = session.Handle(File.ReadAllText(RepoPaths.Fixture("valid", "add-component.json")));
        var state = BridgeAssert.Read<StatePatchPayload>(events.Single());
        state.ReplyTo.Should().Be("cmd-add");
        state.Payload.Components.Should().ContainSingle();
        state.Payload.Components![0].Id.Should().Be("R1");
        state.Payload.Components[0].X.Should().Be(100);
        state.Payload.Components[0].Y.Should().Be(80);
        BridgeAssert.MatchesDrawing(session, session.StateChangedEvent());
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
}
