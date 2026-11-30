namespace Labz.Bridge;

/// <summary>Message names from schemas/bridge.v1.json. Keep this list in step with the schema.</summary>
public static class BridgeKinds
{
    public const string MalformedJson = "malformed_json";

    public const string UnknownType = "unknown_type";

    public const string WrongVersion = "wrong_version";

    public const string SchemaInvalid = "schema_invalid";

    public const string InvalidAction = "invalid_action";

    public static readonly string[] Commands =
    [
        "addComponent",
        "moveComponent",
        "deleteComponent",
        "connectPins",
        "deleteWire",
        "requestSolve",
    ];

    public static readonly string[] Events =
    [
        "stateChanged",
        "statePatch",
        "solveResult",
        "error",
    ];

    public static IReadOnlyList<string> All { get; } = Commands.Concat(Events).ToArray();

    public static bool IsCommand(string type) =>
        Commands.Contains(type, StringComparer.Ordinal);

    public static bool IsKnown(string type) =>
        All.Contains(type, StringComparer.Ordinal);
}
