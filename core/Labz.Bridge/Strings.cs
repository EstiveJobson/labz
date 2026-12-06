using System.Globalization;
using System.Resources;

namespace Labz.Bridge;

/// <summary>User-facing pt-BR messages of the bridge, read from Strings.resx.</summary>
internal static class Strings
{
    private static readonly ResourceManager Resources = new("Labz.Bridge.Strings", typeof(Strings).Assembly);

    public static string MalformedJson => Get(nameof(MalformedJson));

    public static string MessageTooLarge => Get(nameof(MessageTooLarge));

    public static string WrongVersionType => Get(nameof(WrongVersionType));

    public static string SchemaInvalid => Get(nameof(SchemaInvalid));

    public static string ActionFailed => Get(nameof(ActionFailed));

    public static string UntitledProject => Get(nameof(UntitledProject));

    public static string StatusSaved => Get(nameof(StatusSaved));

    public static string StatusUnsaved => Get(nameof(StatusUnsaved));

    public static string StatusSaveFailed => Get(nameof(StatusSaveFailed));

    public static string StatusNeverSaved => Get(nameof(StatusNeverSaved));

    public static string UsageLoadLabel => Get(nameof(UsageLoadLabel));

    public static string AutosaveEvery(int minutes) => Format(nameof(AutosaveEvery), minutes);

    public static string UsagePanelLabel(string panelId) => Format(nameof(UsagePanelLabel), panelId);

    public static string TestSchematicName(int count) => Format(nameof(TestSchematicName), count);

    public static string UnknownType(string type) => Format(nameof(UnknownType), type);

    public static string WrongVersion(string version) => Format(nameof(WrongVersion), version);

    public static string InboundEvent(string type) => Format(nameof(InboundEvent), type);

    private static string Get(string name) =>
        Resources.GetString(name, CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException($"Missing string resource '{name}'.");

    private static string Format(string name, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, Get(name), args);
}
