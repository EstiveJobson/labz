using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Labz.Assistant.Tests;

/// <summary>
/// A stand-in for the xAI service. It answers from a queue and keeps every request it saw, so tests
/// never touch the network (CI never calls the live API).
/// </summary>
internal sealed class FakeXai : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> replies = new();

    public List<(string? Authorization, string Body)> Requests { get; } = [];

    /// <summary>The token each call got, so a test can see whether the caller cancelled it.</summary>
    public List<CancellationToken> Tokens { get; } = [];

    /// <summary>A Responses API body whose only message holds <paramref name="text"/>.</summary>
    public static string ResponseBody(string text) => new JsonObject
    {
        ["id"] = "resp_test",
        ["object"] = "response",
        ["status"] = "completed",
        ["output"] = new JsonArray
        {
            new JsonObject { ["type"] = "reasoning", ["summary"] = new JsonArray() },
            new JsonObject
            {
                ["type"] = "message",
                ["role"] = "assistant",
                ["content"] = new JsonArray { new JsonObject { ["type"] = "output_text", ["text"] = text } },
            },
        },
    }.ToJsonString();

    public FakeXai Reply(string text) => Status(HttpStatusCode.OK, ResponseBody(text));

    /// <summary>Answers with text made from the request, such as a server that echoes the key it was sent.</summary>
    public FakeXai ReplyFrom(Func<HttpRequestMessage, string> text)
    {
        replies.Enqueue((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(ResponseBody(text(request)), Encoding.UTF8, "application/json"),
        }));
        return this;
    }

    public FakeXai Status(HttpStatusCode status, string body = "{\"error\":\"x\"}")
    {
        replies.Enqueue((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") }));
        return this;
    }

    public FakeXai Throw(Exception exception)
    {
        replies.Enqueue((_, _) => Task.FromException<HttpResponseMessage>(exception));
        return this;
    }

    /// <summary>Waits until the request is cancelled, like a server that never answers.</summary>
    public FakeXai Hang()
    {
        replies.Enqueue(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException("unreachable");
        });
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request.Headers.Authorization?.ToString(), body));
        Tokens.Add(cancellationToken);
        if (!replies.TryDequeue(out var reply))
        {
            throw new InvalidOperationException("FakeXai has no reply queued.");
        }

        return await reply(request, cancellationToken);
    }
}
