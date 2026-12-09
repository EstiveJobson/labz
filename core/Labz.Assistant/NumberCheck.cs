using System.Text.RegularExpressions;
using Labz.Core.Engine;
using Labz.Core.Units;

namespace Labz.Assistant;

/// <summary>
/// A piece of an assistant reply. Plain text has <see cref="Verified"/> null. A number has true when it
/// matches an engine result within 0.5% (then <see cref="ResultId"/> names it) and false otherwise, which the
/// UI shows as "não verificado" (G4, AI-6).
/// </summary>
public sealed record TextSegment(string Text, bool? Verified = null, string? ResultId = null);

/// <summary>
/// Checks every number in a Grok reply against the engine results (old SPEC §7.4, last paragraph). A number
/// with a unit ("19,87 mA", "17,6 h", "23,7 %") is normalized to SI and compared with results of the same
/// dimension; a bare number is compared with every result's value in its own unit. The comparison is on
/// magnitudes, since a reply says "a bateria fornece 198,7 mA" where the engine's current into + is negative.
/// Digits inside identifiers such as R1, L1A or BAT1 are not numbers.
/// </summary>
public static partial class NumberCheck
{
    /// <summary>Relative tolerance of the match: 0.5%.</summary>
    public const double Tolerance = 0.005;

    private const double Zero = 1e-15;

    [GeneratedRegex(
        @"(?<![\p{L}\p{N}_.,])(?<number>[-−]?\d+(?:[.,]\d+)*(?:[eE][-+−]?\d+)?)(?:(?<space>\s?)(?<unit>%|°|[\p{L}Ωµμ]+(?:/[\p{L}]+)?))?",
        RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    public static IReadOnlyList<TextSegment> Check(string text, IReadOnlyCollection<EngineResult> results)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(results);
        var segments = new List<TextSegment>();
        var at = 0;
        foreach (Match match in NumberPattern().Matches(text))
        {
            var number = match.Groups["number"].Value;
            var unit = match.Groups["unit"];
            var hasUnit = unit.Success && IsUnit(unit.Value);
            var length = hasUnit ? match.Length : match.Groups["number"].Length;
            var token = text.Substring(match.Index, length);

            if (match.Index > at)
            {
                segments.Add(new TextSegment(text[at..match.Index]));
            }

            // A word the parser does not know right after a number ("12 kg", "12 V/h") is an unknown unit: the
            // number is not compared as a bare one, unless the word counts things or joins words (PR17-P3-3).
            var resultId = hasUnit ? MatchWithUnit(number, unit.Value, results)
                : !unit.Success || IsPlainWord(unit.Value) ? MatchBare(number, results)
                : null;
            segments.Add(new TextSegment(token, resultId is not null, resultId));
            at = match.Index + length;
        }

        if (at < text.Length)
        {
            segments.Add(new TextSegment(text[at..]));
        }

        return Merge(segments);
    }

    /// <summary>True when every number in the reply matched an engine result.</summary>
    public static bool AllVerified(IEnumerable<TextSegment> segments) => segments.All(segment => segment.Verified != false);

    /// <summary>
    /// A unit the parser knows. The lowercase "a" is the Portuguese word ("de 3 a 5 V"), not the ampere,
    /// in a reply; Grok is asked to write units as the engine does ("A").
    /// </summary>
    private static bool IsUnit(string token) =>
        token != "a" && QuantityParser.TryParseWithUnit("1 " + token, out _, out _);

    /// <summary>A count word ("30 LEDs", "3 vezes") or a short pt-BR word that joins others ("150 e 180", "de 3 a 5 V").</summary>
    private static bool IsPlainWord(string word) => PlainWords.Contains(word);

    private static readonly HashSet<string> PlainWords = new(
        [
            // Things a reply counts.
            "led", "leds", "vez", "vezes", "ramo", "ramos", "componente", "componentes", "resistor", "resistores",
            "peça", "peças", "painel", "painéis", "bateria", "baterias", "chave", "chaves", "diodo", "diodos",
            "capacitor", "capacitores", "indutor", "indutores", "lâmpada", "lâmpadas", "fio", "fios", "nó", "nós",
            "ligação", "ligações", "célula", "células", "string", "strings", "passo", "passos", "ponto", "pontos",
            // Words that join others.
            "a", "e", "o", "os", "as", "ou", "de", "da", "do", "das", "dos", "em", "no", "na", "nos", "nas",
            "para", "por", "com", "que", "se", "um", "uma", "até", "entre", "mais", "menos", "cada",
        ],
        StringComparer.OrdinalIgnoreCase);

    private static string? MatchWithUnit(string number, string unit, IReadOnlyCollection<EngineResult> results)
    {
        foreach (var candidate in Readings(number))
        {
            if (!QuantityParser.TryParseWithUnit(candidate + " " + unit, out var quantity, out _))
            {
                continue;
            }

            var best = Closest(
                results.Where(result => result.Quantity.Dimension == quantity.Dimension).Select(result => (result.ResultId, result.Quantity.Value)),
                quantity.Value);
            if (best is not null)
            {
                return best;
            }
        }

        return null;
    }

    private static string? MatchBare(string number, IReadOnlyCollection<EngineResult> results)
    {
        foreach (var candidate in Readings(number))
        {
            double value;
            try
            {
                value = QuantityParser.Parse(candidate, Dimension.None).Value;
            }
            catch (QuantityFormatException)
            {
                continue;
            }

            var best = Closest(
                results.SelectMany(result => new[] { (result.ResultId, result.Value), (result.ResultId, result.Quantity.Value) }),
                value);
            if (best is not null)
            {
                return best;
            }
        }

        return null;
    }

    /// <summary>
    /// The ways to read a number. "1.000" is ambiguous (a pt-BR thousand or a decimal one), so both are
    /// tried; anything the units parser refuses has no reading and stays unverified.
    /// </summary>
    private static IEnumerable<string> Readings(string number)
    {
        yield return number;
        var plain = number.TrimStart('-', '−');
        var dot = plain.IndexOf('.', StringComparison.Ordinal);
        if (dot is >= 1 and <= 3 && plain.Length - dot - 1 == 3 && plain.Count(c => c == '.') == 1 && plain.All(c => char.IsDigit(c) || c == '.'))
        {
            var sign = number.Length > plain.Length ? "-" : string.Empty;
            yield return sign + plain.Replace(".", string.Empty, StringComparison.Ordinal);
            yield return sign + plain.Replace('.', ',');
        }
    }

    private static string? Closest(IEnumerable<(string ResultId, double Value)> candidates, double value)
    {
        string? best = null;
        var bestError = double.MaxValue;
        var target = Math.Abs(value);
        foreach (var (resultId, candidate) in candidates)
        {
            var magnitude = Math.Abs(candidate);
            double error;
            if (magnitude < Zero)
            {
                error = target < Zero ? 0 : double.MaxValue;
            }
            else
            {
                error = Math.Abs(target - magnitude) / magnitude;
            }

            if (error <= Tolerance && error < bestError)
            {
                best = resultId;
                bestError = error;
            }
        }

        return best;
    }

    private static List<TextSegment> Merge(List<TextSegment> segments)
    {
        var merged = new List<TextSegment>();
        foreach (var segment in segments)
        {
            if (segment.Verified is null && merged.Count > 0 && merged[^1].Verified is null)
            {
                merged[^1] = new TextSegment(merged[^1].Text + segment.Text);
            }
            else
            {
                merged.Add(segment);
            }
        }

        return merged;
    }
}
