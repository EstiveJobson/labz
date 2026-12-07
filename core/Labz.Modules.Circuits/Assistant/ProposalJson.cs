using System.Text.Json;

namespace Labz.Modules.Circuits.Assistant;

/// <summary>Strict JSON reading for Grok replies (old SPEC §7.4 item 1).</summary>
internal static class ProposalJson
{
    private static readonly JsonDocumentOptions Options = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 32,
    };

    /// <summary>
    /// Parses the reply. A single Markdown code fence around the JSON (```json … ```) is tolerated, since
    /// it changes no content; anything else that is not one JSON value fails.
    /// </summary>
    public static bool TryParse(string? reply, out JsonDocument? document)
    {
        document = null;
        if (string.IsNullOrWhiteSpace(reply))
        {
            return false;
        }

        var text = reply.Trim();
        if (text.StartsWith("```", StringComparison.Ordinal) && text.EndsWith("```", StringComparison.Ordinal) && text.Length > 6)
        {
            var firstLine = text.IndexOf('\n', StringComparison.Ordinal);
            if (firstLine < 0)
            {
                return false;
            }

            text = text[(firstLine + 1)..^3].Trim();
        }

        try
        {
            document = JsonDocument.Parse(text, Options);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
