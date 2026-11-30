using System.Text;
using System.Text.Json;

namespace Labz.Bridge;

public static class BridgeReader
{
    public const int MaxMessageBytes = 64 * 1024;

    public const int MaxIdLength = 64;

    public const double MaxAbsCoordinate = 100000;

    public static bool TryRead(string json, out BridgeCommand? command, out string? errorJson)
    {
        command = null;
        errorJson = null;

        if (json.Length > MaxMessageBytes || Encoding.UTF8.GetByteCount(json) > MaxMessageBytes)
        {
            errorJson = EditorSession.ErrorEvent(null, BridgeKinds.MalformedJson, Strings.MessageTooLarge);
            return false;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                AllowDuplicateProperties = false,
            });
        }
        catch (JsonException)
        {
            errorJson = EditorSession.ErrorEvent(null, BridgeKinds.MalformedJson, Strings.MalformedJson);
            return false;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errorJson = EditorSession.ErrorEvent(null, BridgeKinds.SchemaInvalid, Strings.SchemaInvalid);
                return false;
            }

            var replyTo = ReadId(root);
            if (root.TryGetProperty("v", out var version) && !IsVersionOne(version))
            {
                var message = version.ValueKind == JsonValueKind.Number
                    ? Strings.WrongVersion(VersionText(version))
                    : Strings.WrongVersionType;
                errorJson = EditorSession.ErrorEvent(replyTo, BridgeKinds.WrongVersion, message);
                return false;
            }

            if (HasUnusableCoordinate(root))
            {
                errorJson = EditorSession.ErrorEvent(replyTo, BridgeKinds.SchemaInvalid, Strings.CoordinateInvalid);
                return false;
            }

            if (root.TryGetProperty("type", out var typeElement)
                && typeElement.ValueKind == JsonValueKind.String
                && typeElement.GetString() is { Length: > 0 } declared
                && !BridgeKinds.IsKnown(declared))
            {
                errorJson = EditorSession.ErrorEvent(replyTo, BridgeKinds.UnknownType, Strings.UnknownType(declared));
                return false;
            }

            if (!BridgeSchema.IsValid(json))
            {
                errorJson = EditorSession.ErrorEvent(replyTo, BridgeKinds.SchemaInvalid, Strings.SchemaInvalid);
                return false;
            }

            var type = root.GetProperty("type").GetString() ?? string.Empty;
            var id = root.GetProperty("id").GetString() ?? string.Empty;
            if (!BridgeKinds.IsCommand(type))
            {
                errorJson = EditorSession.ErrorEvent(id, BridgeKinds.InvalidAction, Strings.InboundEvent(type));
                return false;
            }

            command = ReadCommand(type, id, root.GetProperty("payload"));
            return true;
        }
    }

    private static BridgeCommand ReadCommand(string type, string id, JsonElement payload) => type switch
    {
        "addComponent" => ReadAdd(id, payload),
        "moveComponent" => ReadMove(id, payload),
        "deleteComponent" => ReadDelete(id, payload),
        "connectPins" => ReadConnect(id, payload),
        "deleteWire" => ReadDeleteWire(id, payload),
        "requestSolve" => new RequestSolveCommand(id),
        _ => throw new InvalidOperationException($"Unhandled bridge command '{type}'."),
    };

    private static AddComponentCommand ReadAdd(string id, JsonElement payload)
    {
        var body = payload.Deserialize<AddBody>(BridgeJson.Options)
            ?? throw new InvalidOperationException("addComponent payload did not deserialize.");
        return new AddComponentCommand(id, body.ComponentType, body.X, body.Y);
    }

    private static MoveComponentCommand ReadMove(string id, JsonElement payload)
    {
        var body = payload.Deserialize<MoveBody>(BridgeJson.Options)
            ?? throw new InvalidOperationException("moveComponent payload did not deserialize.");
        return new MoveComponentCommand(id, body.ComponentId, body.X, body.Y);
    }

    private static DeleteComponentCommand ReadDelete(string id, JsonElement payload)
    {
        var body = payload.Deserialize<DeleteBody>(BridgeJson.Options)
            ?? throw new InvalidOperationException("deleteComponent payload did not deserialize.");
        return new DeleteComponentCommand(id, body.ComponentId);
    }

    private static ConnectPinsCommand ReadConnect(string id, JsonElement payload)
    {
        var body = payload.Deserialize<ConnectBody>(BridgeJson.Options)
            ?? throw new InvalidOperationException("connectPins payload did not deserialize.");
        return new ConnectPinsCommand(id, body.From.ComponentId, body.From.Pin, body.To.ComponentId, body.To.Pin);
    }

    private static DeleteWireCommand ReadDeleteWire(string id, JsonElement payload)
    {
        var body = payload.Deserialize<DeleteWireBody>(BridgeJson.Options)
            ?? throw new InvalidOperationException("deleteWire payload did not deserialize.");
        return new DeleteWireCommand(id, body.WireId);
    }

    private static string? ReadId(JsonElement root)
    {
        if (!root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = id.GetString();
        if (string.IsNullOrEmpty(text) || text.Length > MaxIdLength)
        {
            return null;
        }

        return text;
    }

    public static string? TryReadReplyId(string json)
    {
        try
        {
            if (json.Length > MaxMessageBytes || Encoding.UTF8.GetByteCount(json) > MaxMessageBytes)
            {
                return null;
            }

            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? ReadId(document.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool HasUnusableCoordinate(JsonElement root)
    {
        if (!root.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (!payload.TryGetProperty("x", out var x) || !payload.TryGetProperty("y", out var y))
        {
            return false;
        }

        if (x.ValueKind != JsonValueKind.Number || y.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        return !IsUsableCoordinate(x.GetDouble()) || !IsUsableCoordinate(y.GetDouble());
    }

    private static bool IsUsableCoordinate(double value) =>
        double.IsFinite(value) && Math.Abs(value) <= MaxAbsCoordinate;

    private static bool IsVersionOne(JsonElement version)
    {
        if (version.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        if (version.TryGetInt32(out var integer))
        {
            return integer == 1;
        }

        return version.TryGetDouble(out var number) && number == 1d;
    }

    private static string VersionText(JsonElement version) => version.ValueKind switch
    {
        JsonValueKind.String => version.GetString() ?? string.Empty,
        JsonValueKind.Number => version.GetRawText(),
        _ => version.ValueKind.ToString(),
    };

    private sealed class AddBody
    {
        public string ComponentType { get; set; } = string.Empty;

        public double X { get; set; }

        public double Y { get; set; }
    }

    private sealed class MoveBody
    {
        public string ComponentId { get; set; } = string.Empty;

        public double X { get; set; }

        public double Y { get; set; }
    }

    private sealed class DeleteBody
    {
        public string ComponentId { get; set; } = string.Empty;
    }

    private sealed class ConnectBody
    {
        public PinBody From { get; set; } = new();

        public PinBody To { get; set; } = new();
    }

    private sealed class PinBody
    {
        public string ComponentId { get; set; } = string.Empty;

        public string Pin { get; set; } = string.Empty;
    }

    private sealed class DeleteWireBody
    {
        public string WireId { get; set; } = string.Empty;
    }
}
