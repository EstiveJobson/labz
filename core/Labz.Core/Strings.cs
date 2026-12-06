using System.Globalization;
using System.Resources;

namespace Labz.Core;

/// <summary>User-facing pt-BR messages of the core, read from Strings.resx.</summary>
internal static class Strings
{
    private static readonly ResourceManager Resources = new("Labz.Core.Strings", typeof(Strings).Assembly);

    // Units
    public static string DimensionMismatch(string left, string right) => Format(nameof(DimensionMismatch), left, right);

    public static string UnitMismatch(string unitToken, string expected) => Format(nameof(UnitMismatch), unitToken, expected);

    public static string FormatInvalid(string text) => Format(nameof(FormatInvalid), text);

    public static string NonFinite(string text) => Format(nameof(NonFinite), text);

    public static string AmbiguousSeparator(string text) => Format(nameof(AmbiguousSeparator), text);

    public static string PrefixedUnit(string unitName) => Format(nameof(PrefixedUnit), unitName);

    public static string DivideByZero() => Format(nameof(DivideByZero));

    public static string SignificantDigits() => Format(nameof(SignificantDigits));

    public static string NoNamedUnit() => Format(nameof(NoNamedUnit));

    public static string Dimensionless() => Format(nameof(Dimensionless));

    public static string NotANumber() => Format(nameof(NotANumber));

    public static string Infinity() => Format(nameof(Infinity));

    // Engine
    public static string SingularSystem() => Format(nameof(SingularSystem));

    // Project file
    public static string ProjectNewerVersion() => Format(nameof(ProjectNewerVersion));

    public static string ProjectOlderVersion() => Format(nameof(ProjectOlderVersion));

    public static string ProjectInvalidFile() => Format(nameof(ProjectInvalidFile));

    public static string ProjectDuplicateComponent(string id) => Format(nameof(ProjectDuplicateComponent), id);

    public static string ProjectDuplicateNet(string id) => Format(nameof(ProjectDuplicateNet), id);

    public static string ProjectUnknownComponent(string net, string component) => Format(nameof(ProjectUnknownComponent), net, component);

    public static string ProjectUnknownPin(string component, string pin) => Format(nameof(ProjectUnknownPin), component, pin);

    public static string ProjectPinConnectedTwice(string component, string pin) => Format(nameof(ProjectPinConnectedTwice), component, pin);

    public static string ProjectNonFiniteNumber() => Format(nameof(ProjectNonFiniteNumber));

    public static string ProjectRotationStep() => Format(nameof(ProjectRotationStep));

    public static string ProjectUsageHours() => Format(nameof(ProjectUsageHours));

    internal static string Format(string name, params object[] args)
    {
        var template = Resources.GetString(name, CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException($"Missing string resource '{name}'.");
        return args.Length == 0 ? template : string.Format(CultureInfo.InvariantCulture, template, args);
    }
}
