using System.Diagnostics;
using System.Globalization;
using FluentAssertions;
using Labz.Bridge;
using Labz.Modules.Circuits;
using Xunit.Abstractions;

namespace Labz.Bridge.Tests;

/// <summary>
/// Rough in-process timings for the spike note. The durations are printed and are not a pass/fail gate.
/// </summary>
public class DispatchTimingTests
{
    private readonly ITestOutputHelper _output;

    public DispatchTimingTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Move_round_trip_is_timed_but_not_asserted()
    {
        Time("REF-1", EditorSession.FromDocument(Ref1Sample.Load(), new FixedClock()));

        var stress = EditorSession.FromDocument(StressSchematic.Create(new FixedClock()), new FixedClock());
        var record = Environment.GetEnvironmentVariable("LABZ_RECORD_STATE");
        if (!string.IsNullOrWhiteSpace(record))
        {
            File.WriteAllText(record, stress.StateChangedEvent());
        }

        Time("500 components", stress);
    }

    private void Time(string name, EditorSession session)
    {
        var component = session.Schematic.State.Components[0];
        for (var warmup = 0; warmup < 3; warmup++)
        {
            session.Handle(Move(component.Id, component.X, component.Y, warmup));
        }

        var samples = new double[100];
        for (var index = 0; index < samples.Length; index++)
        {
            var x = component.X + (index % 2 == 0 ? 20 : 0);
            var started = Stopwatch.GetTimestamp();
            var events = session.Handle(Move(component.Id, x, component.Y, index + 3));
            samples[index] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            events.Should().ContainSingle();
            events[0].Should().Contain("\"type\":\"stateChanged\"");
        }

        Array.Sort(samples);
        _output.WriteLine(
            "{0} moveComponent->stateChanged n=100 p50={1:0.00}ms p95={2:0.00}ms max={3:0.00}ms",
            name,
            Percentile(samples, 50),
            Percentile(samples, 95),
            samples[^1]);
    }

    private static string Move(string id, double x, double y, int index)
    {
        var ix = x.ToString(CultureInfo.InvariantCulture);
        var iy = y.ToString(CultureInfo.InvariantCulture);
        return "{\"v\":1,\"type\":\"moveComponent\",\"id\":\"time-" + index.ToString(CultureInfo.InvariantCulture)
            + "\",\"payload\":{\"componentId\":\"" + id + "\",\"x\":" + ix + ",\"y\":" + iy + "}}";
    }

    private static double Percentile(double[] sorted, double percent)
    {
        var rank = (int)Math.Ceiling(percent / 100d * sorted.Length);
        var index = Math.Clamp(rank, 1, sorted.Length) - 1;
        return sorted[index];
    }
}
