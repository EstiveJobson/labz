using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Labz.Core.Engine;
using Labz.Core.Units;

namespace Labz.Assistant.Tests;

// AI-5 (structure) and D6. The full REF-1 snapshot of the request the bridge sends is in Labz.Bridge.Tests.
public class ExplainAndRetryTests
{
    private static readonly EngineResult[] Results =
    [
        new("R1.P", 0.0592, KnownUnits.Watt, "ohm.P=VI", ["R1.V", "R1.I"]),
        new("R1.I", 0.0198675, KnownUnits.Ampere, "mna.dc", []),
    ];

    [Fact]
    public void The_explain_message_holds_engine_results_with_ids_and_no_layout()
    {
        var project = JsonNode.Parse("""{"name":"p","modules":{"circuits":{"components":[{"id":"R1","layout":{"x":1,"y":2,"rotation":0}}]}}}""")!;
        var message = ExplainRequestBuilder.UserMessage(" Por que o resistor esquenta? ", project, Results, ["atenção"]);
        using var json = JsonDocument.Parse(message);
        var root = json.RootElement;
        Assert.Equal("Por que o resistor esquenta?", root.GetProperty("question").GetString());
        Assert.DoesNotContain("layout", message, StringComparison.Ordinal);
        Assert.NotNull(project["modules"]!["circuits"]!["components"]![0]!["layout"]);

        var results = root.GetProperty("results").EnumerateArray().ToList();
        Assert.Equal(["R1.I", "R1.P"], results.Select(result => result.GetProperty("resultId").GetString()));
        Assert.Equal(0.0198675, results[0].GetProperty("value").GetDouble());
        Assert.Equal("A", results[0].GetProperty("unit").GetString());
        Assert.Equal("19,87 mA", results[0].GetProperty("display").GetString());
        Assert.Equal("mna.dc", results[0].GetProperty("formula").GetString());
        Assert.Equal("atenção", root.GetProperty("warnings")[0].GetString());
    }

    [Fact]
    public void The_question_prompt_forbids_computing_numbers()
    {
        var request = ExplainRequestBuilder.Request("grok-4.3", "{}", "change-proposal.v0", new JsonObject());
        Assert.Equal("system", request.Messages[0].Role);
        Assert.Contains(AssistantPrompts.NeverCompute, request.Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(
            "Never compute numbers. Quote only values from `results`, citing their resultId. If a needed number is missing, ask the app to compute it.",
            AssistantPrompts.NeverCompute);
        Assert.Contains("never compute", AssistantPrompts.Idea("- resistor"), StringComparison.OrdinalIgnoreCase);
    }

    // AI-5 regression: a Windows checkout gives raw string literals CRLF line endings. The prompts, and the
    // request body built from them, must hold "\n" only, so the golden body is the same on every machine.
    [Fact]
    public void Prompts_end_lines_with_lf_whatever_the_source_line_endings()
    {
        Assert.Equal("a\nb\nc\n", AssistantPrompts.Lf("a\r\nb\rc\r\n"));
        Assert.DoesNotContain('\r', AssistantPrompts.Question);
        Assert.DoesNotContain('\r', AssistantPrompts.Idea("- resistor: pins 1, 2\r\n- led: pins A, K"));
        Assert.Contains("engine's warnings.\n" + AssistantPrompts.NeverCompute, AssistantPrompts.Question, StringComparison.Ordinal);

        var body = XaiClient.Body(ExplainRequestBuilder.Request("grok-4.3", "{}", "change-proposal.v0", new JsonObject()));
        Assert.DoesNotContain("\\r\\n", body, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', body);
    }

    [Fact]
    public async Task A_refused_reply_is_retried_once_with_the_reasons()
    {
        using var fake = new FakeXai();
        fake.Reply("ruim").Reply("bom");
        using var client = new XaiClient(fake);
        var result = await ProposalLoop.RunAsync(client, XaiClientTests.FakeKey, Request(), Read, CancellationToken.None);

        Assert.Equal("bom", result.Value);
        Assert.Equal(2, result.Calls);
        using var second = JsonDocument.Parse(fake.Requests[1].Body);
        var input = second.RootElement.GetProperty("input").EnumerateArray().ToList();
        Assert.Equal(["system", "user", "assistant", "user"], input.Select(message => message.GetProperty("role").GetString()));
        Assert.Equal("ruim", input[2].GetProperty("content").GetString());
        Assert.Contains("- O valor está errado.", input[3].GetProperty("content").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_refusals_stop_after_one_retry_with_the_last_reasons()
    {
        using var fake = new FakeXai();
        fake.Reply("ruim").Reply("ruim");
        using var client = new XaiClient(fake);
        var result = await ProposalLoop.RunAsync(client, XaiClientTests.FakeKey, Request(), Read, CancellationToken.None);

        Assert.Null(result.Value);
        Assert.Null(result.Failure);
        Assert.Equal(2, result.Calls);
        Assert.Equal(["O valor está errado."], result.Reasons);
        Assert.Equal(2, fake.Requests.Count);
    }

    [Fact]
    public async Task A_failure_is_not_retried()
    {
        using var fake = new FakeXai();
        fake.Status(HttpStatusCode.TooManyRequests);
        using var client = new XaiClient(fake);
        var result = await ProposalLoop.RunAsync(client, XaiClientTests.FakeKey, Request(), Read, CancellationToken.None);
        Assert.Equal(AssistantFailure.RateLimited, result.Failure);
        Assert.Single(fake.Requests);
    }

    private static AssistantRequest Request() =>
        new("grok-4.3", [new AssistantMessage("system", "s"), new AssistantMessage("user", "ideia")], "x.v0", new JsonObject());

    private static ReadOutcome<string> Read(string text) =>
        text == "bom" ? new ReadOutcome<string>(text, []) : new ReadOutcome<string>(null, ["O valor está errado."]);
}
