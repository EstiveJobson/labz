using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Labz.Bridge.Tests;

public class BridgeContractTests
{
    private static readonly JsonObject Expected =
        JsonNode.Parse(File.ReadAllText(RepoPaths.Fixtures("invalid", "expected.json")))!.AsObject();

    public static TheoryData<string> InvalidFixtures()
    {
        var data = new TheoryData<string>();
        foreach (var name in Expected.Select(entry => entry.Key).Order(StringComparer.Ordinal))
        {
            data.Add(name);
        }

        return data;
    }

    [Fact]
    public void Embedded_schema_matches_the_repo_file()
    {
        var repo = File.ReadAllText(Path.Combine(RepoPaths.Root, "schemas", "bridge.v1.json"));
        Assert.Equal(Normalize(repo), Normalize(BridgeSchema.Text));
    }

    [Fact]
    public void Limits_match_the_file_shared_with_the_web()
    {
        using var limits = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "schemas", "bridge.limits.json")));
        Assert.Equal(BridgeContract.MaxMessageBytes, limits.RootElement.GetProperty("maxMessageBytes").GetInt32());
        Assert.Equal(BridgeContract.MaxIdLength, limits.RootElement.GetProperty("maxIdLength").GetInt32());

        using var schema = JsonDocument.Parse(BridgeSchema.Text);
        var messageId = schema.RootElement.GetProperty("$defs").GetProperty("messageId");
        Assert.Equal(BridgeContract.MaxIdLength, messageId.GetProperty("maxLength").GetInt32());
    }

    [Fact]
    public void Typed_value_limits_match_the_schema()
    {
        using var schema = JsonDocument.Parse(BridgeSchema.Text);
        var defs = schema.RootElement.GetProperty("$defs");
        int Limit(string command, params string[] path)
        {
            var node = defs.GetProperty(command).GetProperty("properties").GetProperty("payload").GetProperty("properties");
            foreach (var step in path[..^1])
            {
                node = node.GetProperty(step).GetProperty("properties");
            }

            return node.GetProperty(path[^1]).GetProperty("maxLength").GetInt32();
        }

        Assert.Equal(BridgeContract.MaxTypedText, Limit("setParam", "text"));
        Assert.Equal(BridgeContract.MaxTypedText, Limit("setUsage", "text"));
        foreach (var setting in new[] { "start", "stop", "step", "fStart", "fStop", "pointsPerDecade" })
        {
            Assert.Equal(BridgeContract.MaxSettingText, Limit("requestSimulation", "settings", setting));
        }
    }

    // PR15-P3-9: a 5000-digit value got "A mensagem não segue o contrato da interface.".
    [Theory]
    [InlineData("""{"v":1,"type":"setParam","id":"w1","payload":{"componentId":"R1","name":"resistance","text":"DIGITS"}}""")]
    [InlineData("""{"v":1,"type":"setUsage","id":"w1","payload":{"target":"LOAD","text":"DIGITS"}}""")]
    [InlineData("""{"v":1,"type":"requestSimulation","id":"w1","payload":{"analysis":"dc","settings":{"source":"BAT1","stop":"DIGITS"}}}""")]
    public void A_typed_value_that_is_too_long_says_so(string template)
    {
        Assert.False(BridgeReader.TryRead(template.Replace("DIGITS", new string('9', 5000), StringComparison.Ordinal), out _, out var rejection));
        Assert.Equal(ErrorCodes.SchemaInvalid, rejection!.Code);
        Assert.Equal("O valor é longo demais.", rejection.Message);
        Assert.Equal("w1", rejection.ReplyTo);

        // At the limit it is read, and the core judges the value itself.
        var limit = template.Contains("settings", StringComparison.Ordinal) ? BridgeContract.MaxSettingText : BridgeContract.MaxTypedText;
        Assert.True(BridgeReader.TryRead(template.Replace("DIGITS", new string('9', limit), StringComparison.Ordinal), out _, out _));
    }

    [Fact]
    public void Known_types_match_the_schema()
    {
        using var schema = JsonDocument.Parse(BridgeSchema.Text);
        var types = schema.RootElement.GetProperty("$defs").EnumerateObject()
            .Where(def => def.Value.TryGetProperty("properties", out var properties)
                && properties.TryGetProperty("type", out var type)
                && type.ValueKind == JsonValueKind.Object
                && type.TryGetProperty("const", out _))
            .Select(def => def.Value.GetProperty("properties").GetProperty("type").GetProperty("const").GetString()!)
            .Order(StringComparer.Ordinal);

        Assert.Equal(BridgeContract.AllTypes.Order(StringComparer.Ordinal), types);
    }

    [Fact]
    public void Error_codes_match_the_schema()
    {
        using var schema = JsonDocument.Parse(BridgeSchema.Text);
        var codes = schema.RootElement.GetProperty("$defs").GetProperty("error").GetProperty("properties")
            .GetProperty("payload").GetProperty("properties").GetProperty("code").GetProperty("enum")
            .EnumerateArray().Select(code => code.GetString()!);

        Assert.Equal(ErrorCodes.All, codes);
    }

    [Fact]
    public void Every_message_type_has_a_valid_fixture_that_matches_the_schema()
    {
        var files = Directory.GetFiles(RepoPaths.Fixtures("valid"), "*.json");
        Assert.NotEmpty(files);

        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.True(BridgeSchema.IsValid(text), $"{Path.GetFileName(file)} should match the schema.");
            covered.Add(JsonNode.Parse(text)!["type"]!.GetValue<string>());
        }

        Assert.Equal(BridgeContract.AllTypes.Order(StringComparer.Ordinal), covered.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_invalid_fixture_has_exactly_one_expectation()
    {
        var files = Directory.GetFiles(RepoPaths.Fixtures("invalid"))
            .Select(Path.GetFileName)
            .Where(name => name != "expected.json")
            .Order(StringComparer.Ordinal);

        Assert.Equal(Expected.Select(entry => entry.Key).Order(StringComparer.Ordinal), files);
        Assert.Contains(Expected, entry => entry.Value!["code"]!.GetValue<string>() == ErrorCodes.InvalidAction);
        foreach (var code in ErrorCodes.All)
        {
            Assert.Contains(Expected, entry => entry.Value!["code"]!.GetValue<string>() == code);
        }
    }

    // BRG-1: every message type beyond the R1 health pair has at least one invalid fixture of its own type.
    [Fact]
    public void Every_message_type_has_an_invalid_fixture()
    {
        var typed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(RepoPaths.Fixtures("invalid"), "*.json"))
        {
            if (Path.GetFileName(file) == "expected.json")
            {
                continue;
            }

            try
            {
                // JsonDocument tolerates duplicate keys, which some fixtures use on purpose.
                using var message = JsonDocument.Parse(File.ReadAllText(file));
                if (message.RootElement.ValueKind == JsonValueKind.Object
                    && message.RootElement.TryGetProperty("type", out var type)
                    && type.ValueKind == JsonValueKind.String)
                {
                    typed.Add(type.GetString()!);
                }
            }
            catch (JsonException)
            {
                // Malformed fixtures have no type to count.
            }
        }

        var missing = BridgeContract.AllTypes.Where(type => !typed.Contains(type)).ToList();
        Assert.True(missing.Count == 0, "No invalid fixture for: " + string.Join(", ", missing));
    }

    // FND-3: every invalid fixture is refused with its code and a pt-BR message, with no state change and no crash.
    [Theory]
    [MemberData(nameof(InvalidFixtures))]
    public void Invalid_fixture_is_rejected_without_changing_state(string fixture)
    {
        var expectation = Expected[fixture]!;
        var dispatcher = new BridgeDispatcher();
        var before = dispatcher.Session.Revision;

        var replies = dispatcher.Handle(File.ReadAllText(RepoPaths.Fixtures("invalid", fixture)));

        var reply = Assert.Single(replies);
        var error = BridgeAssert.Event(reply, MessageTypes.Error);
        Assert.Equal(expectation["code"]!.GetValue<string>(), error["payload"]!["code"]!.GetValue<string>());
        Assert.Equal(expectation["replyTo"]?.GetValue<string>(), error["replyTo"]?.GetValue<string>());
        Assert.Equal(expectation["message"]!.GetValue<string>(), error["payload"]!["message"]!.GetValue<string>());
        Assert.Equal(before, dispatcher.Session.Revision);
    }

    [Theory]
    [MemberData(nameof(InvalidFixtures))]
    public void Invalid_fixture_schema_expectation_holds(string fixture)
    {
        var failsSchema = Expected[fixture]!["failsSchema"]!.GetValue<bool>();
        var text = File.ReadAllText(RepoPaths.Fixtures("invalid", fixture));
        if (failsSchema)
        {
            Assert.False(BridgeSchema.IsValid(text));
        }
    }

    [Fact]
    public void Ping_is_answered_with_pong_and_the_versions()
    {
        var dispatcher = new BridgeDispatcher();
        var ping = File.ReadAllText(RepoPaths.Fixtures("valid", "ping.json"));

        var reply = Assert.Single(dispatcher.Handle(ping));

        var pong = BridgeAssert.Event(reply, MessageTypes.Pong);
        Assert.Equal("web-1", pong["replyTo"]!.GetValue<string>());
        Assert.Equal(Labz.Core.CoreInfo.Version, pong["payload"]!["coreVersion"]!.GetValue<string>());
        Assert.Equal(1, pong["payload"]!["contractVersion"]!.GetValue<int>());
        Assert.Equal(0, dispatcher.Session.Revision);
    }

    [Fact]
    public void A_version_written_as_one_point_zero_is_accepted()
    {
        var reply = Assert.Single(new BridgeDispatcher().Handle("""{ "v": 1.0, "type": "ping", "id": "a", "payload": {} }"""));
        BridgeAssert.Event(reply, MessageTypes.Pong);
    }

    // FND-7 (CI part): a message over the size cap is refused before it is parsed.
    [Fact]
    public void A_message_at_the_size_cap_is_accepted_and_one_byte_more_is_refused()
    {
        var atCap = PaddedPing(BridgeContract.MaxMessageBytes);
        Assert.Equal(BridgeContract.MaxMessageBytes, Encoding.UTF8.GetByteCount(atCap));
        BridgeAssert.Event(Assert.Single(new BridgeDispatcher().Handle(atCap)), MessageTypes.Pong);

        var dispatcher = new BridgeDispatcher();
        var overCap = PaddedPing(BridgeContract.MaxMessageBytes + 1);
        var error = BridgeAssert.Event(Assert.Single(dispatcher.Handle(overCap)), MessageTypes.Error);
        Assert.Equal(ErrorCodes.MalformedJson, error["payload"]!["code"]!.GetValue<string>());
        Assert.Equal("A mensagem não pode passar de 64 KiB.", error["payload"]!["message"]!.GetValue<string>());
        Assert.Null(error["replyTo"]);
        Assert.Equal(0, dispatcher.Session.Revision);
    }

    [Fact]
    public void Multibyte_text_is_measured_in_utf8_bytes()
    {
        // "é" is two bytes in UTF-8, so this string is under the cap in chars but over it in bytes.
        var text = "\"" + new string('é', (BridgeContract.MaxMessageBytes / 2) + 1) + "\"";
        Assert.True(text.Length < BridgeContract.MaxMessageBytes);
        var error = BridgeAssert.Event(Assert.Single(new BridgeDispatcher().Handle(text)), MessageTypes.Error);
        Assert.Equal("A mensagem não pode passar de 64 KiB.", error["payload"]!["message"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_input_is_malformed(string? text)
    {
        var error = BridgeAssert.Event(Assert.Single(new BridgeDispatcher().Handle(text)), MessageTypes.Error);
        Assert.Equal(ErrorCodes.MalformedJson, error["payload"]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void An_unexpected_exception_becomes_an_error_event()
    {
        var dispatcher = new BridgeDispatcher(new BridgeOptions { FaultInjection = (_, _, _) => throw new InvalidOperationException("boom") });

        var reply = Assert.Single(dispatcher.Handle("""{ "v": 1, "type": "ping", "id": "web-9", "payload": {} }"""));

        var error = BridgeAssert.Event(reply, MessageTypes.Error);
        Assert.Equal(ErrorCodes.InvalidAction, error["payload"]!["code"]!.GetValue<string>());
        Assert.Equal("web-9", error["replyTo"]!.GetValue<string>());
        Assert.Equal("Não foi possível executar a ação.", error["payload"]!["message"]!.GetValue<string>());
        Assert.DoesNotContain("boom", reply, StringComparison.Ordinal);
        Assert.Equal(0, dispatcher.Session.Revision);
    }

    [Fact]
    public void Outbound_ids_are_unique()
    {
        var dispatcher = new BridgeDispatcher();
        var ids = Enumerable.Range(0, 5)
            .Select(_ => JsonNode.Parse(dispatcher.Handle("""{ "v": 1, "type": "ping", "id": "p", "payload": {} }""")[0])!["id"]!.GetValue<string>())
            .ToList();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
    }

    private static string PaddedPing(int bytes)
    {
        const string Head = """{ "v": 1, "type": "ping", "id": "big", "payload": {} """;
        const string Tail = "}";
        return Head + new string(' ', bytes - Head.Length - Tail.Length) + Tail;
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
}

internal static class BridgeAssert
{
    /// <summary>Asserts the reply matches the contract and has the given type.</summary>
    public static JsonNode Event(string reply, string type)
    {
        Assert.True(BridgeSchema.IsValid(reply), $"Reply does not match the schema: {reply}");
        var node = JsonNode.Parse(reply)!;
        Assert.Equal(type, node["type"]!.GetValue<string>());
        Assert.Equal(1, node["v"]!.GetValue<int>());
        return node;
    }
}
