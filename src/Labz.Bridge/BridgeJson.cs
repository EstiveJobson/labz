using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Labz.Bridge;

public static class BridgeJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    public static string Write<T>(BridgeEnvelope<T> envelope) =>
        JsonSerializer.Serialize(envelope, Options);

    private static JsonSerializerOptions Create()
    {
        return new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
    }
}

public sealed class BridgeEnvelope<T>
{
    public int V { get; init; } = 1;

    public required string Type { get; init; }

    public required string Id { get; init; }

    public string? ReplyTo { get; init; }

    public required T Payload { get; init; }
}
