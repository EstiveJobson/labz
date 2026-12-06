using Labz.Core.Units;

namespace Labz.Bridge;

public sealed record DiagnosticsItemView(string Id, string Label, string Display);

public sealed record DiagnosticsSummaryPayload(string Kind, IReadOnlyList<DiagnosticsItemView> Items);

/// <summary>
/// Summarizes the raw timings the "Diagnóstico" menu measures, so the web never computes or formats
/// a number (G1). Percentiles use the nearest-rank method, as the M1.5 spike did.
/// </summary>
public static class DiagnosticsSummary
{
    public const string Latency = "latency";
    public const string Frames = "frames";

    /// <summary>PRF-1: a round trip under this many milliseconds counts as fast.</summary>
    public const double LatencyGoalMs = 50;

    /// <summary>PRF-2: a frame at or under this many milliseconds runs at 30 fps or more.</summary>
    public const double FrameGoalMs = 1000.0 / 30;

    public static DiagnosticsSummaryPayload Summarize(string kind, IReadOnlyList<double> samplesMs)
    {
        ArgumentNullException.ThrowIfNull(samplesMs);
        var sorted = samplesMs.Where(double.IsFinite).Order().ToArray();
        var count = new DiagnosticsItemView("count", Strings.DiagSamples, sorted.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (kind == Frames)
        {
            return new DiagnosticsSummaryPayload(kind,
            [
                count,
                new("averageFps", Strings.DiagAverage, sorted.Length == 0 ? Strings.CardNotApplicable : Fps(sorted.Length * 1000 / sorted.Sum())),
                new("p5Fps", Strings.DiagP5, sorted.Length == 0 ? Strings.CardNotApplicable : Fps(1000 / Percentile(sorted, 95))),
                new("atLeast30", Strings.DiagAtLeast30, sorted.Length == 0 ? Strings.CardNotApplicable : Share(sorted, ms => ms <= FrameGoalMs)),
                new("worstFrame", Strings.DiagWorst, sorted.Length == 0 ? Strings.CardNotApplicable : Ms(sorted[^1])),
            ]);
        }

        return new DiagnosticsSummaryPayload(Latency,
        [
            count,
            new("average", Strings.DiagAverage, sorted.Length == 0 ? Strings.CardNotApplicable : Ms(sorted.Average())),
            new("p50", Strings.DiagP50, sorted.Length == 0 ? Strings.CardNotApplicable : Ms(Percentile(sorted, 50))),
            new("p95", Strings.DiagP95, sorted.Length == 0 ? Strings.CardNotApplicable : Ms(Percentile(sorted, 95))),
            new("max", Strings.DiagMax, sorted.Length == 0 ? Strings.CardNotApplicable : Ms(sorted[^1])),
            new("under50", Strings.DiagUnder50, sorted.Length == 0 ? Strings.CardNotApplicable : Share(sorted, ms => ms < LatencyGoalMs)),
        ]);
    }

    /// <summary>The nearest-rank percentile of sorted values: the smallest value with at least p% at or below it.</summary>
    public static double Percentile(IReadOnlyList<double> sorted, double percent)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        if (sorted.Count == 0)
        {
            throw new ArgumentException("No samples.", nameof(sorted));
        }

        var rank = (int)Math.Ceiling(percent / 100 * sorted.Count);
        return sorted[Math.Clamp(rank, 1, sorted.Count) - 1];
    }

    private static string Ms(double milliseconds) =>
        milliseconds == 0 ? "0 ms" : QuantityFormatter.Format(new Quantity(milliseconds / 1000, Dimension.Time));

    private static string Fps(double fps) => QuantityFormatter.FormatNumber(fps, 3) + " fps";

    private static string Share(IReadOnlyList<double> sorted, Func<double, bool> good) =>
        QuantityFormatter.FormatPercent((double)sorted.Count(good) / sorted.Count);
}
