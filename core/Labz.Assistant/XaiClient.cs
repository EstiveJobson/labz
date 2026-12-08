using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Labz.Assistant;

/// <summary>Why a call to Grok gave no reply. Each maps to a pt-BR status in the Assistente panel (AI-8).</summary>
public enum AssistantFailure
{
    /// <summary>No key in Configurações and no <c>XAI_API_KEY</c>. No call is made.</summary>
    NoKey,

    /// <summary>No network: DNS, connection or TLS failed.</summary>
    Offline,

    /// <summary>HTTP 401 or 403: the key is wrong, revoked or not allowed.</summary>
    Unauthorized,

    /// <summary>HTTP 402: no credits.</summary>
    NoCredits,

    /// <summary>HTTP 429: too many requests.</summary>
    RateLimited,

    /// <summary>No answer within the timeout (60 s, old SPEC §7.5).</summary>
    Timeout,

    /// <summary>Any other HTTP error, such as 400, 404 or 5xx.</summary>
    ServiceError,

    /// <summary>HTTP 200 whose body has no output text.</summary>
    BadResponse,
}

/// <summary>One message of a request. Roles are <c>system</c>, <c>user</c> and <c>assistant</c>.</summary>
public sealed record AssistantMessage(string Role, string Content);

/// <summary>
/// A request to Grok: the model, the messages and the JSON schema the reply must follow
/// (structured output). <see cref="SchemaName"/> names the format, as <c>circuit-proposal.v0</c>.
/// </summary>
public sealed record AssistantRequest(string Model, IReadOnlyList<AssistantMessage> Messages, string SchemaName, JsonObject Schema);

/// <summary>The output text of a reply, or why there is none.</summary>
public sealed record AssistantCallResult(string? Text, AssistantFailure? Failure)
{
    public bool Succeeded => Failure is null;

    public static AssistantCallResult Failed(AssistantFailure failure) => new(null, failure);
}

/// <summary>
/// The xAI client. It calls the Responses API (<c>POST https://api.x.ai/v1/responses</c>, the interface
/// xAI documents as primary) with <c>store: false</c> and a strict JSON-schema format. It lives in the
/// core and is the only code that talks to xAI; the web never does (BRG-6). The key is only ever placed
/// in the Authorization header: it is not logged, stored or returned. Tests pass a fake handler, so CI
/// never calls the live API.
/// </summary>
public sealed class XaiClient : IDisposable
{
    public static Uri DefaultEndpoint { get; } = new("https://api.x.ai/v1/responses");

    public static TimeSpan DefaultTimeout { get; } = TimeSpan.FromSeconds(60);

    // Indented with "\n" on every platform, and readable UTF-8, so the AI-5 golden file is stable and reviewable.
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly HttpClient http;
    private readonly Uri endpoint;
    private readonly TimeSpan timeout;

    public XaiClient(HttpMessageHandler handler, Uri? endpoint = null, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        this.endpoint = endpoint ?? DefaultEndpoint;
        this.timeout = timeout ?? DefaultTimeout;
    }

    /// <summary>
    /// The exact JSON body sent for <paramref name="request"/>. It never contains the key; the AI-5
    /// snapshot test compares it with a committed file.
    /// </summary>
    public static string Body(AssistantRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = new JsonArray();
        foreach (var message in request.Messages)
        {
            input.Add(new JsonObject { ["role"] = message.Role, ["content"] = message.Content });
        }

        var body = new JsonObject
        {
            ["model"] = request.Model,
            ["input"] = input,
            ["store"] = false,
            ["text"] = new JsonObject
            {
                ["format"] = new JsonObject
                {
                    ["type"] = "json_schema",
                    ["name"] = request.SchemaName,
                    ["schema"] = request.Schema.DeepClone(),
                    ["strict"] = true,
                },
            },
        };
        return body.ToJsonString(WriteOptions);
    }

    /// <summary>
    /// Sends the request. A failure is returned, not thrown; only <paramref name="cancellation"/> throws
    /// (<see cref="OperationCanceledException"/>), so a cancel stops the call within the network's time.
    /// </summary>
    public async Task<AssistantCallResult> CompleteAsync(string? apiKey, AssistantRequest request, CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return AssistantCallResult.Failed(AssistantFailure.NoKey);
        }

        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timer.CancelAfter(timeout);
        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(Body(request), Encoding.UTF8, "application/json"),
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await http.SendAsync(message, HttpCompletionOption.ResponseContentRead, timer.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return AssistantCallResult.Failed(FailureFor(response.StatusCode));
            }

            var text = await response.Content.ReadAsStringAsync(timer.Token).ConfigureAwait(false);
            var output = OutputText(text);
            return output is null ? AssistantCallResult.Failed(AssistantFailure.BadResponse) : new AssistantCallResult(output, null);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return AssistantCallResult.Failed(AssistantFailure.Timeout);
        }
        catch (HttpRequestException)
        {
            return AssistantCallResult.Failed(AssistantFailure.Offline);
        }
    }

    public static AssistantFailure FailureFor(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AssistantFailure.Unauthorized,
        HttpStatusCode.PaymentRequired => AssistantFailure.NoCredits,
        HttpStatusCode.TooManyRequests => AssistantFailure.RateLimited,
        HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => AssistantFailure.Timeout,
        _ => AssistantFailure.ServiceError,
    };

    /// <summary>
    /// The text of a Responses API body: every <c>output_text</c> part of every <c>message</c> item of
    /// <c>output</c>, in order. Reasoning items are skipped. Null when there is none or the body is not JSON.
    /// </summary>
    internal static string? OutputText(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("output", out var output) || output.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var text = new StringBuilder();
            foreach (var item in output.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("type", out var type) || type.GetString() != "message"
                    || !item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var part in content.EnumerateArray())
                {
                    if (part.ValueKind == JsonValueKind.Object
                        && part.TryGetProperty("type", out var partType) && partType.GetString() == "output_text"
                        && part.TryGetProperty("text", out var partText) && partText.ValueKind == JsonValueKind.String)
                    {
                        text.Append(partText.GetString());
                    }
                }
            }

            return text.Length == 0 ? null : text.ToString();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void Dispose() => http.Dispose();
}
