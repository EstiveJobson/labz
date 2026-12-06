using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Labz.Bridge;

/// <summary>JSON settings and envelope writer shared by every outbound message.</summary>
public static class BridgeJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Options for reading inbound text: strict JSON, no comments, no trailing commas, no duplicate keys.</summary>
    public static JsonDocumentOptions StrictDocument { get; } = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    public static string Write<TPayload>(string type, string id, string? replyTo, TPayload payload) =>
        JsonSerializer.Serialize(new Envelope<TPayload>(BridgeContract.Version, type, id, replyTo, payload), Options);

    private sealed record Envelope<TPayload>(int V, string Type, string Id, string? ReplyTo, TPayload Payload);
}

/// <summary>Payload of the <c>pong</c> event.</summary>
public sealed record PongPayload(string CoreVersion, int ContractVersion);

/// <summary>Payload of the <c>error</c> event.</summary>
public sealed record ErrorPayload(string Code, string Message);
