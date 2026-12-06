using System.Globalization;
using System.Resources;

namespace Labz.Modules.Circuits;

/// <summary>User-facing pt-BR messages of the Circuits module, read from Strings.resx.</summary>
internal static class Strings
{
    private static readonly ResourceManager Resources = new("Labz.Modules.Circuits.Strings", typeof(Strings).Assembly);

    // Reading the project file
    public static string UnknownType(string id, string type) => Format(nameof(UnknownType), id, type);

    public static string WrongPins(string id, string pins) => Format(nameof(WrongPins), id, pins);

    public static string UnknownParameter(string id, string name) => Format(nameof(UnknownParameter), id, name);

    public static string MissingParameter(string id, string name) => Format(nameof(MissingParameter), id, name);

    public static string BadValue(string id, string name, string reason) => Format(nameof(BadValue), id, name, reason);

    public static string BadChoice(string id, string name, string choices) => Format(nameof(BadChoice), id, name, choices);

    internal static string Format(string name, params object[] args)
    {
        var template = Resources.GetString(name, CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException($"Missing string resource '{name}'.");
        return args.Length == 0 ? template : string.Format(CultureInfo.InvariantCulture, template, args);
    }
}
