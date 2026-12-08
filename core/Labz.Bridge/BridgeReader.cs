using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Labz.Bridge;

/// <summary>A command that passed every contract check.</summary>
public sealed record BridgeCommand(string Type, string Id, JsonElement Payload);

/// <summary>Why an inbound message was refused, in the shape of the <c>error</c> event.</summary>
public sealed record BridgeRejection(string Code, string Message, string? ReplyTo);

/// <summary>
/// Checks inbound text against the contract, in order: size cap, strict JSON, object root,
/// version, known type, schema, and command direction.
/// </summary>
public static class BridgeReader
{
    public static bool TryRead(string? text, out BridgeCommand? command, out BridgeRejection? rejection)
    {
        command = null;
        rejection = null;
        text ??= string.Empty;

        if (text.Length > BridgeContract.MaxMessageBytes
            || Encoding.UTF8.GetByteCount(text) > BridgeContract.MaxMessageBytes)
        {
            rejection = new BridgeRejection(ErrorCodes.MalformedJson, Strings.MessageTooLarge, null);
            return false;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, BridgeJson.StrictDocument);
        }
        catch (JsonException)
        {
            rejection = new BridgeRejection(ErrorCodes.MalformedJson, Strings.MalformedJson, null);
            return false;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                rejection = new BridgeRejection(ErrorCodes.SchemaInvalid, Strings.SchemaInvalid, null);
                return false;
            }

            var replyTo = ReadId(root);
            if (root.TryGetProperty("v", out var version) && !IsVersionOne(version))
            {
                var message = version.ValueKind == JsonValueKind.Number
                    ? Strings.WrongVersion(version.GetRawText())
                    : Strings.WrongVersionType;
                rejection = new BridgeRejection(ErrorCodes.WrongVersion, message, replyTo);
                return false;
            }

            if (root.TryGetProperty("type", out var typeElement)
                && typeElement.ValueKind == JsonValueKind.String
                && typeElement.GetString() is { Length: > 0 } declared
                && !BridgeContract.IsKnown(declared))
            {
                rejection = new BridgeRejection(ErrorCodes.UnknownType, Strings.UnknownType(Shorten(declared)), replyTo);
                return false;
            }

            // PR15-P3-9: a typed value over its limit says so, before the generic contract message.
            if (TypedValueTooLong(root))
            {
                rejection = new BridgeRejection(ErrorCodes.SchemaInvalid, Strings.ValueTooLong, replyTo);
                return false;
            }

            if (!BridgeSchema.IsValid(root))
            {
                rejection = new BridgeRejection(ErrorCodes.SchemaInvalid, Strings.SchemaInvalid, replyTo);
                return false;
            }

            var type = root.GetProperty("type").GetString()!;
            var id = root.GetProperty("id").GetString()!;
            if (!BridgeContract.IsCommand(type))
            {
                rejection = new BridgeRejection(ErrorCodes.InvalidAction, Strings.InboundEvent(type), id);
                return false;
            }

            command = new BridgeCommand(type, id, root.GetProperty("payload").Clone());
            return true;
        }
    }

    /// <summary>True when a value the person typed (a parameter, a usage, a simulation setting) is longer than the schema allows.</summary>
    private static bool TypedValueTooLong(JsonElement root)
    {
        if (!root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String
            || !root.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        switch (type.GetString())
        {
            case MessageTypes.SetParam or MessageTypes.SetUsage:
                return payload.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String
                    && text.GetString()!.Length > BridgeContract.MaxTypedText;
            case MessageTypes.RequestSimulation:
                return payload.TryGetProperty("settings", out var settings) && settings.ValueKind == JsonValueKind.Object
                    && settings.EnumerateObject().Any(setting => setting.Name is not ("source" or "output")
                        && setting.Value.ValueKind == JsonValueKind.String && setting.Value.GetString()!.Length > BridgeContract.MaxSettingText);
            default:
                return false;
        }
    }

    private static string? ReadId(JsonElement root)
    {
        if (!root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = id.GetString();
        return string.IsNullOrEmpty(text) || text.Length > BridgeContract.MaxIdLength ? null : text;
    }

    private static bool IsVersionOne(JsonElement version) =>
        version.ValueKind == JsonValueKind.Number
        && version.TryGetDouble(out var value)
        && value == BridgeContract.Version;

    // Keep echoed input short so an error event never grows with the bad message.
    private static string Shorten(string value) =>
        value.Length <= 40 ? value : string.Create(CultureInfo.InvariantCulture, $"{value[..40]}…");
}
