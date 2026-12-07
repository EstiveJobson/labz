using System.Text.Json;
using System.Text.RegularExpressions;

namespace Labz.Bridge.Tests;

/// <summary>
/// Checks log text against tools/log-scan/patterns.json, the same list the CI scan step uses (PKG-2).
/// Findings name the pattern and the line, never the matching text.
/// </summary>
internal static class LogScanner
{
    private static readonly Lazy<IReadOnlyList<(string Name, Regex Regex)>> Patterns = new(Load);

    public static IReadOnlyList<string> Scan(string text)
    {
        var findings = new List<string>();
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            foreach (var (name, regex) in Patterns.Value)
            {
                if (regex.IsMatch(lines[i]))
                {
                    findings.Add($"{name} (line {i + 1})");
                }
            }
        }

        return findings;
    }

    private static IReadOnlyList<(string Name, Regex Regex)> Load()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "tools", "log-scan", "patterns.json")));
        return
        [
            .. document.RootElement.GetProperty("patterns").EnumerateArray().Select(pattern => (
                pattern.GetProperty("name").GetString()!,
                new Regex(pattern.GetProperty("regex").GetString()!, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))),
        ];
    }
}
