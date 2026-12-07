using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Labz.Assistant.Tests;

// AI-8 (core): every failure becomes a typed status, never an exception; only cancel throws.
public class XaiClientTests
{
    private static readonly AssistantRequest Request = new(
        ModelCatalog.Default,
        [new AssistantMessage("system", "s"), new AssistantMessage("user", "u")],
        "test.v0",
        new JsonObject { ["type"] = "object" });

    /// <summary>A key-shaped value made at run time, so no key-like literal is ever in the repo (AI-1).</summary>
    internal static string FakeKey { get; } = string.Concat("xai", "-", new string('k', 48));

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, AssistantFailure.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, AssistantFailure.Unauthorized)]
    [InlineData(HttpStatusCode.PaymentRequired, AssistantFailure.NoCredits)]
    [InlineData(HttpStatusCode.TooManyRequests, AssistantFailure.RateLimited)]
    [InlineData(HttpStatusCode.GatewayTimeout, AssistantFailure.Timeout)]
    [InlineData(HttpStatusCode.InternalServerError, AssistantFailure.ServiceError)]
    [InlineData(HttpStatusCode.BadRequest, AssistantFailure.ServiceError)]
    public async Task An_http_error_is_a_typed_failure(HttpStatusCode status, AssistantFailure failure)
    {
        using var fake = new FakeXai();
        fake.Status(status);
        using var client = new XaiClient(fake);
        var result = await client.CompleteAsync(FakeKey, Request, CancellationToken.None);
        Assert.Equal(failure, result.Failure);
        Assert.Null(result.Text);
    }

    [Fact]
    public async Task No_key_makes_no_call()
    {
        using var fake = new FakeXai();
        using var client = new XaiClient(fake);
        Assert.Equal(AssistantFailure.NoKey, (await client.CompleteAsync(null, Request, CancellationToken.None)).Failure);
        Assert.Equal(AssistantFailure.NoKey, (await client.CompleteAsync("  ", Request, CancellationToken.None)).Failure);
        Assert.Empty(fake.Requests);
    }

    [Fact]
    public async Task No_network_is_offline()
    {
        using var fake = new FakeXai();
        fake.Throw(new HttpRequestException("Nenhum host conhecido."));
        using var client = new XaiClient(fake);
        Assert.Equal(AssistantFailure.Offline, (await client.CompleteAsync(FakeKey, Request, CancellationToken.None)).Failure);
    }

    [Fact]
    public async Task A_silent_server_times_out()
    {
        using var fake = new FakeXai();
        fake.Hang();
        using var client = new XaiClient(fake, timeout: TimeSpan.FromMilliseconds(200));
        Assert.Equal(AssistantFailure.Timeout, (await client.CompleteAsync(FakeKey, Request, CancellationToken.None)).Failure);
    }

    [Fact]
    public async Task Cancel_throws_instead_of_reporting_a_timeout()
    {
        using var fake = new FakeXai();
        fake.Hang();
        using var client = new XaiClient(fake);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.CompleteAsync(FakeKey, Request, cancel.Token));
    }

    [Fact]
    public async Task The_timeout_is_sixty_seconds_by_default()
    {
        Assert.Equal(TimeSpan.FromSeconds(60), XaiClient.DefaultTimeout);
        Assert.Equal("https://api.x.ai/v1/responses", XaiClient.DefaultEndpoint.ToString());
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_reply_is_the_output_text_and_the_key_goes_only_in_the_header()
    {
        using var fake = new FakeXai();
        fake.Reply("{\"ok\":true}");
        using var client = new XaiClient(fake);
        var result = await client.CompleteAsync(FakeKey, Request, CancellationToken.None);
        Assert.Equal("{\"ok\":true}", result.Text);

        var (authorization, body) = Assert.Single(fake.Requests);
        Assert.Equal("Bearer " + FakeKey, authorization);
        Assert.DoesNotContain(FakeKey, body, StringComparison.Ordinal);

        using var sent = JsonDocument.Parse(body);
        Assert.Equal("grok-4.3", sent.RootElement.GetProperty("model").GetString());
        Assert.False(sent.RootElement.GetProperty("store").GetBoolean());
        var format = sent.RootElement.GetProperty("text").GetProperty("format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        Assert.Equal("test.v0", format.GetProperty("name").GetString());
        Assert.True(format.GetProperty("strict").GetBoolean());
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"output\":[{\"type\":\"reasoning\"}]}")]
    public async Task A_body_without_output_text_is_a_bad_response(string body)
    {
        using var fake = new FakeXai();
        fake.Status(HttpStatusCode.OK, body);
        using var client = new XaiClient(fake);
        Assert.Equal(AssistantFailure.BadResponse, (await client.CompleteAsync(FakeKey, Request, CancellationToken.None)).Failure);
    }

    [Fact]
    public void Default_model_is_grok_4_3_and_grok_4_7_is_offered()
    {
        Assert.Equal("grok-4.3", ModelCatalog.Default);
        Assert.Equal(["grok-4.3", "grok-4.7"], ModelCatalog.Ids);
        Assert.False(ModelCatalog.IsKnown("gpt-x"));
    }
}
