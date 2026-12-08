namespace Labz.Assistant;

/// <summary>
/// The Grok models offered in Configurações. Checked against the xAI docs on 2026-12-07:
/// <c>grok-4.3</c> is active (US$1.25 in / US$2.50 out per 1M tokens, 1M-token context) and stays the
/// default (G4); <c>grok-4.7</c> is xAI's flagship (US$2 / US$6, 500k context), offered for complex cases.
/// </summary>
public static class ModelCatalog
{
    public const string Default = "grok-4.3";

    public const string Complex = "grok-4.7";

    public static IReadOnlyList<string> Ids { get; } = [Default, Complex];

    public static bool IsKnown(string? id) => id is not null && Ids.Contains(id, StringComparer.Ordinal);
}
