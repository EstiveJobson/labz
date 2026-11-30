using System.Globalization;
using System.Resources;

namespace Labz.Bridge;

internal static class Strings
{
    private static readonly ResourceManager ResourceManager = new(
        "Labz.Bridge.Strings",
        typeof(Strings).Assembly);

    public static string BlankName => Get(nameof(BlankName));

    public static string MalformedJson => Get(nameof(MalformedJson));

    public static string UnknownType(string type) => Format(nameof(UnknownType), type);

    public static string WrongVersion(string version) => Format(nameof(WrongVersion), version);

    public static string WrongVersionType => Get(nameof(WrongVersionType));

    public static string SchemaInvalid => Get(nameof(SchemaInvalid));

    public static string UnknownWire(string wireId) => Format(nameof(UnknownWire), wireId);

    public static string InboundEvent(string type) => Format(nameof(InboundEvent), type);

    public static string ActionFailed => Get(nameof(ActionFailed));

    public static string MessageTooLarge => Get(nameof(MessageTooLarge));

    public static string CoordinateInvalid => Get(nameof(CoordinateInvalid));

    public static string UnknownComponent(string componentId) => Format(nameof(UnknownComponent), componentId);

    public static string UnknownPin(string componentId, string pin) => Format(nameof(UnknownPin), componentId, pin);

    public static string StressName => Get(nameof(StressName));

    private static string Get(string name)
    {
        return ResourceManager.GetString(name, CultureInfo.CurrentUICulture)
            ?? ResourceManager.GetString(name, CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException($"Missing bridge string '{name}'.");
    }

    private static string Format(string name, params object[] args) =>
        string.Format(CultureInfo.CurrentUICulture, Get(name), args);
}
